"""유고 규칙을 그림으로 — 어디서 막혔는지 보는 진단 (experiments/PixelRule, 설명은 README.md).

'다 맞힌 장면 비율'은 0 인 동안 아무것도 알려 주지 않는다 — 열 장을 이어 그려 한 장만 틀려도 0 이다. 이 도구는 둘을 따로 잰다:

  ① 한 장씩 쓰기의 **장별 정확도** — 맞는 캔버스를 넣고 다음 장 하나만 그리게 한다(논문 5.1 절의 per-step error 와 같은 재기).
     장의 종류(세기 · 빈 차로 · 판정 + / - · 칠하기 · 답 쓰기)마다 따로 내고, 잘못 찍은 점·잘못 칠한 차가 어떤 차인지 센다 —
     움직이는 차에 점을 찍으면 그림(잔상)을 못 읽는 것이고, 정체 판정이나 칠할 차를 틀리면 규칙을 못 배운 것이다.
  ② 끝까지 굴린 마지막 캔버스에서 **차 종류별로 칠한 비율**(두 방식 모두) — 유고 후보 · 움직이는 차 · 차로 밖 · 무시 구역 · 정지선·대기 · 정체 차로.

채점은 train.py 의 평가와 같은 읽기(rule_task.read_paint · 메모 줄 · 답 칸)를 쓴다. 차량 상자 밖에 새로 생긴 검은 화소('얼룩')는
정답 여부에 넣지 않고 따로 센다 — rule_task.score 도 얼룩을 보지 않는다.

사용:
  python diagnose.py --run out/runs/<이름> [--ckpt <파일>] [--scenes out/sets/test.jsonl --labels out/sets/test.labels.jsonl] [--n 256] [--gpu 1]
      --ckpt 를 안 주면 <run>/ckpt.pt. **학습이 도는 중엔 복사본을 준다** — Windows 에선 이 도구가 파일을 열고 있는 순간
      학습기가 체크포인트를 바꿔 쓰면(os.replace) 그쪽이 실패해 학습이 죽는다.
      --scenes 를 안 주면 개발 세트(파이썬 판정) — 학습 도중엔 이쪽을 본다(시험 세트는 끝난 뒤의 정식 수치용).
  결과는 <run>/diag_<세트>_s<걸음>.json 에도 쓴다.
"""

from __future__ import annotations

import argparse
import json
import os
from collections import Counter
from pathlib import Path

import numpy as np
import torch

import rule_task as R
import train as T
from pixel_models import canvas as Q
from pixel_models import draw_tasks as D
from pixel_models import model as P

KINDS = ("세기", "빈 차로", "판정 +", "판정 -", "칠하기", "답 쓰기")
CATS = ("유고 후보", "움직임 · 차로 안", "움직임 · 차로 밖", "멈춤 · 차로 밖", "멈춤 · 무시 구역", "멈춤 · 정지선·대기", "멈춤 · 정체 차로")
STRAY_PX = 6   # 차량 밖에서 새로 검어진 화소가 이만큼이면 '얼룩'으로 센다 (잡음 몇 화소는 봐준다)


def cat(sc, j: int) -> str:
    """차 한 대의 종류 — 유고 후보가 아닌 차는 '왜 아닌가'의 가장 앞선 까닭 하나로"""
    st, lane, stop, ign = sc.facts[j]
    if sc.incident[j]:
        return CATS[0]
    if not st:
        return CATS[1] if lane else CATS[2]
    if not lane:
        return CATS[3]
    if ign:
        return CATS[4]
    if stop:
        return CATS[5]
    return CATS[6]


def kind(sc, k: int) -> str:
    s = sc.steps[k]
    if s[0] == "tally":
        return "세기"
    if s[0] == "paint":
        return "칠하기"
    if s[0] == "answer":
        return "답 쓰기"
    signed = [w for w in s[1].split() if w[-1] in "+-"]
    # 판정 장은 차로 순서대로 한 칸씩 부호를 붙인다 — 이 장이 붙인 것은 부호가 있는 마지막 칸
    return "판정 " + signed[-1][-1] if signed else "빈 차로"


def marks(sc, img: np.ndarray) -> list:
    """차마다 P(칠함) · ?(반쯤 — 못 읽음) · D(가운데 점) · -(그대로)"""
    out = []
    for v, p in zip(sc.vehicles, R.read_paint(sc, img)):
        if p is None:
            out.append("?")
        elif p:
            out.append("P")
        else:
            cx, cy = v.x + v.w // 2, v.y + v.h // 2
            out.append("D" if (img[R.Y0 + cy - 1:R.Y0 + cy + 2, cx - 1:cx + 2] < 128).mean() >= 0.5 else "-")
    return out


def stray(sc, before: np.ndarray, after: np.ndarray) -> int:
    """차량 상자 밖(장면 영역 안)에서 새로 검어진 화소 수 — 원래 어두운 곳(무시 구역 · 빗금 · 글자 · 잔상 테두리)은 세지 않는다"""
    free = np.ones((R.FH, R.FW), bool)
    for v in sc.vehicles:
        free[max(0, v.y - 1):v.y + v.h + 1, max(0, v.x - 1):v.x + v.w + 1] = False
    b, a = before[R.Y0:R.Y0 + R.FH], after[R.Y0:R.Y0 + R.FH]
    return int(((a < 100) & (b >= 128) & free).sum())


@torch.no_grad()
def sample_next(net, cur: torch.Tensor, g: torch.Generator, steps: int) -> torch.Tensor:
    """입력 캔버스 → 다음 장 (train.rollout 의 한 장과 같은 오일러 적분)"""
    ts = torch.linspace(0, 1, steps + 1, device=cur.device)
    x = torch.randn(cur.shape, device=cur.device, generator=g)
    with torch.autocast("cuda", dtype=torch.bfloat16, enabled=cur.is_cuda):
        for k in range(steps):
            xh = net(cur, x, ts[k].repeat(len(cur))).float()
            x = x + (ts[k + 1] - ts[k]) * (xh - x) / (1 - ts[k]).clamp(min=0.05)
    return x.float().clamp(-1, 1)


def per_step(net, scs, dev, batch: int, steps: int):
    """① 맞는 캔버스에서 다음 장 하나 — 장 종류별 집계와 새 점·새 칠의 내역"""
    items = [(sc, k) for sc in scs for k in range(sc.n_frames)]
    g = torch.Generator(device=dev).manual_seed(7)
    stat = {k: Counter() for k in KINDS}
    dots, paints = Counter(), Counter()
    for i in range(0, len(items), batch):
        chunk = items[i:i + batch]
        x0 = np.stack([R.render(sc, k) for sc, k in chunk])
        want = np.stack([R.render(sc, k + 1) for sc, k in chunk])
        gen = T.to_u8(sample_next(net, T.to_f(torch.from_numpy(x0), dev), g, steps))
        notes, wnotes = D.read_row(R.GEO, gen, R.NOTE_ROW), D.read_row(R.GEO, want, R.NOTE_ROW)
        ans, wans = Q.read(R.GEO, gen), Q.read(R.GEO, want)
        for n, (sc, k) in enumerate(chunk):
            m0, m1, mw = marks(sc, x0[n]), marks(sc, gen[n]), marks(sc, want[n])
            bad = {"메모": notes[n] != wnotes[n], "표시": m1 != mw, "답": ans[n].strip() != wans[n].strip()}
            c = stat[kind(sc, k)]
            c["장"] += 1
            c["맞음"] += not any(bad.values())
            for name, b in bad.items():
                c[name] += b
            c["얼룩"] += stray(sc, x0[n], gen[n]) >= STRAY_PX
            for j, (p, q, w) in enumerate(zip(m0, m1, mw)):
                st, lane, _, ign = sc.facts[j]
                if p == "-" and (q == "D" or w == "D"):          # 새 점 (찍었거나 찍어야 했다)
                    if q == "D" and w == "D":
                        dots["맞는 차"] += 1
                    elif w == "D":
                        dots["찍어야 할 차에 안 찍음"] += 1
                    elif not st:
                        dots["움직이는 차"] += 1                    # 잔상을 못 읽었다
                    elif not lane or ign:
                        dots["세지 않는 멈춘 차 (차로 밖 · 무시 구역)"] += 1
                    else:
                        dots["차로 안 멈춘 차 — 순서·차로가 다름"] += 1
                if p != "P" and (q in "P?" or w == "P"):         # 새 칠 (칠했거나 칠해야 했다 — 반쯤도 칠한 것으로)
                    if w == "P":
                        paints["맞는 차" if q == "P" else "맞는 차를 반쯤" if q == "?" else "칠해야 할 차를 안 칠함"] += 1
                    elif sc.incident[j]:
                        paints["유고 후보 — 차례가 아님"] += 1
                    else:
                        paints[cat(sc, j)] += 1
    return stat, dots, paints


def per_vehicle(net, scs, arm: str, dev, batch: int, steps: int):
    """② 끝까지 굴린 캔버스 — 차 종류별로 칠함 · 반쯤 · 안 칠함"""
    tab = {c: Counter() for c in CATS}
    blot = 0
    for i in range(0, len(scs), batch):
        chunk = scs[i:i + batch]
        fin, _, _ = T.rollout(net, chunk, arm, dev, steps)
        for sc, img in zip(chunk, fin):
            for j, p in enumerate(R.read_paint(sc, img)):
                c = tab[cat(sc, j)]
                c["대"] += 1
                c["칠함" if p else "반쯤" if p is None else "안 칠함"] += 1
            blot += stray(sc, R.render(sc, 0), img) >= STRAY_PX
    return tab, blot / len(scs)


def pct(a: int, b: int) -> str:
    return f"{a / b:6.1%}" if b else "     -"


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--run", type=Path, required=True)
    ap.add_argument("--ckpt", type=Path, help="체크포인트 (기본 <run>/ckpt.pt — 학습이 도는 중엔 복사본을 준다)")
    ap.add_argument("--scenes")
    ap.add_argument("--labels")
    ap.add_argument("--n", type=int, default=256, help="--scenes 가 없을 때 개발 세트 크기")
    ap.add_argument("--batch", type=int, default=64)
    ap.add_argument("--sample-steps", type=int, default=10)
    ap.add_argument("--gpu", type=int)
    a = ap.parse_args()
    if a.gpu is not None:
        os.environ["CUDA_VISIBLE_DEVICES"] = str(a.gpu)   # CUDA 를 처음 쓰기 전이라 통한다
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    cfg = json.loads((a.run / "config.json").read_text(encoding="utf-8"))
    P.S = R.PX
    net = P.build(cfg["size"]).to(dev)
    s = torch.load(a.ckpt or a.run / "ckpt.pt", map_location=dev)
    net.load_state_dict(s["ema"])
    net.eval()
    if a.scenes:
        scs, name = R.load_set(a.scenes, a.labels), Path(a.scenes).stem
    else:
        scs, name = [R.test_scene("dev", i) for i in range(a.n)], "dev"
    arm, step = cfg["arm"], s["step"]
    out = {"run": a.run.name, "arm": arm, "size": cfg["size"], "step": step, "set": name, "n": len(scs), "sample_steps": a.sample_steps}
    print(f"== {a.run.name} · {step} 걸음 · {name} {len(scs)}장면 (EMA 가중치 · 오일러 {a.sample_steps}걸음)")

    if arm == "video":
        stat, dots, paints = per_step(net, scs, dev, a.batch, a.sample_steps)
        print("① 장별 — 맞는 캔버스를 넣고 다음 장 하나 (틀림 열은 겹칠 수 있다, 얼룩은 맞음 판정에 안 넣는다)")
        print(f"   {'종류':<8}{'장 수':>6}{'맞음':>8}{'메모 틀림':>10}{'표시 틀림':>10}{'답 틀림':>9}{'얼룩':>8}")
        tot = Counter()
        for k in KINDS:
            c = stat[k]
            tot.update(c)
            print(f"   {k:<8}{c['장']:>7}{pct(c['맞음'], c['장']):>9}{pct(c['메모'], c['장']):>11}{pct(c['표시'], c['장']):>11}{pct(c['답'], c['장']):>10}{pct(c['얼룩'], c['장']):>9}")
        print(f"   {'전체':<8}{tot['장']:>7}{pct(tot['맞음'], tot['장']):>9}{pct(tot['메모'], tot['장']):>11}{pct(tot['표시'], tot['장']):>11}{pct(tot['답'], tot['장']):>10}{pct(tot['얼룩'], tot['장']):>9}")
        for title, c in (("새 점", dots), ("새 칠", paints)):
            print(f"   {title}: " + " · ".join(f"{k} {v}" for k, v in c.most_common()))
        out["per_step"] = {k: dict(stat[k]) for k in KINDS}
        out["per_step_all"] = dict(tot)
        out["new_dots"], out["new_paints"] = dict(dots), dict(paints)

    tab, blot = per_vehicle(net, scs, arm, dev, a.batch, a.sample_steps)
    print("② 끝까지 굴린 마지막 캔버스 — 차 종류별 (유고 후보만 칠해야 맞다)")
    print(f"   {'종류':<16}{'대 수':>6}{'칠함':>8}{'반쯤':>8}{'안 칠함':>8}")
    for k in CATS:
        c = tab[k]
        print(f"   {k:<16}{c['대']:>7}{pct(c['칠함'], c['대']):>9}{pct(c['반쯤'], c['대']):>9}{pct(c['안 칠함'], c['대']):>9}")
    print(f"   차량 밖 얼룩이 있는 장면: {blot:.1%}")
    out["per_vehicle"] = {k: dict(tab[k]) for k in CATS}
    out["blot_scenes"] = round(blot, 4)
    (a.run / f"diag_{name}_s{step:07d}.json").write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    main()
