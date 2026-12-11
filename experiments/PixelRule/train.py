"""유고 규칙을 그림으로 — 학습 · 평가 (experiments/PixelRule, 설명은 README.md).

모델은 논문 저장소의 화소 공간 flow-matching 트랜스포머(upstream/pixel_models/model.py)를 그대로 쓰고, 학습 식과 기본값도 그 저장소의
Count Then Paint 설정을 따랐다(pixel_models/draw_tasks.py 의 train_main · scripts/sec6_cot.sh — 배치 256 · 4만 걸음 · 2만 걸음부터 학습률을
0 까지 줄임 · 걸음이 바꾸는 화소에 손실 가중 30 · 한 장씩 쓰기의 입력에 잡음 0.03 · EMA 0.999 · 평가 때 오일러 10걸음).
업스트림 학습기를 그대로 못 쓰는 까닭 둘: 과제가 고정 목록이고, 데이터 작업자를 함수 안 클래스로 만들어 Windows(spawn)에서 돌지 않는다.

업스트림과 다른 점 하나: 한 장씩 쓰기의 평가는 장 수를 알려 주지 않는다 — **답 칸에 글자가 생길 때까지** 굴린다(풀이 장 수 + 6 장까지).
업스트림의 고정 길이 과제는 정답의 장 수만큼만 굴린다.

사용:
  python train.py train --arm video|direct --size XS|S --out out/runs/<이름> [--gpu 0] [--steps 40000 --decay-from 20000] [--batch 256]
      [--variant …]  줄인 과제 (rule_task.VARIANTS — mark 만 --arm direct, 그 밖은 --arm video)
  python train.py eval  --run out/runs/<이름> [--scenes out/sets/test.jsonl --labels out/sets/test.labels.jsonl] [--gpu 0]
      (--scenes 를 안 주면 파이썬 판정의 개발 세트 — 정식 수치는 TrackerCheck pixelrule 이 판정을 붙인 시험 세트로 낸다)
"""

from __future__ import annotations

import argparse
import json
import os
import random
import time
from pathlib import Path

import numpy as np
import torch
from PIL import Image
from torch.utils.data import DataLoader, IterableDataset

import rule_task as R
from pixel_models import canvas as Q
from pixel_models import model as P


class Pairs(IterableDataset):
    """학습 쌍을 끝없이 만든다 — 장면은 그때그때 새로 (작업자마다 씨앗이 다르다). spawn 으로 넘길 수 있게 모듈 맨 위에 둔다"""

    def __init__(self, arm: str, seed: int, step: int, fixed: int = 0, variant=frozenset()):
        self.arm, self.seed, self.step, self.fixed, self.variant = arm, seed, step, fixed, variant

    def __iter__(self):
        wi = torch.utils.data.get_worker_info()
        rng = random.Random(f"{self.seed}-{self.step}-{wi.id if wi else 0}")
        pool = fixed_scenes(self.fixed)   # --fixed-scenes: 고정 장면 몇 개만 되풀이 (외울 수 있는지 보는 시험)
        while True:
            sc = rng.choice(pool) if pool else R.make_scene(rng, self.variant)
            x, y = R.pair(sc, self.arm, rng, self.variant)
            yield torch.from_numpy(x), torch.from_numpy(y)


def fixed_scenes(n: int) -> list:
    """--fixed-scenes 의 장면들 — 학습과 그 평가·진단(diagnose.py --set overfit)이 같은 것을 본다"""
    return [R.test_scene("overfit", i) for i in range(n)]


def to_f(t: torch.Tensor, dev) -> torch.Tensor:
    return (t.to(dev, non_blocking=True).float() / 127.5 - 1)[:, None]


def to_u8(t: torch.Tensor) -> np.ndarray:
    return ((t + 1) * 127.5)[:, 0].round().clamp(0, 255).byte().cpu().numpy()


@torch.no_grad()
def rollout(net, scs, arm: str, dev, sample_steps: int = 10, extra: int = 6):
    """장면들을 풀게 한다 → (마지막 캔버스 uint8 (B, PX, PX), 쓴 장 수, 답을 썼는가)"""
    cur = to_f(torch.from_numpy(np.stack([R.render(sc, 0) for sc in scs])), dev)
    g = torch.Generator(device=dev).manual_seed(7)
    ts = torch.linspace(0, 1, sample_steps + 1, device=dev)
    B = len(scs)
    final, frames, done = cur.clone(), [0] * B, [False] * B
    limit = 1 if arm == "direct" else max(sc.n_frames for sc in scs) + extra
    for f in range(limit):
        x = torch.randn(cur.shape, device=dev, generator=g)
        with torch.autocast("cuda", dtype=torch.bfloat16, enabled=dev == "cuda"):
            for k in range(sample_steps):
                xh = net(cur, x, ts[k].repeat(B)).float()
                x = x + (ts[k + 1] - ts[k]) * (xh - x) / (1 - ts[k]).clamp(min=0.05)
        cur = x.float().clamp(-1, 1)
        if arm == "direct":
            return to_u8(cur), [1] * B, [True] * B
        wrote = [s.strip() != "" for s in Q.read(R.GEO, to_u8(cur))]
        for j in range(B):   # frames[j] 가 0 인 동안만 — 답을 썼거나 그 장면의 한도(풀이 장 수 + extra)에 닿으면 거기서 끝이다
            if frames[j] == 0 and (wrote[j] or f + 1 == min(limit, scs[j].n_frames + extra)):
                final[j], frames[j], done[j] = cur[j], f + 1, wrote[j]
        if all(fr > 0 for fr in frames):
            break
    return to_u8(final), frames, done


def evaluate(net, scs, arm: str, dev, batch: int = 64, sample_steps: int = 10, keep: int = 0):
    """세트 채점 → (요약, 장면별 결과, 앞쪽 keep 개의 (문제, 마지막 캔버스))"""
    net.eval()
    rows, shown = [], []
    for i in range(0, len(scs), batch):
        chunk = scs[i:i + batch]
        fin, frames, wrote = rollout(net, chunk, arm, dev, sample_steps)
        for sc, img, fr, wr in zip(chunk, fin, frames, wrote):
            r = R.score(sc, img)
            r.update(frames=fr, frames_ok=fr == sc.n_frames, wrote=wr, tags=sorted(sc.tags), id=getattr(sc, "id", ""))
            rows.append(r)
            if len(shown) < keep:
                shown.append((R.render(sc, 0), img))
    n = len(rows)
    res = {"n": n, "solved": sum(r["solved"] for r in rows) / n, "answer": sum(r["answer"] for r in rows) / n,
           "paint": sum(r["paint"] for r in rows) / n,
           # 차 한 대씩 — 칠할 차를 칠하고 아닌 차를 그대로 둔 비율 (장면 단위 paint 는 한 대만 틀려도 0 이다)
           "car_acc": sum(r["cars_ok"] for r in rows) / max(1, sum(r["cars"] for r in rows))}
    if arm == "video":
        res.update(notes=sum(r["notes"] for r in rows) / n, frames_ok=sum(r["frames_ok"] for r in rows) / n,
                   no_answer=sum(not r["wrote"] for r in rows) / n)
    for tag in ("plain", "queue", "stopline", "ignore"):
        sel = [r for r in rows if tag in r["tags"]]
        if sel:
            res[f"solved_{tag}"] = sum(r["solved"] for r in sel) / len(sel)
            res[f"n_{tag}"] = len(sel)
    return {k: round(v, 4) if isinstance(v, float) else v for k, v in res.items()}, rows, shown


def sheet(pairs, path: Path) -> None:
    if pairs:
        Image.fromarray(np.concatenate([np.concatenate([a, b], 0) for a, b in pairs], 1)).save(path)


def train_main(a) -> None:
    torch.manual_seed(a.seed)
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    a.out.mkdir(parents=True, exist_ok=True)
    P.S = R.PX
    model, ema = P.build(a.size).to(dev), P.build(a.size).to(dev)
    ema.load_state_dict(model.state_dict())
    ema.requires_grad_(False)
    opt = torch.optim.AdamW(model.parameters(), lr=a.lr, betas=(0.9, 0.95), weight_decay=a.wd)
    step, ck = 0, a.out / "ckpt.pt"
    if ck.exists():
        s = torch.load(ck, map_location=dev)
        model.load_state_dict(s["model"]); ema.load_state_dict(s["ema"]); opt.load_state_dict(s["opt"]); step = s["step"]
        print(f"{step} 걸음에서 이어서", flush=True)
    variant = R.parse_variant(a.variant)
    first = "first" in variant   # 첫 장만 가르친다 — 끝까지 굴리는 평가는 뜻이 없어 장별 평가만 한다
    mark = "mark" in variant     # 한 번에 모두 칠하기 — 한 번에 답하기의 과제를 바꾼 것이라 그 방식으로만 가르친다
    if variant and (a.fixed_scenes or mark != (a.arm == "direct") or (mark and first)):
        raise SystemExit("--variant 는 새 장면 학습에만 쓴다 — mark 는 한 번에 답하기(--arm direct)로, 그 밖은 한 장씩 쓰기(--arm video)로 (mark 와 first 는 같이 못 쓴다)")
    # 고정 장면만 가르칠 땐 그 장면들로 평가한다(외웠는지 보는 것이라 새 장면이 아니다)
    dev_set = fixed_scenes(a.fixed_scenes) or [R.test_scene("dev", i, variant) for i in range(a.n_dev)]
    (a.out / "config.json").write_text(json.dumps({**{k: str(v) for k, v in vars(a).items()}, "params": sum(p.numel() for p in model.parameters()),
                                                   "gpu_name": torch.cuda.get_device_name(0) if dev == "cuda" else "cpu", "torch": torch.__version__}, indent=1), encoding="utf-8")
    if a.batch % a.accum:
        raise SystemExit(f"--batch {a.batch} 가 --accum {a.accum} 으로 나누어떨어져야 한다")
    loader = iter(DataLoader(Pairs(a.arm, a.seed, step, a.fixed_scenes, variant), batch_size=a.batch // a.accum, num_workers=a.workers, persistent_workers=a.workers > 0,
                             prefetch_factor=4 if a.workers else None))

    def run_eval():
        res = {"step": step}
        if not first:
            r, _, shown = evaluate(ema, dev_set, a.arm, dev, a.eval_batch, a.sample_steps, keep=8)
            res.update(r)
            (a.out / "samples").mkdir(exist_ok=True)
            sheet(shown, a.out / "samples" / f"s{step:07d}.png")
        if a.arm == "video" and (a.step_eval or first):
            # 장별 정확도 — '다 맞힌 장면'이 0 인 동안에도 어느 장이 얼마나 배워졌는지 보인다 (재는 법은 diagnose.py ①)
            import diagnose as G   # diagnose 가 이 파일을 가져다 써서 맨 위에서는 못 부른다
            ema.eval()
            stat, _, _, pick, _ = G.per_step(ema, dev_set, dev, a.eval_batch, a.sample_steps, only=(0,) if first else None)
            res.update(G.step_summary(stat, pick))
        ema.train()
        with (a.out / "evals.jsonl").open("a", encoding="utf-8") as f:
            f.write(json.dumps(res) + "\n")
        print(json.dumps(res), flush=True)

    model.train()
    t0, s0 = time.time(), step
    while step < a.steps:
        lr = a.lr * min(1.0, (step + 1) / a.warmup)
        if a.decay_from and step >= a.decay_from:   # --steps 에서 0 이 되게 줄인다
            lr *= max(0.0, (a.steps - step) / max(1, a.steps - a.decay_from))
        for g_ in opt.param_groups:
            g_["lr"] = lr
        opt.zero_grad(set_to_none=True)
        loss = 0.0
        # 한 걸음 = --batch 쌍. GPU 메모리에 안 들어가면 --accum 조각으로 나눠 기울기를 모은다
        # (16 GB 에서 XS 는 배치 256 에 11.7 GiB, S 는 128 에 17 GiB — 넘치면 공유 메모리로 흘러 한 걸음이 수십 초가 된다)
        for _ in range(a.accum):
            x1, y = next(loader)
            x1, y = to_f(x1, dev), to_f(y, dev)
            with torch.autocast("cuda", dtype=torch.bfloat16, enabled=dev == "cuda"):
                if a.chg_weight:   # 이 걸음이 바꾸는 화소(2px 넓혀서)에 손실을 더 준다 — 한 장의 대부분은 입력을 베끼는 일이다
                    w = 1 + a.chg_weight * torch.nn.functional.max_pool2d(((y - x1).abs() > 0.1).float(), 5, stride=1, padding=2)
                if a.arm == "video" and a.ctx_noise:
                    x1 = x1 + a.ctx_noise * torch.randn_like(x1)   # 굴릴 때의 입력은 모델이 그린 장이라 깨끗하지 않다
                t = torch.sigmoid(torch.randn(len(x1), device=dev))
                e = torch.randn_like(y)
                xt = t[:, None, None, None] * y + (1 - t[:, None, None, None]) * e
                xh = model(x1, xt, t).float()
                lmap = ((xh - xt) / (1 - t).clamp(min=0.05)[:, None, None, None] - (y - e)) ** 2
                part = ((lmap * w).sum() / w.sum() if a.chg_weight else lmap.mean()) / a.accum
            part.backward()
            loss = loss + part.detach()
        gnorm = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        if torch.isfinite(gnorm):
            opt.step()
            with torch.no_grad():
                for pe, pm in zip(ema.parameters(), model.parameters()):
                    pe.mul_(a.ema).add_(pm.detach(), alpha=1 - a.ema)
        step += 1
        if step % 200 == 0:
            print(json.dumps({"step": step, "loss": round(float(loss), 6), "sec_per_step": round((time.time() - t0) / (step - s0), 4)}), flush=True)
        if step % a.save_every == 0 or step == a.steps:
            torch.save({"model": model.state_dict(), "ema": ema.state_dict(), "opt": opt.state_dict(), "step": step}, str(ck) + ".tmp")
            os.replace(str(ck) + ".tmp", ck)
        if step % a.eval_every == 0 or step == a.steps:
            run_eval()
        if a.stop_after and time.time() - t0 > a.stop_after:
            print(f"--stop-after {a.stop_after}초 — {step} 걸음에서 멈춤", flush=True)
            return
    (a.out / "TRAIN_DONE").write_text(str(step))


def eval_main(a) -> None:
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    cfg = json.loads((a.run / "config.json").read_text(encoding="utf-8"))
    P.S = R.PX
    net = P.build(cfg["size"]).to(dev)
    s = torch.load(a.run / "ckpt.pt", map_location=dev)
    net.load_state_dict(s["ema"])
    variant = R.parse_variant(cfg.get("variant", ""))   # 줄인 과제로 가르친 실행은 같은 식으로 줄인 장면으로 잰다
    if a.scenes:
        if variant:
            raise SystemExit("줄인 과제(--variant)로 가르친 실행은 --scenes 없이 잰다 — 고정 시험 세트는 줄이지 않은 장면이다")
        scs, name = R.load_set(a.scenes, a.labels), Path(a.scenes).stem
    else:
        scs, name = [R.test_scene("dev", i, variant) for i in range(a.n)], "dev"
    t0 = time.time()
    res, rows, _ = evaluate(net, scs, cfg["arm"], dev, a.batch, a.sample_steps)
    out = {"run": a.run.name, "arm": cfg["arm"], "size": cfg["size"], "params": cfg["params"], "step": s["step"], "set": name,
           "labels": "IncidentDetector (TrackerCheck pixelrule)" if a.labels else "rule_task.judge", "sample_steps": a.sample_steps,
           "seconds": round(time.time() - t0, 1), **res, "shortcuts": {k: round(v, 4) for k, v in R.shortcuts(scs).items()}}
    (a.run / f"final_{name}.json").write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")
    with (a.run / f"final_{name}.rows.jsonl").open("w", encoding="utf-8") as f:
        for r in rows:
            f.write(json.dumps(r, ensure_ascii=False) + "\n")
    print(json.dumps(out, ensure_ascii=False, indent=1))
    # 틀린 장면 앞쪽 12개: 위 문제 · 가운데 모델의 마지막 캔버스 · 아래 정답
    bad = [(sc, r) for sc, r in zip(scs, rows) if not r["solved"]][:12]
    if bad:
        fin, _, _ = rollout(net, [sc for sc, _ in bad], cfg["arm"], dev, a.sample_steps)
        cols = [np.concatenate([R.render(sc, 0), img, R.render(sc, sc.n_frames, with_trace=cfg["arm"] == "video")], 0) for (sc, _), img in zip(bad, fin)]
        Image.fromarray(np.concatenate(cols, 1)).save(a.run / f"final_{name}.wrong.png")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("train")
    t.add_argument("--arm", choices=("direct", "video"), required=True, help="한 번에 답하기 / 한 장씩 쓰기")
    t.add_argument("--size", choices=sorted(P.SIZES), default="S")
    t.add_argument("--steps", type=int, default=40000)
    t.add_argument("--decay-from", type=int, default=20000)
    t.add_argument("--batch", type=int, default=256)
    t.add_argument("--accum", type=int, default=1, help="한 걸음의 배치를 이 수로 나눠 기울기를 모은다 (GPU 메모리에 맞추려고 — 한 걸음에 보는 쌍 수는 그대로)")
    t.add_argument("--lr", type=float, default=1e-4)
    t.add_argument("--wd", type=float, default=0.0)
    t.add_argument("--warmup", type=int, default=1000)
    t.add_argument("--ema", type=float, default=0.999)
    t.add_argument("--ctx-noise", type=float, default=0.03)
    t.add_argument("--chg-weight", type=float, default=30.0)
    t.add_argument("--sample-steps", type=int, default=10)
    t.add_argument("--n-dev", type=int, default=128)
    t.add_argument("--eval-batch", type=int, default=64)
    t.add_argument("--eval-every", type=int, default=2000)
    t.add_argument("--save-every", type=int, default=1000)
    t.add_argument("--workers", type=int, default=6)
    t.add_argument("--seed", type=int, default=0)
    t.add_argument("--stop-after", type=float, default=0, help="이 시간(초)이 지나면 멈춘다 — 속도만 잴 때")
    t.add_argument("--fixed-scenes", type=int, default=0, help="새 장면 대신 고정 장면 이 개수만 되풀이해 가르친다 (외울 수 있는지 보는 시험 — 평가도 그 장면으로)")
    t.add_argument("--variant", default="", help="줄인 과제 — 쉼표로 이은 " + " · ".join(f"{k}: {v}" for k, v in R.VARIANTS.items()))
    t.add_argument("--step-eval", action="store_true", help="평가 때 장별 정확도도 잰다 (evals.jsonl 의 ps_* — 개발 장면의 모든 장을 한 번씩 그려 봐서 평가가 그만큼 길어진다)")
    t.add_argument("--gpu", type=int, help="쓸 GPU 순번 (CUDA_VISIBLE_DEVICES)")
    t.add_argument("--out", type=Path, required=True)
    e = sub.add_parser("eval")
    e.add_argument("--run", type=Path, required=True)
    e.add_argument("--scenes", help="rule_task.py dump 가 쓴 장면 파일")
    e.add_argument("--labels", help="TrackerCheck pixelrule 이 쓴 판정 파일 (정답으로 쓴다)")
    e.add_argument("--n", type=int, default=256, help="--scenes 가 없을 때 개발 세트 크기")
    e.add_argument("--batch", type=int, default=64)
    e.add_argument("--sample-steps", type=int, default=10)
    e.add_argument("--gpu", type=int)
    a = ap.parse_args()
    if a.gpu is not None:
        os.environ["CUDA_VISIBLE_DEVICES"] = str(a.gpu)   # CUDA 를 처음 쓰기 전이라 통한다
    (train_main if a.cmd == "train" else eval_main)(a)


if __name__ == "__main__":
    main()
