"""끊긴 트랙 다시 잇기 변형을 정답 붙은 추적 결과(../out/tracks)에 돌려 견준다 (2026-12-12).

  uv run --no-project --python 3.12 --with numpy python experiments/PixelRule/relink_rule/score.py [--build 이름] [--zones full,app] [--joins rest,…]

--build: dotnet build -o bin/<이름> (스마트 앱 컨트롤이 새 exe 를 막을 수 있어 빌드마다 새 폴더). 빼면 bin/ 의 가장 최근 exe.
수는 트랙이 아니라 **차**로 센다 — 같은 차가 끊겨 트랙 여럿이 된 것을 잇는 실험이라, 정답 표시가 찍힌 트랙과 track_tokens.same_car 가 이은 조각을 한 차로 묶는다.
  다시 선언 = 같은 구간에서 앞서 선언된 박스와 IoU ≥ 0.3 인 자리에 또 선언 (같은 차가 두 행 — test5 화물차 38.4초 끊김 뒤 44.9초)
  추적 끝 = 선언된 후보가 '관찰 끊김 (추적 끝)'으로 끝난 수
  켜진 초 = 머리줄 '⚠ 유고 후보 N' 에 들어 있던 시간(선언부터 끝 행이 나온 프레임까지 — 화면 구간이 바뀌거나 영상이 끝나면 거기까지)을 돌발(정답 1) 차 · 오경보(정답 0) 따로,
    그 차가 보이던 동안 / 안 보이다 다시 보인 공백(이어 준 가림 · 깜빡임) / 마지막으로 본 뒤 끝 행까지(끝을 기다림 — 영상이 먼저 끝나면 거기까지)로 나눠서
  늦은 끝 = '추적 끝' 행이 마지막으로 본 때보다 몇 초 뒤에 나왔나(평균 · 가장 긺 — 2단계 hold 변형은 기다린 만큼 늦다)
--joins <변형,…>: 그 변형이 새로 이은 자리를 모두 적는다(눈으로 볼 목록 — 시각 · 공백 · 파일의 두 번호와 그 정답).
--diff <변형,…>: 그 변형의 선언 · 끝이 app 과 다른 영상마다 둘을 나란히 적는다(2단계 — 선언된 후보의 긴 끊김)."""
import argparse, json, subprocess, sys
from collections import defaultdict
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent
DATA = HERE.parent / "out" / "tracks"
sys.path.insert(0, str(HERE.parent))
import track_tokens as tt  # noqa: E402  (같은 차 묶음을 정답 만들 때와 같은 법으로)


def build(name: str) -> Path:
    out = HERE / "bin" / name
    subprocess.run(["dotnet", "build", str(HERE / "RelinkRule.csproj"), "-c", "Release", "-o", str(out), "-nologo", "-v", "q"], check=True)
    return out / "RelinkRule.exe"


def iou(a, b) -> float:
    return tt.iou(tuple(a), tuple(b))


def cars_of(stem: str) -> dict:
    """정답 표시가 찍힌 트랙 → 차 번호(찍힌 트랙 번호), same_car 로 이은 조각도 같은 차"""
    head, frames, obs = tt.load(DATA / f"{stem}.jsonl")
    doc = json.loads((DATA / f"{stem}.label.json").read_text(encoding="utf-8"))
    car = {}
    for m in doc.get("marks", []):
        if m.get("role") == "normal":
            continue
        tid = tt.mark_track(obs, frames, head["fw"], head["fh"], m)
        if tid: car.setdefault(tid, tid)
    for tid, src in tt.same_car(obs, list(car)).items():
        car[tid] = car[src]
    return car


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--build"); ap.add_argument("--zones", default="full,app"); ap.add_argument("--joins", default=""); ap.add_argument("--diff", default="")
    a = ap.parse_args()
    if a.build: exe = build(a.build)
    else:
        found = sorted((HERE / "bin").glob("*/RelinkRule.exe"), key=lambda p: p.stat().st_mtime)
        if not found: raise SystemExit("빌드한 exe 가 없음 — --build <이름>")
        exe = found[-1]

    stems = sorted(p.name[:-len(".label.json")] for p in DATA.glob("*.label.json"))
    meta = {}
    for stem in stems:
        z = np.load(DATA / f"{stem}.npz")
        info = {int(t): (int(l), int(r)) for t, l, r in zip(z["track_id"], z["label"], z["role"])}
        meta[stem] = (info, cars_of(stem), bool(json.loads((DATA / f"{stem}.label.json").read_text(encoding="utf-8")).get("incident")))

    for zm in a.zones.split(","):
        rows = defaultdict(lambda: defaultdict(float)); joins = defaultdict(list); names = []; diffs = defaultdict(list); late = defaultdict(list)
        car_total = defaultdict(set)
        for stem in stems:
            info, car, inc = meta[stem]
            for tid, c in car.items():
                if info.get(tid, (9, 9))[0] == 1: car_total[info[tid][1]].add((stem, c))
            out = subprocess.run([str(exe), str(DATA / f"{stem}.jsonl"), str(HERE.parent / "queue_rule" / "zones.json"), zm],
                                 capture_output=True, text=True, encoding="utf-8", check=True).stdout
            res = {d["name"]: d for d in map(json.loads, out.strip().splitlines())}
            names = names or list(res)
            for n, d in res.items():
                r = rows[n]
                r["tracks"] += d["tracks"]; r["joins"] += len(d["joins"]); r["splits"] += d["splits"]
                caught = set()
                for i, x in enumerate(d["decl"]):
                    l, role = info.get(x["orig"], (9, 9))
                    r["decl"] += 1
                    if l == 0: r["fp"] += 1; r["fp_neg"] += not inc; r["fp4"] += stem == "test4"
                    elif l != 1: r["unk"] += 1
                    if x["orig"] in car: caught.add((car[x["orig"]], role))
                    if any(p["seg"] == x["seg"] and iou(p["box"], x["box"]) >= 0.3 for p in d["decl"][:i]):
                        r["redecl"] += 1; r["redecl_pos"] += l == 1
                for c, role in caught:
                    r[f"car{role}"] += 1
                r["lostend"] += sum(1 for e in d["ends"] if e["lost"])
                late[n] += [e["at"] - e["ms"] for e in d["ends"] if e["lost"]]
                for o in d["on"]:
                    l = info.get(o["orig"], (9, 9))[0]
                    k = "on1" if l == 1 else "on0" if l == 0 else "on9"
                    r[k + "s"] += o["seen"] / 1000; r[k + "b"] += o["bridged"] / 1000; r[k + "t"] += o["tail"] / 1000
            def evs(d):
                out = []
                for x in d["decl"]:
                    out.append((x["ms"], f"선언 #{x['id']}({info.get(x['orig'], (9, 9))[0]}) {x['ms']/1000:.1f}"))
                for e in d["ends"]:
                    if e["note"] in ("영상 끝", "화면 구간 바뀜"): continue
                    why = "추적 끝" if e["lost"] else (e["note"] or "해소")
                    out.append((e["at"], f"끝 #{e['id']}({info.get(e['orig'], (9, 9))[0]}) {e['ms']/1000:.1f}({why}, {e['at']/1000:.1f}에)"))
                return [t for _, t in sorted(out)]
            for dn in filter(None, a.diff.split(",")):
                if evs(res[dn]) != evs(res["app"]):
                    diffs[dn].append(f"  {stem}{' (돌발 영상' if inc else ' (아님 영상'} · 끝 {res['app']['end']/1000:.1f}초)\n    app   : {' · '.join(evs(res['app']))}\n    {dn:6s}: {' · '.join(evs(res[dn]))}")
            for jn in filter(None, a.joins.split(",")):
                for j in res[jn]["joins"]:
                    lf, lt = info.get(j["from"], (9, 9)), info.get(j["to"], (9, 9))
                    joins[jn].append(f"  {stem:32s} {j['ms']/1000:7.2f}초 공백 {j['gap']/1000:5.2f}초  #{j['from']}({lf[0]}) → #{j['to']}({lt[0]})")
            n = "off"   # 자리 잡은 박스를 끈 앱 추적기 = 파일을 만든 추적기
            if json.dumps(res[n]["decl"]) != json.dumps(res["orig"]["decl"]) or res[n]["joins"] or res[n]["splits"]:
                print(f"!! {stem}: {n} 이(가) 파일의 번호·선언과 다르다 — 하네스가 앱과 어긋남")

        n_sub = len(car_total[1]) + len(car_total[3]); n_resp = len(car_total[2])
        print(f"\n## 구역 {zm} — 영상 {len(stems)}개 · 정답 차 {n_sub + n_resp}(문제 차량 {n_sub} · 출동 차량 {n_resp}) · exe {exe.parent.name}")
        print(f"{'변형':8s} {'트랙':>6s} {'이음':>5s} {'선언':>5s} {'문제 차량':>9s} {'출동':>6s} {'오경보':>6s} {'아님 영상':>8s} {'test4':>5s} {'모름':>4s} {'다시 선언':>8s} {'(정답 차)':>8s} {'추적 끝':>6s}"
              f" {'켜진 초 돌발 보임/공백/끝 기다림':>24s} {'오경보 보임/공백/끝 기다림':>22s} {'늦은 끝 평균':>11s} {'(가장 긺)':>8s}")
        for n in names:
            r = rows[n]; lt = late[n]
            print(f"{n:8s} {r['tracks']:6.0f} {r['joins']:5.0f} {r['decl']:5.0f} {r['car1'] + r['car3']:4.0f}/{n_sub:<4d} {r['car2']:2.0f}/{n_resp:<3d}"
                  f" {r['fp']:6.0f} {r['fp_neg']:8.0f} {r['fp4']:5.0f} {r['unk']:4.0f} {r['redecl']:8.0f} {r['redecl_pos']:8.0f} {r['lostend']:6.0f}"
                  f" {r['on1s']:11.1f} / {r['on1b']:4.1f} / {r['on1t']:4.1f} {r['on0s']:9.1f} / {r['on0b']:4.1f} / {r['on0t']:4.1f} {(sum(lt) / len(lt) / 1000 if lt else 0):11.2f} {(max(lt) / 1000 if lt else 0):8.2f}")
        for dn, ds in diffs.items():
            print(f"\n== {dn} 의 선언 · 끝이 app 과 다른 영상 {len(ds)}개 (괄호 = 정답: 1 돌발 · 0 아님 · -1/9 모름, 끝은 행의 시각(사유, 나온 때))")
            print("\n".join(ds))
        for jn, js in joins.items():
            print(f"\n== {jn} 가 이은 자리 {len(js)}곳 (괄호 = 정답: 1 돌발 · 0 아님 · -1/9 모름)")
            print("\n".join(js))


if __name__ == "__main__":
    main()
