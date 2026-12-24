"""영상 → 차마다 궤적 토큰 (experiments/PixelRule, 설명은 README.md '실제 영상으로 — 궤적 토큰').

`token_rule.py` 가 보인 것: 유고 규칙처럼 좌표로 쓸 수 있는 판정은 작은 모델이 금방 배운다. 규칙을 코드로 못 쓰는 판정(멈춘 차가 돌발인가)을 같은 꼴로 배우게 하려면
실제 영상의 정답이 필요하다 — 이 파일은 그 받는 쪽이다: `TrackerCheck tracks`(앱의 검출기 · 추적기)가 남긴 프레임별 박스를 **트랙마다 고정 간격 궤적**으로 바꾼다.
학습은 아직 없다(정답이 붙은 영상이 모여야 한다).

  make <tracks.jsonl> [--label <label.json>] [--roi <영상.roi.json>] [--out <.npz>] [--step 0.5] [--min-sec 0.5]
  show <.npz> [--top 12]
  sheet <tracks.jsonl> <프레임.png> --t <초> [--min-stat 3] [--whole] [--out <.png>]     그 시각의 화면(`TrackerCheck frame`)에 오래 멈춘 트랙의 번호를 그린다 — 정답 점을 찍을 차를 고르려고

만드는 것(.npz):
  traj  (N, T, 6)  트랙 × 시각 — [보였나, 가운데 x, 발 y, 폭, 높이, 멈춤] (좌표는 프레임 0~1. 발 = 상자 아래 가운데 — 앱의 구역 판정과 같은 점)
  cls · track_id · seg · hits · first_s · last_s · stat_s(가장 길게 이어 멈춘 초 — 관측 사이 공백도 넣는다) · stat_cont_s(같은 것을 1.5초 넘는 공백에서 끊은 값 — 앱의 유고 규칙처럼)
  · max_gap_s(관측 사이 가장 긴 공백) · label(1 돌발 · 0 아님 · -1 모름) · role(1 문제 차량 · 2 출동 차량 · 3 둘이 한 상자 · 0 그 밖)  (N,)
  남길 트랙은 정답을 보지 않고 고른다(--min-sec 넘게 보였거나 같은 차로 보이는 조각과 합쳐 그만큼 걸친 것 — kept_tracks)
  grid_s (T,) 각 칸의 시각 · grid_state (T,) 0 = 추적함 · 1 = 화면이 움직이는 중 · 2 = 검게 끊김 · 3 = 프레임 없음
  meta   JSON 글 — 영상 이름 · 크기 · 영상 단위 정답 · 구역(있으면)

정답 파일(--label — 영상을 본 사람·판단 도구가 남긴다):
  {"incident": true, "type": "교통사고", "marks": [{"t": 5.0, "x": 0.42, "y": 0.46}, {"t": 5.0, "box": [0.50, 0.30, 0.58, 0.41], "role": "responder"}]}
  - incident: 이 영상에 돌발이 보이는가. false 면 모든 트랙이 0(돌발 아님)
  - marks: 돌발 차량마다 표시 하나 — t 초의 화면에서 그 차 위의 점(x, y) 또는 그 차의 상자(box = x1, y1, x2, y2). 좌표는 프레임 0~1.
    점은 그 점을 품은 상자 가운데 가장 작은 트랙, 상자는 IoU 가 가장 큰 트랙(≥ 0.5)에 붙는다 — 사람이 차 앞에 서 있는 붐비는 장면은 상자가 안전하다.
    role: subject(문제가 생긴 차량 — 사고·고장. 기본값) · responder(출동 차량) · both(검출기가 둘을 한 상자로 묶은 트랙 — 구난차에 실린 고장차 등) · unsure(돌발인지 모르겠는 차 — 그 트랙은 -1)
    · normal(멈췄지만 돌발이 아닌 차 — 정체·신호대기의 오경보. 그 트랙은 "unmarked": "unknown" 이어도 0 — 앱의 검수가 '정상'을 이렇게 쓴다, 2026-12-12 사용자 결정).
    subject · responder · both 는 모두 label 1 이고(사용자 결정 2026-12-12 — 출동 차량도 돌발로 둔다) role 칸에 따로 남는다(1 · 2 · 3 — 출동 차량을 빼고도 맞히는지 따로 보려고)
  - **돌발 차량을 다 표시해야 한다**(표시 안 한 차는 '돌발 아님' 0 으로 배운다). 다 표시했다고 못 하는 영상은 "unmarked": "unknown" — 표시 안 한 트랙이 모두 -1.
    incident 가 true 인데 marks 가 없어도 모든 트랙이 -1 이다(영상 단위 정답만 meta 에 남는다)
  - 같은 차의 트랙이 끊겼다 다시 잡히면(앞을 큰 차가 가리면 번호가 바뀐다 — test5 38.4초) 같은 구간 · 겹치지 않는 시간 · 같은 자리(가운데 상자끼리 IoU ≥ 0.5)의 트랙에도 같은 역할을 잇는다.
    안 이으면 돌발 차량의 뒷부분이 '돌발 아님'으로 들어간다
  - 표시가 어느 트랙에도 안 맞으면(검출기가 그 차를 못 봤다) 알리고, 그 점을 한 번이라도 품은 트랙은 -1 로 둔다(그 차의 조각일 수 있다)
  - 앱(DetectView 의 검수 — 유고 후보 행에서 정상 · 돌발 · 판단 보류를 고르고 놓친 사고를 찍는다)이 영상 옆에 `<영상>.label.json` 으로 이 꼴을 쓴다.
    표시마다 src(candidate 규칙의 후보 · manual 사용자가 찍은 차) · track · label · from · view(후보를 선언한 화면 번호) 칸이 더 붙는데 여기선 읽지 않는다. 앱은 기본으로 "unmarked": "unknown" 을 쓰고
    사용자가 [검수 끝]을 누르면 뺀다(그때 incident 는 돌발 표시가 하나라도 있는지). 손으로 쓴 incident: true(표시 없는 영상 단위 정답)를 앱이 다시 쓸 땐
    "incident_by_hand": true 가 같이 붙는다 — 앱이 그 값을 낮추지 않으려고 남기는 칸이라 여기선 읽지 않는다(2026-12-18)
  - 표시 안 한 트랙이라도 -1 로 두는 것: 표시한 자리에 겹쳐 있는 트랙(같은 차를 검출기가 두 상자로 내거나 다른 시각에 다시 잡은 것) · 돌발 영상에서 검출기가 출동 차량이라 한 트랙
    (사람은 한두 장면에만 표시한다 — 그 밖의 시각에 오가는 출동 차량은 보지 않았다)
"""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

import numpy as np

CLASSES = ("person", "car", "motorcycle", "truck", "bus", "scooter", "bicycle", "pickup", "responder", "cone")   # 앱의 TargetClasses 순서
STATES = {"ok": 0, "moving": 1, "blank": 2}
SAME_CAR_IOU = 0.5    # 끊긴 트랙을 같은 차로 잇는 문턱 (추적기의 RelinkIouThreshold 와 같은 값)
MARK_BOX_IOU = 0.5    # 상자로 준 표시가 트랙에 붙는 문턱
MARK_BOX_IOU_LOOSE = 0.3   # 트랙의 상자가 표시의 가운데를 품을 때의 문턱
ROLE_ORDER = ("subject", "both", "responder", "unsure", "normal")   # 한 트랙에 표시가 여럿일 때 이기는 순서 (정상은 다른 표시가 없을 때만)
ROLE_CODE = {"subject": 1, "responder": 2, "both": 3}       # role 칸의 값 (0 = 그 밖)
INSIDE_IOS = 0.8      # 표시된 트랙의 상자 안에 이만큼 들어앉은 트랙은 '아님'으로 넣지 않는다(모름)
MARK_STILL_S = 1.0    # 점 표시가 다른 시각의 트랙에 붙으려면 그 트랙이 이만큼은 이어 멈췄어야 한다
SHEET_WINDOW_S = 1.5  # 번호 그림에 그릴 트랙 — 그 시각 앞뒤 이만큼 안에 잡힌 것(깜빡이는 트랙도 보이게)
MARK_WINDOW_S = 1.0   # 점을 찍은 시각 앞뒤로 이만큼 안의 관측에서 찾는다 (찍은 시각이 몇 프레임 어긋나도 되게)
STAT_GAP_MS = 1500    # stat_cont_s 가 끊는 관측 공백 — 앱 IncidentDetector 의 LostMs (못 본 시간은 정차로 세지 않는다)


def load(path: Path):
    """→ (머리 줄, 프레임 목록 [(ms, seg, state)], 트랙별 관측 {id: [(ms, x, y, w, h, 멈춤, 라벨, seg)]})"""
    with path.open(encoding="utf-8") as f:
        head = json.loads(f.readline())
        frames, obs = [], defaultdict(list)
        for line in f:
            r = json.loads(line)
            frames.append((r["ms"], r["seg"], STATES[r["state"]]))
            for tid, label, _conf, x, y, w, h, stat in r["dets"]:
                if tid > 0:   # 0 = 추적기에 넣지 않은 프레임의 박스(화면이 움직이는 중)
                    obs[tid].append((r["ms"], x, y, w, h, stat, label, r["seg"]))
    return head, frames, obs


def longest_run_s(o: list, max_gap_ms: float | None = None) -> float:
    """가장 길게 이어 멈춘 시간(초) — 멈춤 깃발이 이어진 관측의 처음~끝.
    max_gap_ms 가 없으면 관측 사이의 공백도 멈춘 시간에 넣는다(검출이 깜빡이는 먼 차 — 26초에 수십 번만 잡혀도 한 번 길게 선 것으로 센다: 번호 그림 --min-stat · 표시의 대체 경로).
    있으면 그보다 긴 공백에서 끊는다 — 앱의 유고 규칙처럼 못 본 시간을 정차로 세지 않는 값(stat_cont_s)"""
    best, start, prev = 0.0, None, None
    for ms, *_r, stat, _l, _s in o:
        if max_gap_ms is not None and prev is not None and ms - prev >= max_gap_ms:
            start = None
        prev = ms
        if stat:
            start = ms if start is None else start
            best = max(best, ms - start)
        else:
            start = None
    return best / 1000


def max_gap_s(o: list) -> float:
    """관측 사이의 가장 긴 공백(초) — 처음 본 때부터 마지막으로 본 때 사이"""
    return max((b[0] - a[0] for a, b in zip(o, o[1:])), default=0.0) / 1000


def mark_point(m: dict, fw: int, fh: int) -> tuple:
    """표시의 점(픽셀) — 상자로 준 표시는 그 가운데"""
    if "box" in m:
        x1, y1, x2, y2 = m["box"]
        return (x1 + x2) / 2 * fw, (y1 + y2) / 2 * fh
    return m["x"] * fw, m["y"] * fh


def mark_track(obs: dict, frames: list, fw: int, fh: int, m: dict) -> int | None:
    """표시 하나 → 트랙. 점이면 그 시각 언저리에 점을 품은 상자 가운데 가장 작은 트랙, 상자면 그 시각 언저리의 상자와 IoU 가 가장 큰 트랙(≥ MARK_BOX_IOU).
    그 시각에 트랙이 없으면(검출기가 그 순간 놓쳤다) 같은 구간에서 가운데 상자가 그 자리인 트랙 — 서 있는 차는 다른 시각에 잡혔을 수 있다(점은 MARK_STILL_S 넘게 멈춘 트랙만)"""
    t = m["t"] * 1000
    px, py = mark_point(m, fw, fh)
    box = (m["box"][0] * fw, m["box"][1] * fh, (m["box"][2] - m["box"][0]) * fw, (m["box"][3] - m["box"][1]) * fh) if "box" in m else None
    seg = min(frames, key=lambda f: abs(f[0] - t))[1]   # 표시한 시각의 구간 — 앞뒤 1초 안에 화면 전환이 있으면 다른 화면의 트랙에 붙을 수 있었다 (2026-12-12 GPT-6.3 Astra 리뷰)
    best = None
    for tid, o in obs.items():
        near = [r for r in o if abs(r[0] - t) <= MARK_WINDOW_S * 1000 and r[7] == seg]
        if not near:
            continue
        _ms, x, y, w, h, *_ = min(near, key=lambda r: abs(r[0] - t))
        if box:
            # 사람은 보이는 부분만 그리고 검출기는 가려진 데까지 넓게 잡는다 — 표시의 가운데를 품은 상자는 낮은 문턱으로도 받는다
            v = iou(box, (x, y, w, h))
            if (v >= MARK_BOX_IOU or (v >= MARK_BOX_IOU_LOOSE and x <= px <= x + w and y <= py <= y + h)) and (best is None or v > best[0]):
                best = (v, tid)
        elif x <= px <= x + w and y <= py <= y + h and (best is None or -w * h > best[0]):
            best = (-w * h, tid)
    if best is None:   # 그 시각엔 안 잡혔다 — 같은 구간에서 그 자리에 서 있던 트랙(검출이 깜빡이는 먼 차는 30초에 몇 번만 잡힌다)
        for tid, o in obs.items():
            if o[0][7] != seg:
                continue
            mb = median_box(o)
            if box:
                v = iou(box, mb)
                ok = v >= MARK_BOX_IOU
            else:
                v = -mb[2] * mb[3]
                ok = mb[0] <= px <= mb[0] + mb[2] and mb[1] <= py <= mb[1] + mb[3] and longest_run_s(o) >= MARK_STILL_S
            if ok and (best is None or v > best[0]):
                best = (v, tid)
    return best[1] if best else None


def majority(labels: list) -> str:
    """트랙 안에서 가장 자주 나온 라벨 (같은 차가 car↔truck 로 흔들린다). 동률이면 트랙에서 먼저 나온 라벨 —
    예전엔 set 의 순서를 따라 PYTHONHASHSEED 마다 달랐다(충훈_2 #66 pickup 20 · car 20 — 2026-12-12 GPT-6.3 Astra 리뷰)"""
    return Counter(labels).most_common(1)[0][0]


def median_box(o: list) -> tuple:
    return tuple(float(np.median([r[k] for r in o])) for k in (1, 2, 3, 4))


def iou(a: tuple, b: tuple) -> float:
    iw = min(a[0] + a[2], b[0] + b[2]) - max(a[0], b[0])
    ih = min(a[1] + a[3], b[1] + b[3]) - max(a[1], b[1])
    inter = max(0.0, iw) * max(0.0, ih)
    return inter / (a[2] * a[3] + b[2] * b[3] - inter)


def same_car(obs: dict, marked) -> dict:
    """찍힌 트랙과 같은 차로 보이는 끊긴 트랙 {이은 트랙: 찍힌 트랙} — 같은 구간 · 시간이 겹치지 않음 · 가운데 상자끼리 IoU ≥ SAME_CAR_IOU (움직이는 차는 가운데 상자가 어긋나 안 걸린다).
    두 번 넘게 끊긴 차도 잇는다 — 조각마다 **찍힌 트랙과** 견주고(잘 맞는 조각부터), 이미 이은 조각과 시간이 겹치는 트랙은 잇지 않는다(한 차는 한 때에 한 상자).
    예전엔 이은 조각과 다시 견줘 사슬로 번졌다 — 찍힌 트랙과 같은 때에 보인 옆 차도 중간 조각을 거쳐 같은 차가 될 수 있었다(2026-12-12 GPT-6.3 Astra 리뷰 · 그때 정답엔 그런 이음이 없었다).
    시간 상한은 두지 않는다 — 깜빡이는 먼 출동 차량의 조각은 2~18초씩 떨어져 잡힌다(ITS-2265)"""
    more = {}
    boxes = {tid: median_box(o) for tid, o in obs.items()}
    for src in marked:
        o0 = obs[src]
        spans = [(o0[0][0], o0[-1][0])]
        cands = [(iou(boxes[src], boxes[tid]), tid) for tid, o in obs.items() if tid not in marked and tid not in more and o[0][7] == o0[0][7]]
        for v, tid in sorted(cands, key=lambda c: (-c[0], c[1])):
            if v < SAME_CAR_IOU:
                break
            o = obs[tid]
            if any(not (o[0][0] > b or o[-1][0] < a) for a, b in spans):
                continue
            more[tid] = src
            spans.append((o[0][0], o[-1][0]))
    return more


def kept_tracks(obs: dict, min_sec: float) -> list:
    """궤적으로 남길 트랙 — **정답을 보지 않고** 고른다: min_sec 넘게 보였거나, 같은 차로 보이는 다른 조각(같은 구간 · 시간이 겹치지 않음 · 가운데 상자 IoU ≥ SAME_CAR_IOU)과
    합쳐 min_sec 넘게 걸친 트랙. 예전엔 정답이 붙은 트랙만 짧아도 남겨, 남은 짧은 트랙은 모두 돌발이었다(0.5초 미만 8개 — 돌발 8 · 아님 0, 2026-12-12 GPT-6.3 Astra 리뷰).
    고르는 방식이 정답과 엮이면 모델이 그것을 읽는다 — 쓸 때(정답 없는 영상)는 그렇게 고를 수 없다.
    조각을 받는 까닭: 검출이 깜빡이는 먼 차는 한 프레임짜리 조각 여럿으로만 잡힌다(ITS-2265 의 출동 차량 — 0.5초 문턱만 걸면 그 영상의 정답이 다 빠진다)"""
    span = {tid: (o[0][0], o[-1][0]) for tid, o in obs.items()}
    boxes = {tid: median_box(o) for tid, o in obs.items()}
    keep = []
    for tid, o in sorted(obs.items()):
        a, b = span[tid]
        if (b - a) / 1000 >= min_sec or any(
                other != tid and p[0][7] == o[0][7] and (span[other][0] > b or span[other][1] < a)
                and (max(b, span[other][1]) - min(a, span[other][0])) / 1000 >= min_sec and iou(boxes[tid], boxes[other]) >= SAME_CAR_IOU
                for other, p in obs.items()):
            keep.append(tid)
    return keep


def read_zones(path: Path) -> list:
    """앱의 구역 파일(<영상>.roi.json 판 2) → [{kind, view, points}] — 좌표는 이미 프레임 0~1. 뷰의 기준 화면(그림)은 버린다"""
    d = json.loads(path.read_text(encoding="utf-8"))
    return [{"kind": z["kind"], "view": z.get("view", 0), "points": z["points"]} for z in d.get("zones", [])]


def make(a) -> None:
    head, frames, obs = load(a.tracks)
    fw, fh = head["fw"], head["fh"]
    if not frames:
        raise SystemExit("프레임이 없다")
    t0 = frames[0][0]
    step = a.step * 1000
    T = int((frames[-1][0] - t0) // step) + 1
    grid = t0 + step * np.arange(T)

    fms = np.array([f[0] for f in frames])
    near = np.abs(fms[None, :] - grid[:, None]).argmin(1)          # 칸마다 가장 가까운 프레임
    grid_state = np.where(np.abs(fms[near] - grid) <= step / 2, np.array([f[2] for f in frames])[near], 3).astype(np.int8)

    label_doc = json.loads(a.label.read_text(encoding="utf-8")) if a.label else None
    # 표시 → 트랙의 역할. 한 트랙에 표시가 여럿이면 앞선 역할이 이긴다(문제 차량 > 출동 차량 > 모름 > 정상)
    marked, missed = {}, []
    for m in sorted((label_doc or {}).get("marks", []), key=lambda m: ROLE_ORDER.index(m.get("role", "subject"))):
        tid = mark_track(obs, frames, fw, fh, m)
        if tid:
            marked.setdefault(tid, m.get("role", "subject"))
        else:
            missed.append(m)
    linked = same_car(obs, marked)
    marked.update({tid: marked[src] for tid, src in linked.items()})
    # '아님'으로 넣으면 안 되는 트랙(-1 로 둔다) — 사람은 영상의 한두 장면에만 표시했고 검출기는 같은 차를 여러 트랙으로 낸다:
    #  · 표시한 자리에 있는 다른 트랙(같은 구간 · 가운데 상자가 표시의 가운데를 품는다 — 같은 차의 겹친 상자거나 다른 시각의 조각)
    #  · 못 맞춘 표시의 점을 한 번이라도 품은 트랙
    #  · 돌발 영상에서 검출기가 출동 차량이라 한 트랙(표시한 장면 밖에서 오가는 출동 차량 — 사람이 보지 않았다)
    # 정상 표시(normal)는 넣지 않는다 — 그 자리의 다른 트랙(같은 차의 조각)이 '아님'이 되는 건 맞다
    shadow = set()
    for m in (label_doc or {}).get("marks", []):
        if m.get("role") == "normal":
            continue
        px, py = mark_point(m, fw, fh)
        seg = min(frames, key=lambda f: abs(f[0] - m["t"] * 1000))[1]
        for tid, o in obs.items():
            mx, my, mw, mh = median_box(o)
            if o[0][7] == seg and mx <= px <= mx + mw and my <= py <= my + mh:
                shadow.add(tid)
    for m in missed:
        if m.get("role") == "normal":
            continue
        px, py = mark_point(m, fw, fh)
        shadow |= {tid for tid, o in obs.items() if any(r[1] <= px <= r[1] + r[3] and r[2] <= py <= r[2] + r[4] for r in o)}
    # · 표시된 트랙의 상자 안에 거의 다 들어앉은 트랙(같은 차의 조각 — 구난차 상자 안에 따로 잡힌 실린 차, 차 옆에 붙어 선 사람)
    for tid, role in marked.items():
        if role not in ROLE_CODE:
            continue
        ax, ay, aw, ah = median_box(obs[tid])
        for other, o in obs.items():
            bx, by, bw, bh = median_box(o)
            ix = max(0.0, min(ax + aw, bx + bw) - max(ax, bx)) * max(0.0, min(ay + ah, by + bh) - max(ay, by))
            if other not in marked and o[0][7] == obs[tid][0][7] and bw * bh > 0 and ix / (bw * bh) >= INSIDE_IOS:
                shadow.add(other)
    # 출동 차량 트랙은 따로 — 사람이 '정상'이라 표시한 출동 차량은 그 표시대로 0
    resp_shadow = {tid for tid, o in obs.items() if majority([r[6] for r in o]) == "responder"} if label_doc and label_doc.get("incident") else set()
    rest_unknown = label_doc is None or (label_doc.get("incident") and not label_doc.get("marks")) or label_doc.get("unmarked") == "unknown"

    keep = kept_tracks(obs, a.min_sec)
    dropped = sorted(tid for tid, role in marked.items() if role in ROLE_CODE and tid not in set(keep))   # 짧고 같은 차 조각도 없어 빠진 정답 트랙 — 알린다
    N = len(keep)
    traj = np.zeros((N, T, 6), np.float32)
    cols = {k: [] for k in ("cls", "track_id", "seg", "hits", "first_s", "last_s", "stat_s", "stat_cont_s", "max_gap_s", "label", "role")}
    for i, tid in enumerate(keep):
        o = obs[tid]
        oms = np.array([r[0] for r in o])
        j = np.abs(oms[None, :] - grid[:, None]).argmin(1)
        hit = np.abs(oms[j] - grid) <= step / 2
        for k in np.flatnonzero(hit):
            _ms, x, y, w, h, stat, _l, _s = o[j[k]]
            traj[i, k] = (1, (x + w / 2) / fw, (y + h) / fh, w / fw, h / fh, stat)
        cols["cls"].append(CLASSES.index(majority([r[6] for r in o])))
        cols["track_id"].append(tid)
        cols["seg"].append(o[0][7])
        cols["hits"].append(len(o))
        cols["first_s"].append((o[0][0] - t0) / 1000)
        cols["last_s"].append((o[-1][0] - t0) / 1000)
        cols["stat_s"].append(longest_run_s(o))
        cols["stat_cont_s"].append(longest_run_s(o, max_gap_ms=STAT_GAP_MS))
        cols["max_gap_s"].append(max_gap_s(o))
        role = marked.get(tid)
        cols["role"].append(ROLE_CODE.get(role, 0))
        cols["label"].append(1 if role in ROLE_CODE else -1 if role == "unsure"
                             else (-1 if tid in shadow else 0) if role == "normal"   # 정상 표시는 '모름'인 영상에서도 0 (돌발 표시의 그림자에 걸리면 -1)
                             else -1 if rest_unknown or tid in shadow or tid in resp_shadow else 0)

    meta = {"video": head["video"], "fw": fw, "fh": fh, "fps": head["fps"], "from_ms": t0, "step_s": a.step, "min_sec": a.min_sec, "classes": CLASSES,
            "roles": ["", "subject", "responder", "both"], "clip_incident": None if label_doc is None else bool(label_doc.get("incident")), "clip_type": (label_doc or {}).get("type"),
            "marks": len((label_doc or {}).get("marks", [])), "marks_missed": missed, "linked_tracks": sorted(linked), "dropped_marked": dropped, "zones": read_zones(a.roi) if a.roi else []}
    out = a.out or a.tracks.with_suffix(".npz")
    np.savez_compressed(out, traj=traj, grid_s=((grid - t0) / 1000).astype(np.float32), grid_state=grid_state,
                        cls=np.array(cols["cls"], np.int8), track_id=np.array(cols["track_id"], np.int32), seg=np.array(cols["seg"], np.int16),
                        hits=np.array(cols["hits"], np.int32), first_s=np.array(cols["first_s"], np.float32), last_s=np.array(cols["last_s"], np.float32),
                        stat_s=np.array(cols["stat_s"], np.float32), stat_cont_s=np.array(cols["stat_cont_s"], np.float32),
                        max_gap_s=np.array(cols["max_gap_s"], np.float32), label=np.array(cols["label"], np.int8), role=np.array(cols["role"], np.int8), meta=json.dumps(meta, ensure_ascii=False))
    print(f"{out.name}: 트랙 {N}개(전체 {len(obs)}개 중 {a.min_sec}초 이상 · 같은 차 조각과 합쳐 그만큼) × {T}칸({a.step}초 간격) · 구역 {len(meta['zones'])}개 · "
          f"정답 {'없음' if label_doc is None else f'돌발 {sum(c == 1 for c in cols['label'])}(문제 차량 {cols['role'].count(1)} · 출동 차량 {cols['role'].count(2)}{f' · 둘이 한 상자 {n3}' if (n3 := cols['role'].count(3)) else ''}) · 아님 {sum(c == 0 for c in cols['label'])} · 모름 {sum(c == -1 for c in cols['label'])}'}"
          + (f" · 정상 표시 {n_ok}" if (n_ok := sum(1 for tid in keep if marked.get(tid) == "normal")) else "")
          + (f" · 끊긴 트랙 {len(linked)}개 이음" if linked else "") + (f" · **못 맞춘 점 {len(missed)}개**" if missed else "")
          + (f" · **짧아서 빠진 정답 트랙 {dropped}**" if dropped else ""))


def show(a) -> None:
    z = np.load(a.npz)
    meta = json.loads(str(z["meta"]))
    traj, state = z["traj"], z["grid_state"]
    print(f"{meta['video']} {meta['fw']}×{meta['fh']} · 트랙 {len(traj)}개 × {traj.shape[1]}칸({meta['step_s']}초) · 영상 정답 {meta['clip_incident']} {meta['clip_type'] or ''} · "
          f"구역 {[(q['kind'], q['view'], len(q['points'])) for q in meta['zones']]}")
    print("칸 상태 — 추적함 {} · 움직임 {} · 끊김 {} · 프레임 없음 {}".format(*(int((state == k).sum()) for k in range(4))))
    role = z["role"] if "role" in z else np.zeros(len(traj), np.int8)
    order = np.lexsort((-z["stat_s"], np.where(role > 0, role, 9)))   # 문제 차량 · 출동 차량 먼저, 그다음 오래 멈춘 순
    cont = z["stat_cont_s"] if "stat_cont_s" in z else np.full(len(traj), np.nan, np.float32)   # 예전 npz 엔 없다
    print("  번호 구간 종류        처음~끝(초)   관측  멈춘(초) 끊어 셈 정답  발 위치(처음 → 끝)     보인 칸")
    for i in order[:a.top]:
        seen = np.flatnonzero(traj[i, :, 0])
        p0, p1 = (traj[i, seen[0], 1:3], traj[i, seen[-1], 1:3]) if len(seen) else ((0, 0), (0, 0))
        print(f"  #{z['track_id'][i]:<4} {z['seg'][i]:>2}  {meta['classes'][z['cls'][i]]:<10} {z['first_s'][i]:6.1f}~{z['last_s'][i]:<6.1f} {z['hits'][i]:5d} {z['stat_s'][i]:8.1f} {cont[i]:7.1f} {z['label'][i]:>4}{('     ', ' 문제', ' 출동', ' 둘다')[role[i]]}  "
              f"({p0[0]:.3f}, {p0[1]:.3f}) → ({p1[0]:.3f}, {p1[1]:.3f})  {len(seen)}")


def sheet(a) -> None:
    from PIL import Image, ImageDraw, ImageFont   # 그림은 이 명령만 쓴다

    head, _frames, obs = load(a.tracks)
    img = Image.open(a.frame).convert("RGB")
    k = 2 if img.width < 1400 else 1   # 작은 화면은 두 배로 — 번호가 차를 덮지 않게
    img = img.resize((img.width * k, img.height * k), Image.LANCZOS)
    d, font = ImageDraw.Draw(img), ImageFont.load_default(size=11 * k + 4)
    t, rows = a.t * 1000, []
    for tid, o in sorted(obs.items()):
        near = o if a.whole else [r for r in o if abs(r[0] - t) <= SHEET_WINDOW_S * 1000]   # --whole: 그 시각에 안 보인 트랙도(가장 가까운 때의 상자로)
        stat = longest_run_s(o)
        if not near or stat < a.min_stat:
            continue
        ms, x, y, w, h, _st, label, _seg = min(near, key=lambda r: abs(r[0] - t))
        # 이 화면의 시각에 없던 트랙은 회색에 상자의 시각을 붙인다 — 빈 도로 위의 상자로 보여 실제 차를 '아무것도 아님'으로 읽었다(2026-12-21, 두 영상에서 하나씩)
        away = abs(ms - t) > SHEET_WINDOW_S * 1000
        color = (190, 190, 190) if away else (255, 80, 80) if label in ("responder", "cone") else (255, 220, 0) if label == "person" else (80, 255, 120)
        d.rectangle((x * k, y * k, (x + w) * k, (y + h) * k), outline=color, width=k + 1)
        tag = f"#{tid} @{ms / 1000:.0f}s" if away else f"#{tid}"
        box = d.textbbox((x * k, y * k - 11 * k - 6), tag, font=font)
        d.rectangle(box, fill=(0, 0, 0))
        d.text((x * k, y * k - 11 * k - 6), tag, fill=color, font=font)
        rows.append((tag, label, stat, (x + w / 2) / head["fw"], (y + h / 2) / head["fh"]))
    # 맨 위에 영상 이름 띠 — 그림만 여러 장 받으면 어느 영상인지 알 수 없다
    big = ImageFont.load_default(size=16 * k + 8)
    title = f"{head['video']}   {a.t:g}s   " + ("  ".join(r[0] for r in rows) or "(no stopped track)")
    bar = Image.new("RGB", (img.width, 22 * k + 16), (0, 0, 0))
    ImageDraw.Draw(bar).text((10, 4), title, fill=(255, 255, 255), font=big)
    full = Image.new("RGB", (img.width, img.height + bar.height))
    full.paste(bar, (0, 0))
    full.paste(img, (0, bar.height))
    img = full
    out = a.out or a.tracks.with_suffix(".sheet.png")
    img.save(out)
    print(f"{out.name}: {a.t}초 · {a.min_stat}초 이상 멈춘 트랙 {len(rows)}개 (빨강 = 출동 차량·라바콘 · 노랑 = 사람 · 초록 = 그 밖 · 회색 @초 = 이 화면엔 없고 그 시각에 잡힌 상자)")
    for tag, label, stat, cx, cy in rows:
        print(f"  {tag:<10} {label:<10} 멈춤 {stat:5.1f}초  가운데 ({cx:.3f}, {cy:.3f})")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")   # 파일 · 파이프로 넘기면 cp949 라 도움말의 '—' 에서 멈췄다 (2026-12-24 코드 리뷰 13번 — `sheet -h`)
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("make")
    m.add_argument("tracks", type=Path)
    m.add_argument("--label", type=Path)
    m.add_argument("--roi", type=Path)
    m.add_argument("--out", type=Path)
    m.add_argument("--step", type=float, default=0.5, help="궤적의 칸 간격(초)")
    m.add_argument("--min-sec", type=float, default=0.5, help="이보다 짧게 보인 트랙은 뺀다 (같은 차로 보이는 조각과 합쳐 이만큼 걸치면 남긴다 — 정답은 보지 않는다)")
    s = sub.add_parser("show")
    s.add_argument("npz", type=Path)
    s.add_argument("--top", type=int, default=12)
    h = sub.add_parser("sheet")
    h.add_argument("tracks", type=Path)
    h.add_argument("frame", type=Path)
    h.add_argument("--t", type=float, required=True)
    h.add_argument("--min-stat", type=float, default=3.0, help="이만큼(초) 이상 이어 멈춘 트랙만 그린다")
    h.add_argument("--whole", action="store_true", help="그 시각 앞뒤가 아니라 영상 어디서든 멈춘 트랙을 다 그린다(화면이 고정된 영상 — 이 시각에 없던 것은 회색 @초)")
    h.add_argument("--out", type=Path)
    a = ap.parse_args()
    {"make": make, "show": show, "sheet": sheet}[a.cmd](a)


if __name__ == "__main__":
    main()
