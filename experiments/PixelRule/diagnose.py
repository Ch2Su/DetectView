"""유고 규칙을 그림으로 — 어디서 막혔는지 보는 진단 (experiments/PixelRule, 설명은 README.md).

'다 맞힌 장면 비율'은 0 인 동안 아무것도 알려 주지 않는다 — 열 장을 이어 그려 한 장만 틀려도 0 이다. 이 도구는 둘을 따로 잰다:

  ① 한 장씩 쓰기의 **장별 정확도** — 맞는 캔버스를 넣고 다음 장 하나만 그리게 한다(논문 5.1 절의 per-step error 와 같은 재기).
     장의 종류(세기 · 빈 차로 · 판정 + / - · 칠하기 · 답 쓰기)마다 따로 내고, 잘못 찍은 점·잘못 칠한 차가 어떤 차인지 센다 —
     움직이는 차에 점을 찍으면 그림(잔상)을 못 읽는 것이고, 정체 판정이나 칠할 차를 틀리면 규칙을 못 배운 것이다.
     차 한 대를 표시하는 장(세기 · 칠하기)은 **고른 차**와 **목표 차에 그린 것**을 따로 센다.
  ② 끝까지 굴린 마지막 캔버스에서 **차 종류별로 칠한 비율**(두 방식 모두) — 유고 후보 · 움직이는 차 · 차로 밖 · 무시 구역 · 정지선·대기 · 정체 차로.
  ③ **짝 장면**(두 방식 모두) — 한 가지만 다른 두 장면에서 표적 차를 칠했는가: 표적의 잔상만 켜고 끈 짝(그림을 읽는가) ·
     같은 차로 다른 차 한 대로 멈춘 차 3대↔4대를 가른 짝(다른 차를 세어 판정하는가). 차 종류별 평균은 차 수·자리도 같이 달라진다.

채점은 train.py 의 평가와 같은 읽기(rule_task.read_paint · 메모 줄 · 답 칸)를 쓴다. 차량 상자 밖에 새로 생긴 검은 화소('얼룩')는
정답 여부에 넣지 않고 따로 센다 — rule_task.score 도 얼룩을 보지 않는다.

사용:
  python diagnose.py --run out/runs/<이름> [--ckpt <파일>] [--scenes out/sets/test.jsonl --labels out/sets/test.labels.jsonl] [--n 256] [--pairs 128] [--gpu 1]
      --ckpt 를 안 주면 <run>/ckpt.pt. **학습이 도는 중엔 복사본을 준다** — Windows 에선 이 도구가 파일을 열고 있는 순간
      학습기가 체크포인트를 바꿔 쓰면(os.replace) 그쪽이 실패해 학습이 죽는다.
      --scenes 를 안 주면 개발 세트(파이썬 판정) — 학습 도중엔 이쪽을 본다(시험 세트는 끝난 뒤의 정식 수치용).
  결과는 <run>/diag_<세트>_s<걸음>.json 에도 쓴다.
"""

from __future__ import annotations

import argparse
import json
import math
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
TOUCH_PX = 5   # 상자 안쪽에서 새로 검어진 화소가 이만큼이면 그 차를 '건드렸다' (세기 점 3×3 의 절반 넘게)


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


SUBS = ("풀이의 첫 장", "차로의 첫 대", "이어 세기")


def tally_sub(sc, k: int) -> str:
    """세기 장을 셋으로 — 읽어야 하는 것이 다르다: 풀이의 첫 장은 메모도 찍힌 점도 없다(늘 차로 A 의 첫 대),
    차로의 첫 대는 메모를 읽어 차로를 옮겨야 하고, 이어 세기는 그 차로에 이미 찍힌 점을 건너뛰어야 한다"""
    if k == 0:
        return SUBS[0]
    prev = sc.steps[k - 1]
    return SUBS[2] if prev[0] == "tally" and sc.lane_of[prev[2]] == sc.lane_of[sc.steps[k][2]] else SUBS[1]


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


def new_ink(sc, before: np.ndarray, after: np.ndarray) -> list:
    """차마다 상자 안쪽에서 새로 검어진 화소 수"""
    out = []
    for v in sc.vehicles:
        s = (slice(R.Y0 + v.y + 1, R.Y0 + v.y + v.h - 1), slice(v.x + 1, v.x + v.w - 1))
        out.append(int(((after[s] < 128) & (before[s] >= 128)).sum()))
    return out


def choose(sc, kd: str, tgt: int, touched: set, m0: list) -> str:
    """이 장이 건드린 차들을 목표(이 장이 표시해야 할 한 대)에 견준다 — '어느 차를 골랐나'만 본다(무엇을 그렸나는 따로)"""
    if touched == {tgt}:
        return "목표만"
    if tgt in touched:
        return "목표 + 다른 차"
    if not touched:
        return "아무 차도 안 건드림"
    if len(touched) > 1:
        return "목표 빼고 여러 대"
    j = next(iter(touched))
    if kd == "세기":
        if sc.facts[j][0] and sc.lane_of[j] >= 0 and m0[j] == "-":   # 멈췄고 차로에 들었고 아직 안 센 차
            return "한 대 — 차례가 아닌 셀 차 (같은 차로)" if sc.lane_of[j] == sc.lane_of[tgt] else "한 대 — 다른 차로의 셀 차"
        return "한 대 — 세면 안 되는 차"
    return "한 대 — 차례가 아닌 유고 후보" if sc.incident[j] and m0[j] != "P" else "한 대 — 유고 후보가 아닌 차"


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


def per_step(net, scs, dev, batch: int, steps: int, only=None):
    """① 맞는 캔버스에서 다음 장 하나 — 장 종류별 집계와 새 점·새 칠의 내역. only: 볼 장 번호들 (없으면 모든 장)"""
    items = [(sc, k) for sc in scs for k in range(sc.n_frames) if only is None or k in only]
    g = torch.Generator(device=dev).manual_seed(7)
    stat = {k: Counter() for k in KINDS}
    stat["세기 나눔"] = split = {s: Counter() for s in SUBS}   # KINDS 밖의 칸 — 세기 장을 tally_sub 로 나눈 집계
    dots, paints = Counter(), Counter()
    pick, form = {"세기": Counter(), "칠하기": Counter()}, {"세기": Counter(), "칠하기": Counter()}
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
            kd = kind(sc, k)
            if kd in pick:   # 차 한 대를 표시하는 장 — 고른 차와 그린 것을 따로 센다 (같은 '틀림'이어도 까닭이 다르다)
                tgt = sc.steps[k][2 if kd == "세기" else 1]
                touched = {j for j, px in enumerate(new_ink(sc, x0[n], gen[n])) if px >= TOUCH_PX}
                chose = choose(sc, kd, tgt, touched, m0)
                pick[kd][chose] += 1
                if kd == "세기":
                    c = split[tally_sub(sc, k)]
                    c["장"] += 1
                    c["맞음"] += not any(bad.values())
                    c["메모 맞음"] += not bad["메모"]
                    c["목표만"] += chose == "목표만"
                drew = {"P": "칠", "?": "반쯤 칠"}
                if kd == "세기":
                    drew["D"] = "점"
                form[kd][drew.get(m1[tgt], "그 밖의 자국" if tgt in touched else "안 건드림")] += 1
            c = stat[kd]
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
    return stat, dots, paints, pick, form


_PS = {"세기": "tally", "빈 차로": "empty", "판정 +": "verdict_pos", "판정 -": "verdict_neg", "칠하기": "paint", "답 쓰기": "answer"}


def step_summary(stat, pick) -> dict:
    """장별 정확도 한 줄 (ps_*) — 학습 도중 평가(train.py --step-eval · --variant first)가 evals.jsonl 에 남긴다.
    ps_<종류>: 그 종류의 장을 맞힌 비율, ps_<종류>_target_only: 목표 차만 건드린 비율(맞게 그렸는지는 안 본다), ps_n: 본 장 수"""
    out, tot = {}, Counter()
    for k in KINDS:
        tot.update(stat[k])
        if stat[k]["장"]:
            out[f"ps_{_PS[k]}"] = round(stat[k]["맞음"] / stat[k]["장"], 4)
    for kd in pick:
        if stat[kd]["장"]:
            out[f"ps_{_PS[kd]}_target_only"] = round(pick[kd]["목표만"] / stat[kd]["장"], 4)
    for s, key in zip(SUBS, ("first", "lane_first", "cont")):   # 세기 장을 나눠서 — 첫 장만 오르는지 이어 세기도 오르는지
        c = stat.get("세기 나눔", {}).get(s)
        if c and c["장"]:
            out[f"ps_tally_{key}"] = round(c["맞음"] / c["장"], 4)
    out["ps_all"], out["ps_n"] = round(tot["맞음"] / max(1, tot["장"]), 4), tot["장"]
    return out


def _flip(sc, j: int):
    """차 j 의 멈춤↔움직임(잔상)만 바꾼 장면 — 잔상을 그릴 자리가 없으면 None"""
    vs = [R.Vehicle(v.x, v.y, v.w, v.h, v.stationary, v.gx, v.gy) for v in sc.vehicles]
    v = vs[j]
    if not v.stationary:
        v.stationary, v.gx, v.gy = True, 0, 0
        return R.Scene(sc.zones, vs, sc.fills, sc.labels, mark=sc.mark)
    taken = [(lx, ly, lx + Q.CW, ly + Q.CH) for lx, ly in sc.labels.values()]
    for i, o in enumerate(sc.vehicles):
        if i != j:
            taken.append((o.x, o.y, o.x + o.w, o.y + o.h))
            if not o.stationary:
                taken.append((o.x + o.gx, o.y + o.gy, o.x + o.gx + o.w, o.y + o.gy + o.h))
    for a in range(16):   # 장면 생성기와 같은 조건 — 프레임 안이고 글자·다른 상자와 2px 넘게 떨어진다
        gx, gy = round(4 * math.cos(a * math.pi / 8)), round(4 * math.sin(a * math.pi / 8))
        g = (v.x + gx, v.y + gy, v.x + gx + v.w, v.y + gy + v.h)
        if g[0] >= 0 and g[1] >= 0 and g[2] <= R.FW and g[3] <= R.FH and not any(R._hit(g, q, 2) for q in taken):
            v.stationary, v.gx, v.gy = False, gx, gy
            return R.Scene(sc.zones, vs, sc.fills, sc.labels, mark=sc.mark)
    return None


def _pair(sc, what: str):
    for j, (st, _, stop, _) in enumerate(sc.facts):
        li = sc.lane_of[j]
        if li < 0 or stop:        # 표적은 차로 안(무시 구역 밖) · 정지선·대기 밖 — 멈췄는가와 정체만 정답을 가른다
            continue
        c = sc.count.get(li, 0)
        if what == "잔상":         # 표적 말고 멈춘 차가 2대 이하인 차로 — 표적이 멈춰도 정체가 아니다
            ks = [j] if c - st <= 2 else []
        else:                      # 같은 차로의 다른 차 한 대가 멈춘 차 3대↔4대를 가른다
            ks = [k for k, v in enumerate(sc.vehicles) if st and k != j and sc.lane_of[k] == li and ((c == 4 and v.stationary) or (c == 3 and not v.stationary))]
        for k in ks:
            other = _flip(sc, k)
            if other is not None:
                yes, no = (sc, other) if sc.incident[j] else (other, sc)
                assert yes.incident[j] and not no.incident[j]
                if what == "잔상":   # 다른 차의 정답은 그대로다
                    assert all(a == b for i, (a, b) in enumerate(zip(yes.incident, no.incident)) if i != j)
                return yes, no, j
    return None


def pairs(what: str, want: int, variant=(), pool: int = 6000) -> list:
    """**한 가지만 다른** 짝 장면 (표적을 칠해야 하는 쪽, 칠하면 안 되는 쪽, 표적 차) — 차 종류별 평균은 다른 것(차 수 · 자리)도 같이 달라진다.
    '잔상': 표적 차의 잔상만 켜고 끈다 → 그림(멈춤·움직임)을 읽는가.  '정체': 같은 차로 다른 차 한 대의 잔상만 바꾼다 → 다른 차를 세어 판정하는가."""
    out = []
    for i in range(pool):
        if len(out) >= want:
            break
        p = _pair(R.test_scene("probe", i, variant), what)
        if p:
            out.append(p)
    return out


def probe(net, prs, arm: str, dev, batch: int, steps: int) -> Counter:
    """짝의 두 장면을 같은 잡음으로 끝까지 굴려 표적 차를 칠했는지 본다"""
    res = Counter()
    for i in range(0, len(prs), batch):
        chunk = prs[i:i + batch]
        fy, _, _ = T.rollout(net, [p[0] for p in chunk], arm, dev, steps)
        fn, _, _ = T.rollout(net, [p[1] for p in chunk], arm, dev, steps)
        for (yes, no, j), a, b in zip(chunk, fy, fn):
            py, pn = R.read_paint(yes, a)[j], R.read_paint(no, b)[j]
            res["짝"] += 1
            res["칠해야 하는 쪽에서 칠함"] += py is True
            res["칠하면 안 되는 쪽에서 칠함"] += pn is True
            res["둘 다 맞음"] += py is True and pn is False
    return res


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
    ap.add_argument("--set", default="dev", help="--scenes 가 없을 때 쓸 고정 장면 묶음의 이름 (overfit = train.py --fixed-scenes 가 가르친 장면)")
    ap.add_argument("--n", type=int, default=256, help="--scenes 가 없을 때 그 묶음에서 쓸 장면 수")
    ap.add_argument("--pairs", type=int, default=128, help="짝 장면 수 (종류마다 — 0 이면 건너뛴다. 한 장씩 쓰기는 짝마다 두 번 끝까지 굴려 오래 걸린다)")
    ap.add_argument("--batch", type=int, default=64)
    ap.add_argument("--sample-steps", type=int, default=10)
    ap.add_argument("--weights", choices=("ema", "model"), default="ema",
                    help="평균 가중치(EMA 0.999 — 평가의 기본) / 학습 중인 가중치. 걸음이 수천뿐이면 EMA 에 첫 무작위 가중치가 남아 있다(3,000걸음에 5%)")
    ap.add_argument("--gpu", type=int)
    a = ap.parse_args()
    if a.gpu is not None:
        os.environ["CUDA_VISIBLE_DEVICES"] = str(a.gpu)   # CUDA 를 처음 쓰기 전이라 통한다
    dev = "cuda" if torch.cuda.is_available() else "cpu"
    cfg = json.loads((a.run / "config.json").read_text(encoding="utf-8"))
    P.S = R.PX
    net = P.build(cfg["size"]).to(dev)
    s = torch.load(a.ckpt or a.run / "ckpt.pt", map_location=dev)
    net.load_state_dict(s[a.weights])
    net.eval()
    wname = "EMA 가중치" if a.weights == "ema" else "학습 중인 가중치"
    variant = R.parse_variant(cfg.get("variant", ""))   # 줄인 과제로 가르친 실행은 같은 식으로 줄인 장면으로 잰다
    first = "first" in variant
    if a.scenes:
        if variant:
            raise SystemExit("줄인 과제(--variant)로 가르친 실행은 --scenes 없이 잰다 — 고정 시험 세트는 줄이지 않은 장면이다")
        scs, name = R.load_set(a.scenes, a.labels), Path(a.scenes).stem
    else:
        scs, name = [R.test_scene(a.set, i, variant) for i in range(a.n)], a.set
    arm, step = cfg["arm"], s["step"]
    out = {"run": a.run.name, "arm": arm, "size": cfg["size"], "step": step, "set": name, "n": len(scs), "sample_steps": a.sample_steps, "weights": a.weights,
           "variant": sorted(variant)}
    print(f"== {a.run.name} · {step} 걸음 · {name} {len(scs)}장면 ({wname} · 오일러 {a.sample_steps}걸음)" + (f" · 줄인 과제 {','.join(sorted(variant))}" if variant else ""))

    if arm == "video":
        stat, dots, paints, pick, form = per_step(net, scs, dev, a.batch, a.sample_steps, only=(0,) if first else None)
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
        for kd in pick:
            n = stat[kd]["장"]
            print(f"   {kd} 장에서 건드린 차: " + " · ".join(f"{k} {v / n:.1%}" for k, v in pick[kd].most_common()))
            print(f"   {kd} 장에서 목표 차에 그린 것: " + " · ".join(f"{k} {v / n:.1%}" for k, v in form[kd].most_common()))
        print("   세기 장을 나눠서: " + " · ".join(f"{s_} {c['장']}장 맞음 {pct(c['맞음'], c['장']).strip()} (메모 맞음 {pct(c['메모 맞음'], c['장']).strip()} · 목표만 {pct(c['목표만'], c['장']).strip()})"
                                              for s_, c in stat["세기 나눔"].items() if c["장"]))
        out["tally_split"] = {s_: dict(c) for s_, c in stat["세기 나눔"].items()}
        out["per_step"] = {k: dict(stat[k]) for k in KINDS}
        out["per_step_all"] = dict(tot)
        out["new_dots"], out["new_paints"] = dict(dots), dict(paints)
        out["picked"], out["drawn_on_target"] = {k: dict(v) for k, v in pick.items()}, {k: dict(v) for k, v in form.items()}

    name_out = a.run / f"diag_{name}_s{step:07d}{'' if a.weights == 'ema' else '_online'}.json"
    if first:   # 첫 장만 배운 모델은 끝까지 굴릴 수 없다 — ② ③ 은 건너뛴다
        name_out.write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")
        return

    tab, blot = per_vehicle(net, scs, arm, dev, a.batch, a.sample_steps)
    mark = "mark" in variant   # 한 번에 모두 칠하기 — 정체 예외가 없어 정체 차로의 멈춘 차도 '유고 후보'(칠할 차) 줄에 든다
    print("② 끝까지 굴린 마지막 캔버스 — 차 종류별 (유고 후보만 칠해야 맞다" + (" — 줄인 과제 mark: 정체 차로의 멈춘 차도 유고 후보 줄에 든다)" if mark else ")"))
    print(f"   {'종류':<16}{'대 수':>6}{'칠함':>8}{'반쯤':>8}{'안 칠함':>8}")
    for k in CATS:
        c = tab[k]
        print(f"   {k:<16}{c['대']:>7}{pct(c['칠함'], c['대']):>9}{pct(c['반쯤'], c['대']):>9}{pct(c['안 칠함'], c['대']):>9}")
    print(f"   차량 밖 얼룩이 있는 장면: {blot:.1%}")
    out["per_vehicle"] = {k: dict(tab[k]) for k in CATS}
    out["blot_scenes"] = round(blot, 4)
    out["shortcuts"] = {k: round(v, 4) for k, v in R.shortcuts(scs).items()}
    print("   견줄 값 — 규칙 일부만 아는 풀이의 solved(자기가 칠한 수를 답으로 쓴다): " + " · ".join(f"{k} {v:.1%}" for k, v in out["shortcuts"].items()))

    if a.pairs:
        print("③ 짝 장면 — 한 가지만 다른 두 장면에서 표적 차를 칠했는가 (같은 잡음 · 끝까지 굴림 · 규칙대로면 100% / 0% / 100%)")
        out["pairs"] = {}
        for what, note in (("잔상", "표적 차의 잔상만 켜고 끔"), ("정체", "같은 차로 다른 차 한 대로 멈춘 차 3대↔4대")):
            if mark and what == "정체":   # 정체 규칙이 없는 과제다 — 두 쪽 다 칠하는 것이 정답이라 짝이 되지 않는다
                continue
            if "nomove" in variant:        # 잔상을 본 적이 없는 모델이다 — 짝은 잔상을 켜고 끄는 것이라 물을 수 없다
                continue
            r = probe(net, pairs(what, a.pairs, variant), arm, dev, a.batch, a.sample_steps)
            n = r["짝"]
            print(f"   {what} ({note}) 짝 {n}개: 칠해야 하는 쪽 {pct(r['칠해야 하는 쪽에서 칠함'], n)} · 칠하면 안 되는 쪽 {pct(r['칠하면 안 되는 쪽에서 칠함'], n)} · 둘 다 맞음 {pct(r['둘 다 맞음'], n)}")
            out["pairs"][what] = dict(r)
    name_out.write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    main()
