"""정체 제외 변형을 정답 붙은 추적 결과(../out/tracks 의 *.jsonl · *.npz · *.label.json)에 돌려 견준다 (2026-12-12).

  uv run --no-project --python 3.12 --with numpy python experiments/PixelRule/queue_rule/score.py [--build 이름] [--vars "…"] [--detail 이름,…] [--zones full,road,road+stop,lane+stop]

--build: make_variant.py → dotnet build -o bin/<이름> (스마트 앱 컨트롤이 새 exe 를 막을 수 있어 빌드마다 새 폴더). 빼면 bin/ 의 가장 최근 exe.
--zones: full = 화면 전체를 차로 구역 하나로(기본 — 수치는 규칙의 민감도) · road · road+stop · lane+stop = zones.json 의 구역 초안으로
(모드 뜻은 Program.cs 머리말 — 파일에 없는 영상은 화면 전체: 그 영상들은 정체 제외를 꺼도 선언이 없어 구역이 결과를 못 바꾼다)."""
import argparse, json, subprocess, sys
from pathlib import Path
import numpy as np

HERE = Path(__file__).resolve().parent
DATA = HERE.parent / "out" / "tracks"
DEFAULT = ("app=zone:3;off=off;onset=zone:3:0:1;loc2r5=local:2:5;rSelf=zone:3:0:0:r:0;locRself=local:2:5:0:r:0;"
           "locR1.5=local:2:5:0:r:1.5;locRP1.5=local:2:5:0:rp:1.5;locRP3=local:2:5:0:rp:3")


def build(name: str) -> Path:
    subprocess.run([sys.executable, str(HERE / "make_variant.py")], check=True)
    out = HERE / "bin" / name
    subprocess.run(["dotnet", "build", str(HERE / "QueueRule.csproj"), "-c", "Release", "-o", str(out), "-nologo", "-v", "q"], check=True)
    return out / "QueueRule.exe"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--build"); ap.add_argument("--vars", default=DEFAULT); ap.add_argument("--detail", default=""); ap.add_argument("--zones", default="full")
    a = ap.parse_args()
    if a.build: exe = build(a.build)
    else:
        found = sorted((HERE / "bin").glob("*/QueueRule.exe"), key=lambda p: p.stat().st_mtime)
        if not found: raise SystemExit("빌드한 exe 가 없음 — --build <이름>")
        exe = found[-1]
    names = [v.split("=")[0] for v in a.vars.split(";")]

    for zm in a.zones.split(","):
        vids = []
        for lab in sorted(DATA.glob("*.label.json")):
            doc = json.loads(lab.read_text(encoding="utf-8"))
            stem = lab.name[:-len(".label.json")]
            jl, npz = DATA / f"{stem}.jsonl", DATA / f"{stem}.npz"
            last = 0
            with open(jl, encoding="utf-8") as f:
                f.readline()
                for line in f: last = json.loads(line)["ms"]
            z = np.load(npz)
            info = {int(t): (int(l), int(r)) for t, l, r in zip(z["track_id"], z["label"], z["role"])}
            zargs = [] if zm == "full" else [str(HERE / "zones.json"), zm]
            out = subprocess.run([str(exe), str(jl), a.vars, *zargs], capture_output=True, text=True, encoding="utf-8", check=True).stdout
            dec = {}
            for line in out.strip().splitlines():
                n, _, body = line.partition("\t")
                dec[n] = {int(x.split(":")[0]) for x in body.split(",") if x}
            vids.append(dict(stem=stem, inc=bool(doc.get("incident")), dur=last, info=info, dec=dec))

        neg_h = sum(v["dur"] for v in vids if not v["inc"]) / 3.6e6
        allpos = [(v, t) for v in vids for t, (l, r) in v["info"].items() if l == 1]
        n_sub = sum(1 for v, t in allpos if v["info"][t][1] in (1, 3)); n_resp = sum(1 for v, t in allpos if v["info"][t][1] == 2)
        inc_vids = [v for v in vids if v["inc"]]
        sub_vids = [v for v in inc_vids if any(r in (1, 3) for l, r in v["info"].values())]
        print(f"\n## 구역 {zm}")
        print(f"영상 {len(vids)}개 {sum(v['dur'] for v in vids)/6e4:.1f}분 (돌발 {len(inc_vids)} · 아님 {len(vids)-len(inc_vids)} {neg_h*60:.1f}분)"
              f" · 돌발 트랙 {len(allpos)} (문제 차량 {n_sub} · 출동 차량 {n_resp}) · exe {exe.parent.name}")
        print(f"{'변형':10s} {'돌발 트랙':>9s} {'문제 차량':>9s} {'출동':>6s} {'문제차 영상':>10s} {'돌발 영상':>9s} {'오경보':>5s} {'아님 영상':>8s} {'아님/시간':>8s} {'test4':>5s} {'모름':>4s}")
        for n in names:
            c = dict(pos=0, sub=0, resp=0, fp=0, fpneg=0, fp4=0, unk=0); vs = vi = 0
            for v in vids:
                got_sub = got_pos = False
                for t in v["dec"].get(n, ()):
                    if t not in v["info"]: continue
                    l, r = v["info"][t]
                    if l == 1:
                        c["pos"] += 1; got_pos = True
                        if r in (1, 3): c["sub"] += 1; got_sub = True
                        if r == 2: c["resp"] += 1
                    elif l == 0:
                        c["fp"] += 1; c["fpneg"] += not v["inc"]; c["fp4"] += v["stem"] == "test4"
                    else: c["unk"] += 1
                vs += v in sub_vids and got_sub; vi += v["inc"] and got_pos
            print(f"{n:10s} {c['pos']:3d}/{len(allpos):<5d} {c['sub']:3d}/{n_sub:<5d} {c['resp']:2d}/{n_resp:<3d} {vs:4d}/{len(sub_vids):<5d} {vi:3d}/{len(inc_vids):<5d}"
                  f" {c['fp']:5d} {c['fpneg']:8d} {c['fpneg']/neg_h:8.0f} {c['fp4']:5d} {c['unk']:4d}")
        for n in filter(None, a.detail.split(",")):
            print(f"\n== {n} 영상별")
            for v in vids:
                d = v["dec"].get(n, set())
                p = sorted(t for t in d if v["info"].get(t, (9,))[0] == 1); f = sorted(t for t in d if v["info"].get(t, (9,))[0] == 0)
                npos = sum(1 for l, r in v["info"].values() if l == 1)
                if npos or f: print(f"  {v['stem']:32s} 돌발 {len(p)}/{npos} 오경보 {len(f)}  잡은 {p} 오경보 {f[:12]}")


if __name__ == "__main__":
    main()
