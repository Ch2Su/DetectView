# PixelRule — 유고 규칙을 그림으로 (화소만 보는 모델에 규칙 가르치기)

연구용 실험이다 — 앱에는 들어가지 않고 쓸모를 따지지 않는다(유고 규칙은 이미 `IncidentRules.cs` 의 코드 몇십 줄이다).
논문 [Pixel is All You Need](https://arxiv.org/abs/2611.22820)(2026-11)의 주장을 DetectView 의 문제로 옮겨 재현해 본다 (2026-12-10 시작, 사용자 요청).

- **논문**: 글자 토큰·토크나이저·텍스트 인코더·VAE 없이 처음부터 학습한 화소 공간 flow-matching 트랜스포머(7.6M~458M)가
  192×192 회색 캔버스에 그려진 문제를 읽고 답도 화소로 쓴다. 한 번에 답을 그리게 하는 것보다 **캔버스를 한 장씩 이어 쓰게** 하면 훨씬 잘 푼다
  (세고 칠하기 계열 과제 130M: 98.1% 대 29~31%). 과제는 모두 합성이고 실제 영상은 다루지 않는다
- **여기서 보는 것**: 그 논문의 Count Then Paint(구역마다 점을 세고 가장 많은 구역을 칠한다)가 우리 유고 규칙과 같은 꼴이다 —
  차로마다 멈춘 차를 세고, 정체면 빼고, 아니면 칠한다. 그래서 ① 한 번에 답하기와 한 장씩 쓰기의 차이가 이 규칙에서도 나오는가
  ② 모델 크기(7.6M · 33M)에 따라 어떻게 달라지는가를 본다. 정답은 **앱의 규칙 코드**가 낸다

## 과제

192×192 회색 캔버스. 맨 윗줄은 질문(늘 같은 글자 `paint lane incidents` — 화소로만 들어간다), 그 아래 192×112 가 장면, 메모 줄, 가로줄, 답 칸 두 줄.

| 그림 | 뜻 |
|---|---|
| 밝은 회색 면 + 글자 A·B·C | 차로 구역 (2~3개, 서로 붙어 있다) |
| 빗금 띠 | 정지선·대기 구역 |
| 어두운 회색 면 | 무시 구역 |
| 흰 상자 | 차량 — **발은 상자 아래 가운데**. 움직이는 차는 어긋난 회색 잔상이 붙고 멈춘 차는 없다 |

규칙은 `IncidentDetector.Update` 의 한 순간 판정이다(5초 지속 조건은 뺐다):

1. 발이 무시 구역 안이면 없는 차다
2. 발이 차로 안이고 멈춘 차면 그 차로의 '멈춘 차' 수에 든다 — 정지선·대기 구역 안이어도 든다
3. 유고 후보 = 멈춘 차 · 발이 차로 안 · 정지선·대기 밖 · 그 차로에 자신 말고 멈춘 차가 3대 미만(4대부터 정체)

모델이 할 일: **유고 후보만 검게 칠하고 그 수를 답 칸에 쓴다.**

- **한 장씩 쓰기**(`--arm video`): ① 차로 A 부터 그 차로의 멈춘 차를 한 장에 한 대씩 — 상자에 점을 찍고 메모 줄의 수를 올린다(`A1` → `A2` → `A2 B1` …)
  ② 차로마다 한 장씩 판정(`+` 정체 아님 · `-` 정체 → `A2+ B5- C0+`) ③ 유고 후보를 한 장에 한 대씩 칠한다 ④ 마지막 장에 수를 쓴다.
  풀이는 5~22장(평균 13장). 평가 때는 장 수를 알려 주지 않는다 — 답 칸에 글자가 생길 때까지 굴린다
- **한 번에 답하기**(`--arm direct`): 문제 캔버스 → 칠과 답만 있는 캔버스

`python rule_task.py show out\show.png` 가 장면 여섯 개의 문제·풀이 장·목표를 한 장에 그린다.

## 정답은 앱의 규칙이 낸다

- 학습 장면은 그때그때 새로 만들고 정답은 `rule_task.py` 의 `judge`(규칙을 옮겨 적은 사본)가 낸다
- **고정 시험 세트 1,024개의 정답은 `TrackerCheck pixelrule`** 이 낸다 — 장면을 `IncidentDetector` 에 0~5초 동안 0.5초마다 넣고 선언됐는지를 읽는다
- 사본이 앱과 같은가: 시험 세트 1,024 + 대조용 20,000 장면(차량 197,561대)에서 **다른 판정 0** (2026-12-10 데스크탑, `rule_task.py check`)
- 구역 그림은 화소 중심에서 규칙과 같은 `Contains` 로 칠하고, 발은 모든 구역 변에서 2.5px 넘게 떨어뜨린다(그림으로 가릴 수 없는 장면을 만들지 않는다)
- 채점기 점검(시험 세트): 정답 마지막 장은 1.000, 문제 그대로는 0.000, 답 쓰기 직전 장은 0.000(칠만 맞음), 정답에 잡음(σ 12)을 얹어도 1.000

시험 세트 구성(겹칠 수 있다): 정체 차로가 있는 장면 613 · 정지선 안에 멈춘 차가 있는 장면 342 · 무시 구역 안에 멈춘 차가 있는 장면 204 · 셋 다 없는 장면 213.
규칙의 일부만 알 때 칠을 다 맞히는 장면 비율 — 모델 수치를 읽을 때의 기준선:

| 풀이 | 칠 정답 |
|---|---|
| 아무것도 안 칠함 | 11.9% |
| 차로 안 멈춘 차를 모두 칠함 | 20.8% |
| + 무시 구역 빼기 | 28.6% |
| + 정지선·대기 빼기 (정체는 모름) | 40.1% |

## 채점

- `answer`: 답 칸의 글자(가장 가까운 글꼴 모양으로 읽는다 — 논문 저장소의 `canvas.read`)가 유고 후보 수와 같다
- `paint`: 모든 차량이 맞다 — 상자 안쪽의 어두운 화소가 70% 이상이면 칠함, 30% 이하면 안 칠함, 그 사이는 틀림
- **`solved` = answer 와 paint 둘 다**(두 방식을 견주는 수치). 한 장씩 쓰기는 `notes`(메모 줄이 정답과 같다) · `frames_ok`(정답과 같은 장 수) · `no_answer`(끝내 답을 안 씀)도 낸다
- 장면 종류별 `solved_plain` · `solved_queue` · `solved_stopline` · `solved_ignore`

## 준비 · 실행

```powershell
# 논문 저장소(MIT)를 고정한 커밋으로 받는다 — 저장소에 넣지 않는다(.gitignore). 모델(model.py)·캔버스와 글자 읽기(canvas.py)·글꼴을 가져다 쓴다
git clone https://github.com/BXZZcj/Pixel-is-All-You-Need experiments\PixelRule\upstream
git -C experiments\PixelRule\upstream checkout e548b0d46474516bcccda0745953f83a54e9fb8a

uv venv experiments\PixelRule\.venv --python 3.12
uv pip install --python experiments\PixelRule\.venv\Scripts\python.exe torch==2.10.0 --index-url https://download.pytorch.org/whl/cu128
uv pip install --python experiments\PixelRule\.venv\Scripts\python.exe "numpy>=1.24" "pillow>=10.0"

# 시험 세트 + 앱 규칙의 판정 (TrackerCheck 를 먼저 빌드한다)
cd experiments\PixelRule
.venv\Scripts\python.exe -X utf8 rule_task.py dump out\sets\test.jsonl 1024 test
..\TrackerCheck\bin\<빌드>\TrackerCheck.exe pixelrule out\sets\test.jsonl out\sets\test.labels.jsonl
.venv\Scripts\python.exe -X utf8 rule_task.py check out\sets\test.jsonl out\sets\test.labels.jsonl

# 학습 → 시험 세트 평가 (GPU 하나에 줄 세워 — 이름은 <크기>_<방식>)
cd ..\..
pwsh experiments\PixelRule\Run-Chain.ps1 -Gpu 1 -Runs "xs_video,s_video"
pwsh experiments\PixelRule\Run-Chain.ps1 -Gpu 0 -Runs "xs_direct,s_direct"
```

`Run-Chain.ps1` 은 실행마다 `train.py train` → `train.py eval`(시험 세트 + 앱 규칙의 판정)을 부르고 로그를 `out\runs\<이름>\train.log` · `eval.log` 에 쓴다.
끊기면 같은 명령으로 다시 돌린다 — 끝난 것은 건너뛰고 하다 만 학습은 `ckpt.pt`(1000 걸음마다)에서 잇는다.

학습 기본값은 논문 저장소의 Count Then Paint 설정이다: 배치 256 · 4만 걸음 · 2만 걸음부터 학습률을 0 까지 줄임 · 걸음이 바꾸는 화소에 손실 가중 30 ·
한 장씩 쓰기의 입력에 잡음 0.03 · EMA 0.999 · 평가 때 오일러 10걸음.

**배치 256 은 16 GB GPU 에 그대로는 안 들어간다** — 한 걸음의 배치를 조각으로 나눠 기울기를 모은다(`--accum` — 한 걸음에 보는 쌍 수는 그대로, 두 방식에 같은 값).
넘치면 오류가 아니라 공유 메모리로 흘러 한 걸음이 수십 초가 된다(S 배치 128: 17 GiB · 한 걸음 33초). 실측(2026-12-10 데스크탑, RTX 5060 Ti 한 장, 모델만):

| 크기 | 한 조각 | GPU 메모리 | 한 걸음(256쌍) | 4만 걸음 |
|---|---|---|---|---|
| XS 7.6M | 256쌍 × 1 | 11.7 GiB | 0.47초 | 약 5.2시간 |
| XS 7.6M | 128쌍 × 2 (`Run-Chain` 이 쓰는 값) | 6.4 GiB | 0.50초 (실제 학습 — 데이터 만들기 포함) | 약 5.6시간 |
| S 33M | 64쌍 × 4 (`Run-Chain` 이 쓰는 값) | 8.8 GiB | 1.57초 | 약 17.5시간 |
| S 33M | 256쌍 × 1 + 논문 저장소의 활성값 체크포인트(`CKPT_ACT`) | 6.3 GiB | 1.96초 | 약 22시간 |

**학습은 GPU 를 몇 시간~하루 쓴다** — Ollama 등 다른 GPU 작업이 도는 동안엔 돌리지 않는다(GPU 메모리를 나눠 쓰면 양쪽 다 크게 느려진다).

| 파일 | 내용 |
|---|---|
| `rule_task.py` | 장면 만들기 · 규칙 사본(`judge`) · 그리기 · 채점 · `show` / `stats` / `dump` / `check` |
| `train.py` | 학습(`train`) · 시험 세트 평가(`eval`) — 논문 저장소의 학습기는 과제가 고정 목록이고 Windows 에서 돌지 않아 그 학습 식을 옮겨 새로 썼다 |
| `Run-Chain.ps1` | 학습 → 시험 세트 평가를 GPU 하나에 줄 세워 돌린다 |
| `../TrackerCheck/PixelRuleLabel.cs` | `TrackerCheck pixelrule` — 장면에 앱의 `IncidentDetector` 판정을 붙인다 |
| `upstream/` · `out/` · `.venv/` | 논문 저장소 사본 · 산출물 · 가상 환경 (git 이 보지 않는다) |

## 결과

아직 없다 — 2026-12-10 도구·시험 세트·채점기까지 만들고 확인했다(위). 학습은 GPU 가 비는 때에 돌린다.

## 한계 · 다음

- 도식 그림이다 — 실제 화소가 아니다. 멈춤은 잔상이라는 약속된 표시로 주어진다
- 5초 지속 · '이미 선언한 것은 정체로 풀지 않는다' 같은 시간 조건은 뺐다
- 다음 후보: test4·test5 의 실제 구역·검출을 같은 그림으로 그려 규칙과 같은 답을 내는지(192px 캔버스엔 먼 차가 너무 작아 구역 둘레를 키워 그려야 한다) ·
  VlmCheck 의 시간순 세 칸 그림으로 멈춤을 그림에서 읽기(로컬 VLM 이 못 읽던 과제 — 라벨은 추적기가 준다)
