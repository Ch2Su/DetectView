"""영상 → 차마다 궤적 토큰 (experiments/PixelRule, 설명은 README.md '실제 영상으로 — 궤적 토큰').

`token_rule.py` 가 보인 것: 유고 규칙처럼 좌표로 쓸 수 있는 판정은 작은 모델이 금방 배운다. 규칙을 코드로 못 쓰는 판정(멈춘 차가 돌발인가)을 같은 꼴로 배우게 하려면
실제 영상의 정답이 필요하다 — 이 파일은 그 받는 쪽이다: `TrackerCheck tracks`(앱의 검출기 · 추적기)가 남긴 프레임별 박스를 **트랙마다 고정 간격 궤적**으로 바꾼다.
학습은 아직 없다(정답이 붙은 영상이 모여야 한다).

  make <tracks.jsonl> [--label <label.json>] [--roi <영상.roi.json>] [--out <.npz>] [--step 0.5] [--min-sec 0.5]
  show <.npz> [--top 12]
  sheet <tracks.jsonl> <프레임.png> --t <초> [--min-stat 3] [--out <.png>]     그 시각의 화면(`TrackerCheck frame`)에 오래 멈춘 트랙의 번호를 그린다 — 정답 점을 찍을 차를 고르려고

만드는 것(.npz):
  traj  (N, T, 6)  트랙 × 시각 — [보였나, 가운데 x, 발 y, 폭, 높이, 멈춤] (좌표는 프레임 0~1. 발 = 상자 아래 가운데 — 앱의 구역 판정과 같은 점)
  cls · track_id · seg · hits · first_s · last_s · stat_s(가장 길게 이어 멈춘 초) · label  (N,)
  grid_s (T,) 각 칸의 시각 · grid_state (T,) 0 = 추적함 · 1 = 화면이 움직이는 중 · 2 = 검게 끊김 · 3 = 프레임 없음
  meta   JSON 글 — 영상 이름 · 크기 · 영상 단위 정답 · 구역(있으면)

정답 파일(--label — 영상을 본 사람·판단 도구가 남긴다):
  {"incident": true, "type": "교통사고", "marks": [{"t": 5.0, "x": 0.42, "y": 0.46}]}
  - incident: 이 영상에 돌발이 보이는가. false 면 모든 트랙이 0(돌발 아님)
  - marks: 돌발 차량마다 점 하나(t 초의 화면에서 그 차 위 — 프레임 0~1). 점을 품은 상자 가운데 가장 작은 트랙이 1, 나머지는 0.
    **돌발 차량을 다 찍어야 한다**(안 찍은 차는 '돌발 아님'으로 배운다). incident 가 true 인데 marks 가 없으면 모든 트랙이 -1(모름 — 영상 단위 정답만 meta 에 남는다)
  - 같은 차의 트랙이 끊겼다 다시 잡히면(앞을 큰 차가 가리면 번호가 바뀐다 — test5 38.4초) 같은 구간 · 겹치지 않는 시간 · 같은 자리(가운데 상자끼리 IoU ≥ 0.5)의 트랙에도 1 을 잇는다.
    안 이으면 돌발 차량의 뒷부분이 '돌발 아님'으로 들어간다
  - 점이 어느 트랙에도 안 맞으면(검출기가 그 차를 못 봤거나 시각이 어긋남) 알리고, 그 영상의 안 찍힌 트랙은 모두 -1 로 둔다
"""

from __future__ import annotations

import argparse
import json
from collections import defaultdict
from pathlib import Path

import numpy as np

CLASSES = ("person", "car", "motorcycle", "truck", "bus", "scooter", "bicycle", "pickup", "responder", "cone")   # 앱의 TargetClasses 순서
STATES = {"ok": 0, "moving": 1, "blank": 2}
SAME_CAR_IOU = 0.5    # 끊긴 트랙을 같은 차로 잇는 문턱 (추적기의 RelinkIouThreshold 와 같은 값)
MARK_WINDOW_S = 1.0   # 점을 찍은 시각 앞뒤로 이만큼 안의 관측에서 찾는다 (찍은 시각이 몇 프레임 어긋나도 되게)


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


def longest_run_s(o: list) -> float:
    """가장 길게 이어 멈춘 시간(초) — 멈춤 깃발이 이어진 관측의 처음~끝"""
    best, start = 0.0, None
    for ms, *_r, stat, _l, _s in o:
        if stat:
            start = ms if start is None else start
            best = max(best, ms - start)
        else:
            start = None
    return best / 1000


def mark_track(obs: dict, fw: int, fh: int, m: dict) -> int | None:
    """점 하나 → 그 시각 언저리에 점을 품은 상자 가운데 가장 작은 트랙"""
    px, py, t = m["x"] * fw, m["y"] * fh, m["t"] * 1000
    best = None
    for tid, o in obs.items():
        near = [r for r in o if abs(r[0] - t) <= MARK_WINDOW_S * 1000]
        if not near:
            continue
        _ms, x, y, w, h, *_ = min(near, key=lambda r: abs(r[0] - t))
        if x <= px <= x + w and y <= py <= y + h and (best is None or w * h < best[0]):
            best = (w * h, tid)
    return best[1] if best else None


def median_box(o: list) -> tuple:
    return tuple(float(np.median([r[k] for r in o])) for k in (1, 2, 3, 4))


def iou(a: tuple, b: tuple) -> float:
    iw = min(a[0] + a[2], b[0] + b[2]) - max(a[0], b[0])
    ih = min(a[1] + a[3], b[1] + b[3]) - max(a[1], b[1])
    inter = max(0.0, iw) * max(0.0, ih)
    return inter / (a[2] * a[3] + b[2] * b[3] - inter)


def same_car(obs: dict, marked: set) -> set:
    """찍힌 트랙과 같은 차로 보이는 끊긴 트랙 — 같은 구간 · 시간이 겹치지 않음 · 가운데 상자끼리 IoU ≥ SAME_CAR_IOU (움직이는 차는 가운데 상자가 어긋나 안 걸린다)"""
    more, todo = set(), list(marked)
    while todo:   # 두 번 넘게 끊긴 차도 따라간다
        m = obs[todo.pop()]
        for tid, o in obs.items():
            if tid in marked or tid in more or o[0][7] != m[0][7] or not (o[0][0] > m[-1][0] or o[-1][0] < m[0][0]):
                continue
            if iou(median_box(m), median_box(o)) >= SAME_CAR_IOU:
                more.add(tid)
                todo.append(tid)
    return more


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
    marked, missed = set(), []
    for m in (label_doc or {}).get("marks", []):
        tid = mark_track(obs, fw, fh, m)
        (marked.add(tid) if tid else missed.append(m))
    linked = same_car(obs, marked)
    marked |= linked

    keep = [tid for tid, o in sorted(obs.items()) if (o[-1][0] - o[0][0]) / 1000 >= a.min_sec or tid in marked]
    N = len(keep)
    traj = np.zeros((N, T, 6), np.float32)
    cols = {k: [] for k in ("cls", "track_id", "seg", "hits", "first_s", "last_s", "stat_s", "label")}
    for i, tid in enumerate(keep):
        o = obs[tid]
        oms = np.array([r[0] for r in o])
        j = np.abs(oms[None, :] - grid[:, None]).argmin(1)
        hit = np.abs(oms[j] - grid) <= step / 2
        for k in np.flatnonzero(hit):
            _ms, x, y, w, h, stat, _l, _s = o[j[k]]
            traj[i, k] = (1, (x + w / 2) / fw, (y + h) / fh, w / fw, h / fh, stat)
        labels = [r[6] for r in o]
        cols["cls"].append(CLASSES.index(max(set(labels), key=labels.count)))   # 트랙 안에서 가장 자주 나온 라벨 (같은 차가 car↔truck 로 흔들린다)
        cols["track_id"].append(tid)
        cols["seg"].append(o[0][7])
        cols["hits"].append(len(o))
        cols["first_s"].append((o[0][0] - t0) / 1000)
        cols["last_s"].append((o[-1][0] - t0) / 1000)
        cols["stat_s"].append(longest_run_s(o))
        # 정답을 모르는 경우: 정답 파일이 없다 · 돌발 영상인데 점이 없다 · 점 하나라도 트랙을 못 찾았다(그 돌발 차량이 '아님'으로 들어가면 안 된다 — 찍힌 트랙만 1)
        unknown = label_doc is None or (label_doc.get("incident") and (not label_doc.get("marks") or missed))
        cols["label"].append(1 if tid in marked else -1 if unknown else 0)

    meta = {"video": head["video"], "fw": fw, "fh": fh, "fps": head["fps"], "from_ms": t0, "step_s": a.step, "min_sec": a.min_sec, "classes": CLASSES,
            "clip_incident": None if label_doc is None else bool(label_doc.get("incident")), "clip_type": (label_doc or {}).get("type"),
            "marks": len((label_doc or {}).get("marks", [])), "marks_missed": missed, "linked_tracks": sorted(linked), "zones": read_zones(a.roi) if a.roi else []}
    out = a.out or a.tracks.with_suffix(".npz")
    np.savez_compressed(out, traj=traj, grid_s=((grid - t0) / 1000).astype(np.float32), grid_state=grid_state,
                        cls=np.array(cols["cls"], np.int8), track_id=np.array(cols["track_id"], np.int32), seg=np.array(cols["seg"], np.int16),
                        hits=np.array(cols["hits"], np.int32), first_s=np.array(cols["first_s"], np.float32), last_s=np.array(cols["last_s"], np.float32),
                        stat_s=np.array(cols["stat_s"], np.float32), label=np.array(cols["label"], np.int8), meta=json.dumps(meta, ensure_ascii=False))
    print(f"{out.name}: 트랙 {N}개(전체 {len(obs)}개 중 {a.min_sec}초 이상) × {T}칸({a.step}초 간격) · 구역 {len(meta['zones'])}개 · "
          f"정답 {'없음' if label_doc is None else f'돌발 {sum(c == 1 for c in cols['label'])} · 아님 {sum(c == 0 for c in cols['label'])} · 모름 {sum(c == -1 for c in cols['label'])}'}"
          + (f" · 끊긴 트랙 {len(linked)}개 이음" if linked else "") + (f" · **못 맞춘 점 {len(missed)}개**" if missed else ""))


def show(a) -> None:
    z = np.load(a.npz)
    meta = json.loads(str(z["meta"]))
    traj, state = z["traj"], z["grid_state"]
    print(f"{meta['video']} {meta['fw']}×{meta['fh']} · 트랙 {len(traj)}개 × {traj.shape[1]}칸({meta['step_s']}초) · 영상 정답 {meta['clip_incident']} {meta['clip_type'] or ''} · "
          f"구역 {[(q['kind'], q['view'], len(q['points'])) for q in meta['zones']]}")
    print("칸 상태 — 추적함 {} · 움직임 {} · 끊김 {} · 프레임 없음 {}".format(*(int((state == k).sum()) for k in range(4))))
    order = np.lexsort((-z["stat_s"], -z["label"]))   # 돌발로 표시된 것 먼저, 그다음 오래 멈춘 순
    print("  번호 구간 종류        처음~끝(초)   관측  멈춘(초) 정답  발 위치(처음 → 끝)     보인 칸")
    for i in order[:a.top]:
        seen = np.flatnonzero(traj[i, :, 0])
        p0, p1 = (traj[i, seen[0], 1:3], traj[i, seen[-1], 1:3]) if len(seen) else ((0, 0), (0, 0))
        print(f"  #{z['track_id'][i]:<4} {z['seg'][i]:>2}  {meta['classes'][z['cls'][i]]:<10} {z['first_s'][i]:6.1f}~{z['last_s'][i]:<6.1f} {z['hits'][i]:5d} {z['stat_s'][i]:8.1f} {z['label'][i]:>4}  "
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
        near = [r for r in o if abs(r[0] - t) <= 250]
        stat = longest_run_s(o)
        if not near or stat < a.min_stat:
            continue
        _ms, x, y, w, h, _st, label, _seg = min(near, key=lambda r: abs(r[0] - t))
        color = (255, 80, 80) if label in ("responder", "cone") else (255, 220, 0) if label == "person" else (80, 255, 120)
        d.rectangle((x * k, y * k, (x + w) * k, (y + h) * k), outline=color, width=k + 1)
        tag = f"#{tid}"
        box = d.textbbox((x * k, y * k - 11 * k - 6), tag, font=font)
        d.rectangle(box, fill=(0, 0, 0))
        d.text((x * k, y * k - 11 * k - 6), tag, fill=color, font=font)
        rows.append((tid, label, stat, (x + w / 2) / head["fw"], (y + h / 2) / head["fh"]))
    out = a.out or a.tracks.with_suffix(".sheet.png")
    img.save(out)
    print(f"{out.name}: {a.t}초 · {a.min_stat}초 이상 멈춘 트랙 {len(rows)}개 (빨강 = 출동 차량·라바콘 · 노랑 = 사람 · 초록 = 그 밖)")
    for tid, label, stat, cx, cy in rows:
        print(f"  #{tid:<4} {label:<10} 멈춤 {stat:5.1f}초  가운데 ({cx:.3f}, {cy:.3f})")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("make")
    m.add_argument("tracks", type=Path)
    m.add_argument("--label", type=Path)
    m.add_argument("--roi", type=Path)
    m.add_argument("--out", type=Path)
    m.add_argument("--step", type=float, default=0.5, help="궤적의 칸 간격(초)")
    m.add_argument("--min-sec", type=float, default=0.5, help="이보다 짧게 보인 트랙은 뺀다 (정답 점이 가리킨 트랙은 남긴다)")
    s = sub.add_parser("show")
    s.add_argument("npz", type=Path)
    s.add_argument("--top", type=int, default=12)
    h = sub.add_parser("sheet")
    h.add_argument("tracks", type=Path)
    h.add_argument("frame", type=Path)
    h.add_argument("--t", type=float, required=True)
    h.add_argument("--min-stat", type=float, default=3.0, help="이만큼(초) 이상 이어 멈춘 트랙만 그린다")
    h.add_argument("--out", type=Path)
    a = ap.parse_args()
    {"make": make, "show": show, "sheet": sheet}[a.cmd](a)


if __name__ == "__main__":
    main()
