"""유고 규칙을 좌표로 — 화소도 논문의 방식도 버리고 같은 규칙을 가장 싸게 배우게 한다 (experiments/PixelRule, 설명은 README.md '좌표로').

화소 모델(7.6M · 33M)은 같은 과제를 4만 걸음에 못 풀었다 — 막힌 곳이 '그림에서 차 한 대의 상태를 읽기'였다. 여기서는 그 읽기를 없앤다:
장면을 **토큰 목록**으로 준다(차 = 상자 좌표 + 멈춤 깃발, 구역 = 종류 + 꼭짓점 4개). 작은 트랜스포머 인코더가 차마다 '유고 후보인가'를 한 번에 낸다.
모델이 배워야 하는 것은 규칙 그대로다 — 상자에서 발 위치를 내고, 발이 어느 사각형 안인지 가리고, 같은 차로의 멈춘 차를 세어 정체를 뺀다.
장면 · 정답 · 시험 세트는 화소 실험과 같은 것(rule_task)이라 '칠을 다 맞힌 장면 비율'을 그대로 견줄 수 있다.

사용:
  python token_rule.py train --out out/runs/<이름> [--gpu 0] [--steps 20000] [--d 128 --layers 4]
  python token_rule.py eval  --run out/runs/<이름> [--scenes out/sets/test.jsonl --labels out/sets/test.labels.jsonl] [--gpu 0]
"""

from __future__ import annotations

import argparse
import json
import math
import os
import random
import time
from collections import Counter
from pathlib import Path

import numpy as np
import torch
from torch import nn
from torch.utils.data import DataLoader, IterableDataset

import rule_task as R

KINDS = ("vehicle", "lane", "stopline", "ignore")
T_MAX = 13 + 5          # 차 13대 + 구역 5개 (장면 생성기의 한도)
N_FREQ = 7              # 좌표의 푸리에 특징 — 구역 변에서 2.5px(FOOT_MARGIN) 떨어진 발을 가르려면 좌표를 곱게 봐야 한다
F_RAW = len(KINDS) + 8 + 1
F_IN = F_RAW + 8 * 2 * N_FREQ


def encode(sc) -> tuple:
    """장면 → (특징 (T_MAX, F_RAW), 토큰이 있는가 (T_MAX,), 차인가 (T_MAX,), 정답 (T_MAX,)). 차가 먼저, 구역이 뒤 — 순서는 모델에 뜻이 없다(자리 부호화 없음)"""
    x = np.zeros((T_MAX, F_RAW), np.float32)
    has, veh, y = np.zeros(T_MAX, bool), np.zeros(T_MAX, bool), np.zeros(T_MAX, np.float32)
    for i, v in enumerate(sc.vehicles):
        x[i, 0] = 1
        x[i, 4:8] = (v.x / R.FW, v.y / R.FH, v.w / R.FW, v.h / R.FH)   # 발 위치는 주지 않는다 — 상자에서 내는 것도 규칙의 일부다
        x[i, 12] = v.stationary                                       # 멈춤은 앱에서도 추적기가 준다 (그림에선 잔상이 없다는 것)
        has[i] = veh[i] = True
        y[i] = sc.incident[i]
    n = len(sc.vehicles)
    for k, z in enumerate(sc.zones):
        x[n + k, KINDS.index(z.kind)] = 1
        x[n + k, 4:12] = [c for px, py in z.pts for c in (px / R.FW, py / R.FH)]
        has[n + k] = True
    return x, has, veh, y


class Scenes(IterableDataset):
    """학습 배치를 끝없이 만든다 — 장면은 그때그때 새로. 작업자가 배치째로 넘긴다(장면 하나씩 넘기면 묶는 값이 더 든다)"""

    def __init__(self, seed: int, batch: int):
        self.seed, self.batch = seed, batch

    def __iter__(self):
        wi = torch.utils.data.get_worker_info()
        rng = random.Random(f"tok-{self.seed}-{wi.id if wi else 0}")
        while True:
            yield tuple(torch.from_numpy(np.stack(a)) for a in zip(*(encode(R.make_scene(rng)) for _ in range(self.batch))))


class Net(nn.Module):
    def __init__(self, d: int = 128, layers: int = 4, heads: int = 4):
        super().__init__()
        self.inp = nn.Sequential(nn.Linear(F_IN, d), nn.GELU(), nn.Linear(d, d))
        self.cls = nn.Parameter(torch.zeros(1, 1, d))   # 늘 있는 토큰 하나 — 평균을 내는 주의(attention)로 '몇 대인가'를 세려면 기준이 필요하다
        self.enc = nn.TransformerEncoder(nn.TransformerEncoderLayer(d, heads, 2 * d, dropout=0.0, batch_first=True, norm_first=True, activation="gelu"), layers,
                                         enable_nested_tensor=False)
        self.out = nn.Sequential(nn.LayerNorm(d), nn.Linear(d, 1))
        self.register_buffer("freq", (2.0 ** torch.arange(N_FREQ)) * math.pi, persistent=False)

    def forward(self, x: torch.Tensor, has: torch.Tensor) -> torch.Tensor:
        ang = x[..., 4:12, None] * self.freq                                   # (B, T, 8, N_FREQ)
        f = torch.cat([x, ang.sin().flatten(2), ang.cos().flatten(2)], -1)
        h = torch.cat([self.cls.expand(len(x), -1, -1), self.inp(f)], 1)
        pad = torch.cat([torch.zeros(len(x), 1, dtype=torch.bool, device=x.device), ~has], 1)
        return self.out(self.enc(h, src_key_padding_mask=pad))[:, 1:, 0]       # 토큰마다 로짓 — 차 자리만 쓴다


def cat(sc, j: int) -> str:
    """차 한 대의 종류 — diagnose.cat 과 같은 가름(그쪽을 가져오면 논문 저장소의 화소 모델까지 딸려 온다)"""
    st, lane, stop, ign = sc.facts[j]
    if sc.incident[j]:
        return "유고 후보"
    if not st:
        return "움직임 · 차로 안" if lane else "움직임 · 차로 밖"
    if not lane:
        return "멈춤 · 차로 밖"
    return "멈춤 · 무시 구역" if ign else "멈춤 · 정지선·대기" if stop else "멈춤 · 정체 차로"


CATS = ("유고 후보", "움직임 · 차로 안", "움직임 · 차로 밖", "멈춤 · 차로 밖", "멈춤 · 무시 구역", "멈춤 · 정지선·대기", "멈춤 · 정체 차로")


@torch.no_grad()
def predict(net, scs, dev, batch: int = 1024) -> list:
    """장면마다 차별 판정(bool 목록)"""
    net.eval()
    out = []
    for i in range(0, len(scs), batch):
        chunk = scs[i:i + batch]
        x, has, _, _ = (torch.from_numpy(np.stack(a)).to(dev) for a in zip(*(encode(sc) for sc in chunk)))
        p = (net(x, has) > 0).cpu().numpy()
        out += [list(map(bool, p[k, :len(sc.vehicles)])) for k, sc in enumerate(chunk)]
    return out


def evaluate(net, scs, dev) -> dict:
    """화소 실험과 같은 잣대 — scene: 모든 차를 맞힌 장면(화소 쪽의 paint), car_acc: 차 한 대씩, 장면 종류별, 차 종류별로 '유고 후보'라 한 비율"""
    pred = predict(net, scs, dev)
    ok = [p == list(map(bool, sc.incident)) for p, sc in zip(pred, scs)]
    res = {"n": len(scs), "scene": sum(ok) / len(scs),
           "car_acc": sum(a == bool(b) for p, sc in zip(pred, scs) for a, b in zip(p, sc.incident)) / sum(len(sc.vehicles) for sc in scs)}
    for tag in ("plain", "queue", "stopline", "ignore"):
        sel = [o for o, sc in zip(ok, scs) if tag in sc.tags]
        if sel:
            res[f"scene_{tag}"] = sum(sel) / len(sel)
    tab = {c: Counter() for c in CATS}
    for p, sc in zip(pred, scs):
        for j, a in enumerate(p):
            c = tab[cat(sc, j)]
            c["대"] += 1
            c["후보라 함"] += a
    res["said_incident"] = {c: round(t["후보라 함"] / t["대"], 4) for c, t in tab.items() if t["대"]}
    return {k: round(v, 4) if isinstance(v, float) else v for k, v in res.items()}


def build(cfg: dict) -> Net:
    return Net(int(cfg["d"]), int(cfg["layers"]), int(cfg["heads"]))


def train_main(a) -> None:
    torch.manual_seed(a.seed)
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    a.out.mkdir(parents=True, exist_ok=True)
    net = Net(a.d, a.layers, a.heads).to(dev)
    opt = torch.optim.AdamW(net.parameters(), lr=a.lr, weight_decay=a.wd)
    params = sum(p.numel() for p in net.parameters())
    (a.out / "config.json").write_text(json.dumps({**{k: str(v) for k, v in vars(a).items()}, "params": params,
                                                   "gpu_name": torch.cuda.get_device_name(0) if dev == "cuda" else "cpu", "torch": torch.__version__}, indent=1), encoding="utf-8")
    dev_set = [R.test_scene("dev", i) for i in range(a.n_dev)]
    loader = iter(DataLoader(Scenes(a.seed, a.batch), batch_size=None, num_workers=a.workers, persistent_workers=a.workers > 0, prefetch_factor=4 if a.workers else None))
    print(f"매개변수 {params:,} · {dev}", flush=True)
    t0, spent = time.time(), 0.0   # spent: 평가를 뺀 학습 시간
    for step in range(1, a.steps + 1):
        lr = a.lr * min(1.0, step / a.warmup) * (0.5 * (1 + math.cos(math.pi * step / a.steps)) if a.cosine else 1.0)
        for g in opt.param_groups:
            g["lr"] = lr
        x, has, veh, y = (t.to(dev, non_blocking=True) for t in next(loader))
        net.train()
        loss = nn.functional.binary_cross_entropy_with_logits(net(x, has)[veh], y[veh])
        opt.zero_grad(set_to_none=True)
        loss.backward()
        nn.utils.clip_grad_norm_(net.parameters(), 1.0)
        opt.step()
        if step % a.eval_every == 0 or step == a.steps:
            spent += time.time() - t0
            res = {"step": step, "train_sec": round(spent, 1), "loss": round(loss.item(), 5), **evaluate(net, dev_set, dev)}
            with (a.out / "evals.jsonl").open("a", encoding="utf-8") as f:
                f.write(json.dumps(res, ensure_ascii=False) + "\n")
            print(json.dumps({k: v for k, v in res.items() if k != "said_incident"}, ensure_ascii=False), flush=True)
            torch.save({"model": net.state_dict(), "step": step}, a.out / "ckpt.pt")
            t0 = time.time()
    (a.out / "TRAIN_DONE").write_text(str(a.steps))


def eval_main(a) -> None:
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    cfg = json.loads((a.run / "config.json").read_text(encoding="utf-8"))
    net = build(cfg).to(dev)
    s = torch.load(a.run / "ckpt.pt", map_location=dev)
    net.load_state_dict(s["model"])
    if a.scenes:
        scs, name = R.load_set(a.scenes, a.labels), Path(a.scenes).stem
    else:
        scs, name = [R.test_scene("dev", i) for i in range(a.n)], "dev"
    out = {"run": a.run.name, "params": cfg["params"], "step": s["step"], "set": name,
           "labels": "IncidentDetector (TrackerCheck pixelrule)" if a.labels else "rule_task.judge", **evaluate(net, scs, dev),
           "shortcuts": {k: round(v, 4) for k, v in R.shortcuts(scs).items()}}
    if a.pairs:   # 화소 실험의 짝 장면(diagnose.pairs)과 같은 것 — 한 가지만 다른 두 장면에서 표적 차의 판정
        import diagnose as G   # 논문 저장소(upstream)가 있어야 한다 — 짝이 필요할 때만 가져온다
        out["pairs"] = {}
        for what in ("잔상", "정체"):
            prs = G.pairs(what, a.pairs)
            py, pn = predict(net, [p[0] for p in prs], dev), predict(net, [p[1] for p in prs], dev)
            out["pairs"][what] = {"짝": len(prs), "후보인 쪽을 후보라 함": sum(q[p[2]] for q, p in zip(py, prs)), "아닌 쪽을 후보라 함": sum(q[p[2]] for q, p in zip(pn, prs)),
                                  "둘 다 맞음": sum(q[p[2]] and not r[p[2]] for q, r, p in zip(py, pn, prs))}
    (a.run / f"final_{name}.json").write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(out, ensure_ascii=False, indent=1))


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("train")
    t.add_argument("--out", type=Path, required=True)
    t.add_argument("--d", type=int, default=128)
    t.add_argument("--layers", type=int, default=4)
    t.add_argument("--heads", type=int, default=4)
    t.add_argument("--steps", type=int, default=20000)
    t.add_argument("--batch", type=int, default=256, help="한 걸음의 장면 수 (화소 실험의 한 걸음 = 256쌍과 같은 크기)")
    t.add_argument("--lr", type=float, default=5e-4)
    t.add_argument("--wd", type=float, default=0.0)
    t.add_argument("--warmup", type=int, default=500)
    t.add_argument("--cosine", action=argparse.BooleanOptionalAction, default=True, help="학습률을 코사인으로 0 까지 줄인다")
    t.add_argument("--n-dev", type=int, default=1024)
    t.add_argument("--eval-every", type=int, default=500)
    t.add_argument("--workers", type=int, default=6)
    t.add_argument("--seed", type=int, default=0)
    t.add_argument("--gpu", type=int)
    e = sub.add_parser("eval")
    e.add_argument("--run", type=Path, required=True)
    e.add_argument("--scenes")
    e.add_argument("--labels")
    e.add_argument("--n", type=int, default=1024)
    e.add_argument("--pairs", type=int, default=128, help="짝 장면 수 (0 이면 건너뛴다)")
    e.add_argument("--gpu", type=int)
    a = ap.parse_args()
    if a.gpu is not None:
        os.environ["CUDA_VISIBLE_DEVICES"] = str(a.gpu)   # CUDA 를 처음 쓰기 전이라 통한다
    (train_main if a.cmd == "train" else eval_main)(a)


if __name__ == "__main__":
    main()
