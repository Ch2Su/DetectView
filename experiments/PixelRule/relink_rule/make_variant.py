"""앱 Tracker.cs 를 obj/gen/TrackerX.cs 로 복사하며 '멈춘 트랙 다시 잇기'에 자리 잡은 박스를 더할 수 있게 한다 (앱 코드는 그대로 — 2026-12-12).

멈춘 차가 한쪽부터 가려지면 박스가 좁아진 채 끊겨, 다시 나타난 온전한 박스와의 IoU 가 다시 잇기 문턱(0.5)에 못 미친다
(test5 화물차 38.4초 — 마지막 박스 폭 39 vs 다시 나온 박스 폭 65, IoU 0.485). 변형은 멈춘 동안의 박스를 0.1초마다 최근 5초 모아 두고
다시 이을 때 그 네 변 중앙값 박스와의 IoU 도 본다(둘 중 큰 쪽 — 마지막 박스로 잇던 것은 그대로 잇는다).
바꾸는 자리를 글자로 찾으니 앱의 그 줄이 바뀌면 여기서 멈춘다(조용히 앱과 다른 추적기를 재지 않게)."""
from pathlib import Path

HERE = Path(__file__).resolve().parent
SRC = HERE.parents[2] / "Tracker.cs"
OUT = HERE / "obj" / "gen" / "TrackerX.cs"


def sub(src: str, old: str, new: str) -> str:
    if src.count(old) != 1:
        raise SystemExit(f"Tracker.cs 에서 바꿀 자리를 못 찾음(또는 여럿): {old[:60]!r}")
    return src.replace(old, new)


def main() -> None:
    src = SRC.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    src = sub(src, "namespace DetectView\n", "namespace DetectView.X\n")
    src = sub(src, "        public double RelinkIouThreshold { get; init; } = 0.5;\n", """        public double RelinkIouThreshold { get; init; } = 0.5;

        public bool RelinkRest { get; init; }               // 다시 이을 때 자리 잡은 박스(멈춘 동안 박스의 네 변 중앙값)와의 IoU 도 본다
        public double RestWindowMs { get; init; } = 5000;   // 그 박스를 모으는 기간 — 끊기기 직전 가림(test5 약 0.5초)보다 넉넉히
        public double RestStepMs { get; init; } = 100;      // 모으는 간격 (트랙마다 많아야 50개)
        public double RestShrink { get; init; } = double.PositiveInfinity;   // 마지막 박스 넓이가 자리 잡은 박스의 이만큼 이하일 때만(가려져 좁아진 흔적) — 기본은 조건 없음
        public double RestMinSize { get; init; }            // 자리 잡은 박스의 √(W·H) 가 이만큼(px) 이상일 때만 — 작은 먼 차는 박스가 크게 떨려 옆 차와 이어졌다
""")
    src = sub(src, "                    double iou = IoU(predicted, dets[i]);\n", """                    double iou = IoU(predicted, dets[i]);
                    if (relink && RelinkRest && t.Rest() is { } rest && rest.W * rest.H >= RestMinSize * RestMinSize
                        && t.Last.W * t.Last.H <= RestShrink * rest.W * rest.H)
                        iou = Math.Max(iou, IoU(rest, dets[i]));
""")
    src = sub(src, """                    if (Math.Sqrt(bx * bx + by * by) > allowed) IsStationary = false;
                }
            }
        }
""", """                    if (Math.Sqrt(bx * bx + by * by) > allowed) IsStationary = false;
                }
            }

            if (!IsStationary) _rest.Clear();
            else if (p.RelinkRest && (_rest.Count == 0 || timeMs - _rest[^1].Ms >= p.RestStepMs))
            {
                _rest.Add((timeMs, det));
                while (timeMs - _rest[0].Ms > p.RestWindowMs) _rest.RemoveAt(0);
            }
        }

        private readonly List<(double Ms, Det Box)> _rest = [];

        /// <summary>멈춘 동안(최근 <see cref="Tracker.RestWindowMs"/>) 박스의 네 변 중앙값 — 끊기기 직전에 가려 좁아진 박스에 덜 끌린다.</summary>
        internal Det? Rest()
        {
            if (_rest.Count == 0) return null;
            static double Med(List<double> v) { v.Sort(); int n = v.Count; return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2; }
            double x1 = Med(_rest.ConvertAll(r => r.Box.X)), y1 = Med(_rest.ConvertAll(r => r.Box.Y));
            double x2 = Med(_rest.ConvertAll(r => r.Box.X + r.Box.W)), y2 = Med(_rest.ConvertAll(r => r.Box.Y + r.Box.H));
            return Last with { X = x1, Y = y1, W = x2 - x1, H = y2 - y1 };
        }
""")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(src, encoding="utf-8")
    print("만듦:", OUT)


if __name__ == "__main__":
    main()
