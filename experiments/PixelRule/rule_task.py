"""유고 규칙을 그림으로 — 과제 생성기 (experiments/PixelRule, 설명은 README.md).

'Pixel is All You Need'(arXiv 2611.22820)의 Count Then Paint 과제를 DetectView 의 유고 규칙으로 바꾼 것이다.
192×192 회색 캔버스에 구역(차로 · 정지선·대기 · 무시)과 차량 상자를 그려 주면 모델이 **유고 후보인 차만 검게 칠하고**
그 수를 답 칸에 쓴다. 글자 토큰은 없다 — 질문 줄도 답도 화소다.

  규칙 (루트 IncidentRules.cs 의 한 순간 판정 — 5초 지속 조건은 뺐다):
    차량의 발(상자 아래 가운데)이 무시 구역 안이면 없는 차로 친다.
    발이 차로 구역 안이고 멈춘 차면 그 차로의 '멈춘 차' 수에 든다 (정지선·대기 구역 안이어도 든다).
    유고 후보 = 멈춘 차 · 발이 차로 안 · 정지선·대기 구역 밖 · 그 차로에 자신 말고 멈춘 차가 3대 미만(정체가 아님).

  그림:
    차로      서로 다른 밝은 회색 면 + 글자 A·B·C
    정지선    빗금
    무시      어두운 회색 면
    차량      흰 상자(검은 테두리). 움직이는 차는 어긋난 회색 잔상이 붙는다 — 멈춘 차는 잔상이 없다
  한 장씩 쓰는 풀이 (--arm video):
    ① 차로 A 부터, 그 차로에 든 멈춘 차를 위에서 아래로 한 장에 한 대씩 — 상자 가운데 점을 찍고 메모 줄의 수를 올린다 ("A1" → "A2" → "A2 B1" …)
    ② 차로마다 한 장씩 판정을 붙인다 — 정체(4대 이상)면 "-", 아니면 "+"  ("A2+ B5- C0+")
    ③ 유고 후보를 한 장에 한 대씩 검게 칠한다
    ④ 마지막 장에 유고 후보 수를 답 칸에 쓴다
  한 번에 답하기 (--arm direct): 문제 캔버스 → 칠과 답만 있는 마지막 캔버스 (점·메모 없음)

정답은 두 군데서 나온다: 학습용 장면은 이 파일의 judge(파이썬으로 옮긴 규칙), 고정 시험 장면은 앱의 IncidentDetector 가 낸다
(TrackerCheck pixelrule — 이 파일의 dump 가 쓴 장면을 읽어 판정을 돌려준다). 둘이 같은지는 check 가 본다.

사용:
  python rule_task.py show  <출력.png> [장면 수=6]          장면과 풀이 장들을 한 장에 (눈으로 확인)
  python rule_task.py stats [장면 수=2000]                   장면 종류·장 수 분포
  python rule_task.py dump  <출력.jsonl> <개수> [씨앗 이름=test]   장면을 줄마다 JSON 으로 (C# 판정용 · 고정 시험 세트)
  python rule_task.py check <장면.jsonl> <판정.jsonl>        파이썬 판정과 C# 판정이 다른 장면 수 (종료 코드)
"""

from __future__ import annotations

import json
import math
import random
import sys
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
UPSTREAM = HERE / "upstream"
if not (UPSTREAM / "pixel_models" / "model.py").exists():
    raise SystemExit("upstream/ 이 없습니다 — README.md '준비'의 git clone 을 먼저 하세요.")
sys.path.insert(0, str(UPSTREAM))

from pixel_models import canvas as Q   # noqa: E402  (논문 저장소의 캔버스·글자 읽기)
from pixel_models import draw_tasks as D   # noqa: E402  (read_row)

PX = 192
FW, FH, Y0 = 192, 112, 16      # 장면(프레임) 크기와 캔버스 안 세로 자리 — 그림 줄 1~7 (16:9 에 가깝다)
GEO = Q.Geo(PX)
NOTE_ROW = GEO.q_rows - 1      # 메모 줄 (수·판정)
QUESTION = "paint lane incidents"
LANE_FILLS = (180, 200, 220, 238)
IGNORE_FILL, HATCH, GHOST_FILL, GHOST_EDGE, INK = 115, 100, 150, 90, 0
QUEUE_OTHERS = 3               # IncidentOptions.QueueOthers
FOOT_MARGIN = 2.5              # 발이 구역 변에서 이만큼(px)은 떨어져 있어야 그림으로 가릴 수 있다


@dataclass
class Zone:
    kind: str            # lane | stopline | ignore
    pts: list            # 프레임 픽셀 좌표(정수) 꼭짓점
    label: str = ""      # 차로만 — A, B, C


@dataclass
class Vehicle:
    x: int
    y: int
    w: int
    h: int
    stationary: bool
    gx: int = 0          # 움직이는 차의 잔상 어긋남
    gy: int = 0


# ------------------------------------------------------------------------------------------------------------- 규칙
def clamp01(v: float) -> float:
    return 0.0 if v != v else min(max(v, 0.0), 1.0)


def contains(p, x: float, y: float) -> bool:
    """RoiGeometry.Contains (루트 Roi.cs) 를 그대로 옮긴 것 — 반직선 교차"""
    inside = False
    j = len(p) - 1
    for i in range(len(p)):
        xi, yi = p[i]
        xj, yj = p[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
            inside = not inside
        j = i
    return inside


def area(p) -> float:
    """RoiGeometry.Area — 신발끈 공식"""
    a = 0.0
    j = len(p) - 1
    for i in range(len(p)):
        a += p[j][0] * p[i][1] - p[i][0] * p[j][1]
        j = i
    return abs(a) / 2


def norm(z: Zone):
    return [(px / FW, py / FH) for px, py in z.pts]


def judge(zones, vehicles, queue: bool = True):
    """IncidentDetector.Update (루트 IncidentRules.cs) 의 1) 과 holds 판정을 한 순간에 대해 옮긴 것.
    돌려주는 것: 차마다 유고 후보인가 · 차마다 든 차로(구역 순번, 없거나 무시 구역이면 -1) · 차로별 멈춘 차 수.
    queue=False 는 정체 예외를 뺀다(줄인 과제 mark — 차로 안에 멈춘 차는 몇 대든 모두)"""
    zn = [(z.kind, norm(z)) for z in zones]
    areas = [area(p) for _, p in zn]
    lane_of, cond, count = [], [], {}
    for v in vehicles:
        fx = clamp01((v.x + v.w / 2) / FW)
        fy = clamp01((v.y + v.h) / FH)
        if any(k == "ignore" and contains(p, fx, fy) for k, p in zn):
            lane_of.append(-1)
            cond.append(False)
            continue
        lane, lane_area, stop = -1, float("inf"), False
        for i, (k, p) in enumerate(zn):
            if not contains(p, fx, fy):
                continue
            if k == "stopline":
                stop = True
            elif k == "lane" and areas[i] < lane_area:
                lane_area, lane = areas[i], i
        if lane >= 0 and v.stationary:
            count[lane] = count.get(lane, 0) + 1
        lane_of.append(lane)
        cond.append(v.stationary and lane >= 0 and not stop)
    incident = [c and not (queue and count.get(l, 0) - 1 >= QUEUE_OTHERS) for c, l in zip(cond, lane_of)]
    return incident, lane_of, count


# ------------------------------------------------------------------------------------------------------------- 장면
class Scene:
    def __init__(self, zones, vehicles, fills, labels, incident=None, mark: bool = False):
        self.zones, self.vehicles, self.fills, self.labels = zones, vehicles, fills, labels
        self.mark = mark   # 줄인 과제 mark: 칠할 차 = 차로 안에 멈춘 차(정지선·대기 · 무시 구역 밖) 모두 — 풀이는 칠하기뿐이고 메모·답이 없다
        py_incident, self.lane_of, self.count = judge(zones, vehicles, queue=not mark)
        # 고정 시험 세트는 앱(C#)이 낸 판정을 정답으로 쓴다 — 파이썬 판정과 같은지는 check 가 따로 본다
        self.incident = list(incident) if incident is not None else py_incident
        self.py_incident = py_incident
        self.answer = "" if mark else str(sum(self.incident))
        self._base = None
        self._steps()

    def _foot(self, i):
        v = self.vehicles[i]
        return (v.y + v.h, v.x + v.w / 2)

    def _steps(self):
        lanes = [i for i, z in enumerate(self.zones) if z.kind == "lane"]
        steps, notes = [], []
        for li in lanes:
            L = self.zones[li].label
            mine = sorted((i for i, v in enumerate(self.vehicles) if v.stationary and self.lane_of[i] == li), key=self._foot)
            if not mine:
                steps.append(("note", " ".join(notes + [f"{L}0"])))
            for m, i in enumerate(mine, 1):
                steps.append(("tally", " ".join(notes + [f"{L}{m}"]), i))
            notes.append(f"{L}{len(mine)}")
        for k, li in enumerate(lanes):
            notes[k] += "-" if self.count.get(li, 0) - 1 >= QUEUE_OTHERS else "+"
            steps.append(("note", " ".join(notes)))
        order = sorted((i for i, inc in enumerate(self.incident) if inc), key=lambda i: (self.lane_of[i], *self._foot(i)))
        steps += [("paint", i) for i in order]
        steps.append(("answer",))
        self.steps, self.notes_final = steps, " ".join(notes)
        if self.mark:
            self.steps, self.notes_final = [("paint", i) for i in order], ""
        # 차마다 (멈춤, 발이 차로 안, 발이 정지선·대기 안, 발이 무시 안) — 장면 종류와 '규칙 일부만 아는 풀이'의 점수(shortcuts)에 쓴다
        zn = [(z.kind, norm(z)) for z in self.zones]
        self.facts = []
        for v in self.vehicles:
            fx, fy = clamp01((v.x + v.w / 2) / FW), clamp01((v.y + v.h) / FH)
            self.facts.append((v.stationary, *(any(k == kind and contains(p, fx, fy) for k, p in zn) for kind in ("lane", "stopline", "ignore"))))
        tags = set()
        if any(self.count.get(li, 0) - 1 >= QUEUE_OTHERS for li in lanes):
            tags.add("queue")       # 정체 차로가 있다
        if any(st and lane and stop and not ign for st, lane, stop, ign in self.facts):
            tags.add("stopline")    # 정지선·대기 구역 안에 멈춘 차가 있다 (세기는 하고 칠하지 않는다)
        if any(st and lane and ign for st, lane, stop, ign in self.facts):
            tags.add("ignore")      # 차로 위 무시 구역 안에 멈춘 차가 있다 (세지도 않는다)
        self.tags = tags or {"plain"}

    @property
    def n_frames(self) -> int:
        return len(self.steps)

    # ---- JSON (C# 판정 도구와 주고받는다)
    def to_json(self) -> dict:
        return {"fw": FW, "fh": FH,
                "zones": [{"kind": z.kind, "label": z.label, "pts": [list(p) for p in z.pts]} for z in self.zones],
                "vehicles": [{"x": v.x, "y": v.y, "w": v.w, "h": v.h, "stationary": v.stationary, "gx": v.gx, "gy": v.gy} for v in self.vehicles],
                "fills": self.fills, "labels": {k: list(v) for k, v in self.labels.items()}}

    @staticmethod
    def from_json(d: dict, incident=None) -> "Scene":
        zones = [Zone(z["kind"], [tuple(p) for p in z["pts"]], z.get("label", "")) for z in d["zones"]]
        vehicles = [Vehicle(v["x"], v["y"], v["w"], v["h"], v["stationary"], v.get("gx", 0), v.get("gy", 0)) for v in d["vehicles"]]
        return Scene(zones, vehicles, dict(d["fills"]), {k: tuple(v) for k, v in d["labels"].items()}, incident)

    # ---- 그림
    def base(self) -> np.ndarray:
        """풀이와 무관한 바탕 (FH, FW) — 구역 · 글자 · 차량"""
        if self._base is not None:
            return self._base
        a = np.full((FH, FW), 255, np.uint8)
        masks = [(z, _mask(norm(z))) for z in self.zones]
        for z, m in masks:
            if z.kind == "lane":
                a[m] = self.fills[z.label]
        for z, m in masks:
            if z.kind == "stopline":
                a[m & _HATCH] = HATCH
                a[_edge(m)] = HATCH
        for z, m in masks:
            if z.kind == "ignore":
                a[m] = IGNORE_FILL
                a[_edge(m)] = HATCH
        G = Q.glyphs()
        for L, (lx, ly) in self.labels.items():
            np.minimum(a[ly:ly + Q.CH, lx:lx + Q.CW], G[ord(L) - 32], out=a[ly:ly + Q.CH, lx:lx + Q.CW])
        for v in self.vehicles:
            if not v.stationary:
                _box(a, v.x + v.gx, v.y + v.gy, v.w, v.h, GHOST_FILL, GHOST_EDGE)
        for v in self.vehicles:
            _box(a, v.x, v.y, v.w, v.h, 255, INK)
        self._base = a
        return a


_X, _Y = np.meshgrid((np.arange(FW) + 0.5) / FW, (np.arange(FH) + 0.5) / FH)
_HATCH = (np.add.outer(np.arange(FH), np.arange(FW)) % 5) == 0


def _mask(p) -> np.ndarray:
    """다각형(0~1 좌표)이 덮는 화소 — 화소 중심에서 규칙과 같은 판정(contains)이라 그림과 규칙이 어긋나지 않는다"""
    inside = np.zeros((FH, FW), bool)
    j = len(p) - 1
    for i in range(len(p)):
        xi, yi = p[i]
        xj, yj = p[j]
        if yi != yj:
            inside ^= ((yi > _Y) != (yj > _Y)) & (_X < (xj - xi) * (_Y - yi) / (yj - yi) + xi)
        j = i
    return inside


def _edge(m: np.ndarray) -> np.ndarray:
    """마스크의 테두리 화소 (안쪽 1px)"""
    p = np.pad(m, 1)
    return m & ~(p[:-2, 1:-1] & p[2:, 1:-1] & p[1:-1, :-2] & p[1:-1, 2:])


def _box(a: np.ndarray, x: int, y: int, w: int, h: int, fill: int, edge: int) -> None:
    a[y:y + h, x:x + w] = edge
    a[y + 1:y + h - 1, x + 1:x + w - 1] = fill


def _seg_dist(px, py, ax, ay, bx, by) -> float:
    dx, dy = bx - ax, by - ay
    L = dx * dx + dy * dy
    t = 0.0 if L == 0 else min(1.0, max(0.0, ((px - ax) * dx + (py - ay) * dy) / L))
    return math.hypot(px - (ax + t * dx), py - (ay + t * dy))


def _hit(a, b, gap: int) -> bool:
    return a[0] - gap < b[2] and a[2] + gap > b[0] and a[1] - gap < b[3] and a[3] + gap > b[1]


def _road(rng: random.Random):
    """나란히 붙은 차로 2~3개 — 세로로 뻗은 도로(위로 갈수록 좁아지고 기운다) 또는 가로로 뻗은 도로"""
    k = rng.choice((2, 3, 3))
    if rng.random() < 0.6:
        ws = [rng.randint(34, 50) for _ in range(k)]
        if sum(ws) > FW - 8:
            return None
        xb = [rng.randint(4, FW - 4 - sum(ws))]
        for w in ws:
            xb.append(xb[-1] + w)
        c, sc, skew = (xb[0] + xb[-1]) / 2, rng.uniform(0.7, 1.0), rng.uniform(-28, 28)
        xt = [round(c + skew + (x - c) * sc) for x in xb]
        if xt[0] < 2 or xt[-1] > FW - 2 or min(b - a for a, b in zip(xt, xt[1:])) < 26:
            return None
        return True, [[(xt[i], 0), (xt[i + 1], 0), (xb[i + 1], FH), (xb[i], FH)] for i in range(k)]
    hs = [rng.randint(26, 34) for _ in range(k)]
    if sum(hs) > FH - 6:
        return None
    yl = [rng.randint(3, FH - 3 - sum(hs))]
    for h in hs:
        yl.append(yl[-1] + h)
    c, sc, skew = (yl[0] + yl[-1]) / 2, rng.uniform(0.8, 1.0), rng.uniform(-10, 10)
    yr = [round(c + skew + (y - c) * sc) for y in yl]
    if yr[0] < 1 or yr[-1] > FH - 1 or min(b - a for a, b in zip(yr, yr[1:])) < 22:
        return None
    return False, [[(0, yl[i]), (FW, yr[i]), (FW, yr[i + 1]), (0, yl[i + 1])] for i in range(k)]


def _stopline(rng: random.Random, vertical: bool, lanes):
    """도로를 가로지르는 띠 — 이웃한 차로 몇 개(또는 전부)를 덮는 직사각형"""
    k = len(lanes)
    a = rng.randint(0, k - 1)
    b = rng.randint(a, k - 1) if rng.random() < 0.5 else k - 1
    if rng.random() < 0.5:
        a = 0
    if vertical:
        hs = rng.randint(18, 28)
        ys = rng.randint(4, FH - hs - 4)
        at = lambda p0, p1, y: p0[0] + (p1[0] - p0[0]) * y / FH   # noqa: E731
        left = min(at(lanes[a][0], lanes[a][3], y) for y in (ys, ys + hs))
        right = max(at(lanes[b][1], lanes[b][2], y) for y in (ys, ys + hs))
        x0, x1 = max(0, round(left) - 2), min(FW, round(right) + 2)
        return [(x0, ys), (x1, ys), (x1, ys + hs), (x0, ys + hs)]
    ws = rng.randint(22, 36)
    xs = rng.randint(4, FW - ws - 4)
    at = lambda p0, p1, x: p0[1] + (p1[1] - p0[1]) * x / FW   # noqa: E731
    top = min(at(lanes[a][0], lanes[a][1], x) for x in (xs, xs + ws))
    bot = max(at(lanes[b][3], lanes[b][2], x) for x in (xs, xs + ws))
    y0, y1 = max(0, round(top) - 2), min(FH, round(bot) + 2)
    return [(xs, y0), (xs + ws, y0), (xs + ws, y1), (xs, y1)]


def _ignore(rng: random.Random):
    w, h = rng.randint(28, 64), rng.randint(20, 44)
    x, y = rng.randint(0, FW - w), rng.randint(0, FH - h)
    j = (lambda: rng.randint(-6, 6)) if rng.random() < 0.5 else (lambda: 0)
    cl = lambda px, py: (min(FW, max(0, px)), min(FH, max(0, py)))   # noqa: E731
    return [cl(x + j(), y + j()), cl(x + w + j(), y + j()), cl(x + w + j(), y + h + j()), cl(x + j(), y + h + j())]


def _try_scene(rng: random.Random):
    road = _road(rng)
    if road is None:
        return None
    vertical, polys = road
    zones = [Zone("lane", p, chr(65 + i)) for i, p in enumerate(polys)]
    if rng.random() < 0.5:
        zones.append(Zone("stopline", _stopline(rng, vertical, polys)))
    if rng.random() < 0.45:
        zones.append(Zone("ignore", _ignore(rng)))
    zn = [(z.kind, norm(z)) for z in zones]
    edges = [(*z.pts[i - 1], *z.pts[i]) for z in zones for i in range(len(z.pts))]
    inside = lambda kind, px, py: [i for i, (k, p) in enumerate(zn) if k == kind and contains(p, px / FW, py / FH)]   # noqa: E731

    # 차로 글자 자리: 칸 전체가 그 차로 안, 될 수 있으면 정지선·무시 구역 밖
    labels, rects = {}, []
    for li, z in enumerate(polys):
        xs, ys = [p[0] for p in z], [p[1] for p in z]
        spot = None
        for strict in (2, 1, 0):
            for _ in range(120):
                lx, ly = rng.randint(min(xs), max(max(xs) - Q.CW, min(xs))), rng.randint(min(ys), max(max(ys) - Q.CH, min(ys)))
                if lx < 1 or ly < 1 or lx + Q.CW > FW - 1 or ly + Q.CH > FH - 1:
                    continue
                cs = [(lx - 2, ly - 1), (lx + Q.CW + 2, ly - 1), (lx - 2, ly + Q.CH + 1), (lx + Q.CW + 2, ly + Q.CH + 1)]
                if not all(inside("lane", *c) == [li] for c in cs):
                    continue
                if strict >= 1 and any(inside("ignore", *c) for c in cs):
                    continue
                if strict == 2 and any(inside("stopline", *c) for c in cs):
                    continue
                if any(_hit((lx, ly, lx + Q.CW, ly + Q.CH), r, 2) for r in rects):
                    continue
                spot = (lx, ly)
                break
            if spot:
                break
        if spot is None:
            return None
        labels[chr(65 + li)] = spot
        rects.append((spot[0], spot[1], spot[0] + Q.CW, spot[1] + Q.CH))

    # 차량 계획: 차로마다 멈춘 차 0~6(4 이상이면 정체) + 움직이는 차 0~2, 차로 밖 0~2
    while True:
        plan = []
        for li in range(len(polys)):
            s = rng.choices(range(7), weights=(10, 18, 16, 18, 16, 12, 10))[0]
            plan += [(li, True)] * s + [(li, False)] * rng.choice((0, 0, 1, 1, 2))
        plan += [(None, rng.random() < 0.6) for _ in range(rng.choice((0, 1, 1, 2)))]
        if 1 <= len(plan) <= 13:
            break
    rng.shuffle(plan)
    vehicles = []
    for target, stationary in plan:
        for _ in range(200):
            w, h = rng.randint(10, 16), rng.randint(9, 14)
            if target is None:
                fx, fy = rng.uniform(6, FW - 6), rng.uniform(h + 2, FH - 3)
            else:
                xs, ys = [p[0] for p in polys[target]], [p[1] for p in polys[target]]
                fx, fy = rng.uniform(min(xs), max(xs)), rng.uniform(min(ys), max(ys))
            x, y = round(fx - w / 2), round(fy - h)
            if x < 1 or y < 1 or x + w > FW - 1 or y + h > FH - 3:
                continue
            px, py = x + w / 2, y + h
            if inside("lane", px, py) != ([] if target is None else [target]):
                continue
            if min(_seg_dist(px, py, *e) for e in edges) < FOOT_MARGIN:
                continue
            rs, gx, gy = [(x, y, x + w, y + h)], 0, 0
            if not stationary:
                ang = rng.uniform(0, 2 * math.pi)
                gx, gy = round(4 * math.cos(ang)), round(4 * math.sin(ang))
                g = (x + gx, y + gy, x + gx + w, y + gy + h)
                if g[0] < 0 or g[1] < 0 or g[2] > FW or g[3] > FH:
                    continue
                rs.append(g)
            if any(_hit(r, q, 2) for r in rs for q in rects):
                continue
            rects.extend(rs)
            vehicles.append(Vehicle(x, y, w, h, stationary, gx, gy))
            break
    if not vehicles:
        return None
    fills = dict(zip((chr(65 + i) for i in range(len(polys))), rng.sample(LANE_FILLS, len(polys))))
    return Scene(zones, vehicles, fills, labels)


# 줄인 과제 (train.py --variant) — 한 장이 요구하는 일을 떼어 내 어디가 막는지 본다. 장면은 평소대로 만든 뒤 줄인다
VARIANTS = {
    "lane1": "차로를 A 하나만 남긴다 (다른 차로에 있던 차는 차로 밖 차가 된다)",
    "nomove": "모든 차를 멈춘 차로 (잔상 없음)",
    "nozones": "정지선·대기 · 무시 구역을 뺀다",
    "first": "풀이의 첫 장만 가르치고 잰다 (문제 캔버스 → 첫 장 — 메모 줄을 읽을 일이 없다)",
    "mark": "한 번에 답하기 전용 — 차로 안에 멈춘 차(정지선·대기 · 무시 구역 밖)를 한 번에 모두 칠한다. 메모 · 답 · 정체 규칙이 없다 (하나씩 고를 일이 없다)",
}


def parse_variant(s: str) -> frozenset:
    v = frozenset(t for t in (s or "").split(",") if t)
    if v - set(VARIANTS):
        raise SystemExit(f"모르는 --variant: {sorted(v - set(VARIANTS))} (쓸 수 있는 것: {', '.join(VARIANTS)})")
    return v


def simplify(sc: Scene, variant) -> Scene:
    zones = [z for z in sc.zones
             if not ("lane1" in variant and z.kind == "lane" and z.label != "A") and not ("nozones" in variant and z.kind != "lane")]
    vs = [Vehicle(v.x, v.y, v.w, v.h, True) if "nomove" in variant else v for v in sc.vehicles]
    keep = {z.label for z in zones if z.kind == "lane"}
    return Scene(zones, vs, {k: f for k, f in sc.fills.items() if k in keep}, {k: p for k, p in sc.labels.items() if k in keep}, mark="mark" in variant)


def make_scene(rng: random.Random, variant=()) -> Scene:
    while True:
        sc = _try_scene(rng)
        if sc is not None:
            return simplify(sc, variant) if variant else sc


def test_scene(name: str, i: int, variant=()) -> Scene:
    """고정 장면 — 같은 이름·번호는 어느 PC 에서나 같은 장면 (variant 를 주면 그 장면을 줄인 것)"""
    return make_scene(random.Random(f"pixelrule-{name}-{i}"), variant)


# ------------------------------------------------------------------------------------------------------------- 그리기
_G = None


def render(sc: Scene, frame: int, with_trace: bool = True) -> np.ndarray:
    """frame 0: 문제, 1..n_frames: 풀이를 그만큼 한 캔버스. with_trace=False 는 한 번에 답하기의 목표(칠과 답만)"""
    global _G
    if _G is None:
        _G = Q.glyphs()
    done = sc.steps[:frame] if with_trace else [s for s in sc.steps[:frame] if s[0] in ("answer", "paint")]
    a = sc.base().copy()
    notes = ""
    for act in done:
        if act[0] in ("note", "tally"):
            notes = act[1]
        if act[0] == "tally":
            v = sc.vehicles[act[2]]
            cx, cy = v.x + v.w // 2, v.y + v.h // 2
            a[cy - 1:cy + 2, cx - 1:cx + 2] = INK
    for act in done:
        if act[0] == "paint":
            v = sc.vehicles[act[1]]
            a[v.y:v.y + v.h, v.x:v.x + v.w] = INK
    img = np.full((PX, PX), 255, np.uint8)
    img[Y0:Y0 + FH] = a
    m = np.zeros((GEO.rows, GEO.cols), np.uint8)
    for r, s in ((0, QUESTION), (NOTE_ROW, notes)):
        b = np.frombuffer(s[:GEO.cols].encode("ascii"), np.uint8) - 32
        m[r, :len(b)] = b
    if any(act[0] == "answer" for act in done):
        m[GEO.q_rows + 1:] = Q.wrap_rows(sc.answer.rjust(GEO.cols), Q.ANS_ROWS, GEO.cols, False)
    txt = _G[m].transpose(0, 2, 1, 3).reshape(PX, PX).copy()
    txt[GEO.line_y, 4:PX - 4] = 0
    return np.minimum(img, txt)


def pair(sc: Scene, arm: str, rng: random.Random, variant=()):
    """학습 쌍 (입력 캔버스, 목표 캔버스)"""
    if arm == "direct":
        return render(sc, 0), render(sc, sc.n_frames, with_trace=False)
    t = 0 if "first" in variant else rng.randint(0, sc.n_frames - 1)
    return render(sc, t), render(sc, t + 1)


# ------------------------------------------------------------------------------------------------------------- 읽기
def read_paint(sc: Scene, img: np.ndarray) -> list:
    """차마다 칠해졌는가 — 상자 안쪽의 어두운 화소 비율: 0.7 이상 True, 0.3 이하 False, 그 사이는 None(못 읽음)"""
    out = []
    for v in sc.vehicles:
        f = float((img[Y0 + v.y + 1:Y0 + v.y + v.h - 1, v.x + 1:v.x + v.w - 1] < 128).mean())
        out.append(True if f >= 0.7 else False if f <= 0.3 else None)
    return out


def score(sc: Scene, img: np.ndarray) -> dict:
    """마지막 캔버스 한 장의 채점 — 답 칸의 수 · 칠 · 메모 줄"""
    ans = Q.read(GEO, img[None])[0].strip()
    paint = read_paint(sc, img)
    notes = D.read_row(GEO, img[None], NOTE_ROW)[0]
    r = {"answer": ans == sc.answer, "paint": all(p is not None and p == inc for p, inc in zip(paint, sc.incident)),
         "notes": notes == sc.notes_final, "got": ans, "got_notes": notes,
         "cars": len(paint), "cars_ok": sum(p is not None and p == inc for p, inc in zip(paint, sc.incident))}
    r["solved"] = r["answer"] and r["paint"]
    return r


def shortcuts(scs) -> dict:
    """규칙의 일부만 아는 풀이가 칠을 다 맞히는 장면 비율 — 시험 세트가 규칙의 어느 조각을 얼마나 묻는지의 기준선"""
    rules = {
        "차로 안 멈춘 차를 모두": lambda st, lane, stop, ign: st and lane,
        "+ 무시 구역 빼기": lambda st, lane, stop, ign: st and lane and not ign,
        "+ 정지선·대기 빼기 (정체는 모름)": lambda st, lane, stop, ign: st and lane and not ign and not stop,
        "아무것도 안 칠함": lambda st, lane, stop, ign: False,
    }
    return {name: sum(all(f(*fa) == inc for fa, inc in zip(sc.facts, sc.incident)) for sc in scs) / len(scs) for name, f in rules.items()}


# ------------------------------------------------------------------------------------------------------------- 명령
def _show(out: str, n: int) -> None:
    rows = []
    for i in range(n):
        sc = test_scene("show", i)
        fr = [render(sc, t) for t in range(sc.n_frames + 1)]
        pick = [fr[0]] + [fr[round(k * sc.n_frames / 4)] for k in (1, 2, 3)] + [fr[-1], render(sc, sc.n_frames, with_trace=False)]
        rows.append(np.concatenate([np.pad(f, 2, constant_values=128) for f in pick], 1))
        print(f"{i}: 차 {len(sc.vehicles)}대 · 풀이 {sc.n_frames}장 · 메모 '{sc.notes_final}' · 답 {sc.answer} · {sorted(sc.tags)}")
    Image.fromarray(np.concatenate(rows, 0)).resize((6 * 196 * 2, n * 196 * 2), Image.NEAREST).save(out)
    print(f"{out} — 왼쪽부터 문제 · 풀이 1/4 · 2/4 · 3/4 · 마지막 장 · 한 번에 답하기의 목표")


def _stats(n: int) -> None:
    from collections import Counter
    tags, frames, ans, cars = Counter(), [], Counter(), []
    for i in range(n):
        sc = test_scene("stats", i)
        tags.update(sc.tags)
        frames.append(sc.n_frames)
        ans[sc.answer] += 1
        cars.append(len(sc.vehicles))
    print(f"장면 {n}개 — 종류(겹칠 수 있다): " + ", ".join(f"{k} {v / n:.1%}" for k, v in sorted(tags.items())))
    print(f"풀이 장 수: 평균 {np.mean(frames):.1f} · 최소 {min(frames)} · 최대 {max(frames)}   차량 수: 평균 {np.mean(cars):.1f} · 최대 {max(cars)}")
    print("답(유고 후보 수) 분포: " + ", ".join(f"{k}: {v / n:.1%}" for k, v in sorted(ans.items())))


def _dump(out: str, n: int, name: str) -> None:
    Path(out).parent.mkdir(parents=True, exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        for i in range(n):
            sc = test_scene(name, i)
            f.write(json.dumps({"id": f"{name}-{i}", **sc.to_json(), "py_incident": sc.py_incident}) + "\n")
    print(f"{out} — 장면 {n}개 ({name})")


def load_set(scenes: str, labels: str | None = None) -> list:
    """dump 가 쓴 장면들. labels(TrackerCheck pixelrule 의 출력)를 주면 그 판정을 정답으로 쓴다"""
    lab = {}
    if labels:
        for line in open(labels, encoding="utf-8"):
            d = json.loads(line)
            lab[d["id"]] = d["incident"]
    out = []
    for line in open(scenes, encoding="utf-8"):
        d = json.loads(line)
        if labels and d["id"] not in lab:
            raise SystemExit(f"판정 파일에 {d['id']} 가 없습니다")
        sc = Scene.from_json(d, lab.get(d["id"]))
        sc.id = d["id"]
        out.append(sc)
    return out


def _check(scenes: str, labels: str) -> int:
    bad = 0
    scs = load_set(scenes, labels)
    for sc in scs:
        if sc.incident != sc.py_incident:
            bad += 1
            if bad <= 5:
                print(f"다름 {sc.id}: C# {sc.incident} · 파이썬 {sc.py_incident}")
    cars = sum(len(sc.vehicles) for sc in scs)
    print(f"장면 {len(scs)}개 · 차량 {cars}대 — 파이썬 판정과 C# 판정이 다른 장면 {bad}개")
    return bad


if __name__ == "__main__":
    a = sys.argv[1:]
    if a[:1] == ["show"] and len(a) >= 2:
        _show(a[1], int(a[2]) if len(a) > 2 else 6)
    elif a[:1] == ["stats"]:
        _stats(int(a[1]) if len(a) > 1 else 2000)
    elif a[:1] == ["dump"] and len(a) >= 3:
        _dump(a[1], int(a[2]), a[3] if len(a) > 3 else "test")
    elif a[:1] == ["check"] and len(a) == 3:
        sys.exit(min(_check(a[1], a[2]), 255))
    else:
        print(__doc__)
        sys.exit(2)
