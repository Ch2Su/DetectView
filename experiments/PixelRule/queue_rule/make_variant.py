"""앱 IncidentRules.cs 를 obj/gen/IncidentRulesX.cs 로 복사하며 정체 제외만 바꿀 수 있게 한다 (앱 코드는 그대로 — 2026-12-12).
바꾸는 자리를 글자로 찾으니 앱의 그 줄이 바뀌면 여기서 멈춘다(조용히 앱과 다른 규칙을 재지 않게)."""
from pathlib import Path

HERE = Path(__file__).resolve().parent
SRC = HERE.parents[2] / "IncidentRules.cs"
OUT = HERE / "obj" / "gen" / "IncidentRulesX.cs"


def sub(src: str, old: str, new: str) -> str:
    if src.count(old) != 1:
        raise SystemExit(f"IncidentRules.cs 에서 바꿀 자리를 못 찾음(또는 여럿): {old[:60]!r}")
    return src.replace(old, new)


def main() -> None:
    src = SRC.read_text(encoding="utf-8-sig")
    src = sub(src, "namespace DetectView\n", "namespace DetectView.X\n")
    src = sub(src, "internal sealed record IncidentOptions\n    {", """internal sealed record IncidentOptions
    {
        public string Mode { get; init; } = "zone";   // zone(앱) · off · local
        public double Radius { get; init; } = 3;       // local: 후보 박스 큰 변 × 이만큼 안의 정지 차량만 센다
        public bool OnsetOnly { get; init; }           // 정체는 세기 시작할 때만 본다 (센 뒤에 생긴 줄은 막지 않는다)
        public string Clue { get; init; } = "";        // 정체여도 막지 않는 단서: r = 자신이 출동 차량이거나 근처에 멈춘 출동 차량 · p = 근처에 사람
        public double ClueRadius { get; init; } = 5;""")
    src = sub(src, """                bool queue = lane != null && stationaryIn.GetValueOrDefault(lane.Id) - 1 >= _o.QueueOthers;
                bool holds = cond && (declared || !queue);""", """                bool queue = _o.Mode switch
                {
                    "off" => false,
                    "local" => lane != null && LocalOthers(d, lane, cands) >= _o.QueueOthers,
                    _ => lane != null && stationaryIn.GetValueOrDefault(lane.Id) - 1 >= _o.QueueOthers,
                };
                if (queue && _o.Clue.Length > 0 && ClueNear(d, dets)) queue = false;
                bool counting = s != null && s.Since >= 0;
                bool holds = cond && (declared || (_o.OnsetOnly && counting) || !queue);""")
    src = sub(src, "\n        /// <summary>이번 프레임에서 확정된", """
        private bool ClueNear(Det d, IReadOnlyList<Det> dets)
        {
            if (_o.Clue.Contains('r') && d.Label == "responder") return true;
            double fx = d.X + d.W / 2, fy = d.Y + d.H, r = Math.Max(d.W, d.H) * _o.ClueRadius;
            foreach (var o in dets)
            {
                if (o.TrackId == d.TrackId) continue;
                bool hit = (_o.Clue.Contains('r') && o.Label == "responder" && o.Stationary) || (_o.Clue.Contains('p') && o.Label == "person");
                if (!hit) continue;
                double dx = o.X + o.W / 2 - fx, dy = o.Y + o.H - fy;
                if (dx * dx + dy * dy <= r * r) return true;
            }
            return false;
        }

        private int LocalOthers(Det d, ZoneShape lane, List<(Det D, ZoneShape? Lane, bool Cond)> cands)
        {
            double fx = d.X + d.W / 2, fy = d.Y + d.H, r = Math.Max(d.W, d.H) * _o.Radius;
            int n = 0;
            foreach (var (o, ol, _) in cands)
            {
                if (o.TrackId == d.TrackId || !o.Stationary || ol == null || ol.Id != lane.Id) continue;
                double dx = o.X + o.W / 2 - fx, dy = o.Y + o.H - fy;
                if (dx * dx + dy * dy <= r * r) n++;
            }
            return n;
        }

        /// <summary>이번 프레임에서 확정된""")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(src, encoding="utf-8")
    print("만듦:", OUT)


if __name__ == "__main__":
    main()
