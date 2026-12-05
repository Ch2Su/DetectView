"""로컬 VLM(Ollama)으로 유고 후보를 확인한다 — 모델 설정 × 장면 × 입력 방식(A·B·C).

입력: make_cases.py 가 만든 out/cases/<id>/ 의 그림
  A = 화면 전체(후보 빨간 박스) · B = A + 후보 주변 확대 · C = B + 2초 전·뒤 화면
출력: out/results/<설정>.jsonl (한 줄에 한 번 호출 — 응답 원문·파싱한 JSON·시간), out/results/<설정>.meta.json (모델 올리는 시간·VRAM),
끝나면 report.py 가 out/results/report.html(장면마다 그림·답 원문·정답 — 화면에도 호출마다 단서·설명을 찍는다)
이미 성공한 (장면, 입력) 은 건너뛴다(다시 돌리면 이어서).

Ollama 서버가 떠 있으면 그것을 쓰고, 없으면 `ollama serve` 를 띄웠다가 끝에 끈다 — 모델 폴더는 Ollama 설정(OLLAMA_MODELS, 없으면 기본 폴더)을 따른다.
설정마다 끝나면 그 모델을 메모리에서 내린다(keep_alive 0).

    uv run --no-project --python 3.12 experiments/VlmCheck/run_vlm.py [설정 이름...]
"""
import argparse
import base64
import json
import os
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
API = "http://127.0.0.1:11434"
OLLAMA = Path(os.environ.get("LOCALAPPDATA", "")) / "Programs/Ollama/ollama.exe"

CONFIGS = [  # 빠른 것부터 — 생각 모드는 가장 느려 맨 끝
    {"name": "qwen3.5-2b", "model": "qwen3.5:2b", "think": False},
    {"name": "qwen3.5-4b", "model": "qwen3.5:4b", "think": False},
    {"name": "gemma3-4b", "model": "gemma3:4b", "think": None},
    {"name": "qwen3-vl-8b", "model": "qwen3-vl:8b-instruct", "think": None},
    # 생각 모드는 한 번에 1~2분, 생각만 1만 6천 자 넘게 써서 4096 토큰 안에 답을 못 냈다(11-07 시험) — B 만, 한도 8192
    {"name": "qwen3.5-4b-think", "model": "qwen3.5:4b", "think": True, "variants": ["B"], "num_predict": 8192},
]
PROBES = [  # 1차 결과 뒤 확인(11-07): Qwen 이 박스 안 차를 '없음'이라 했다 — 물체 종류를 맨 먼저 고르게 한 JSON 순서 탓인지,
    # 화면 전체를 같이 준 탓인지. 설명을 맨 앞에 쓰게(desc_first) 하고, 키운 그림만 주는 D 를 더한다. --probe 로 돈다
    {"name": "qwen3.5-4b-descfirst", "model": "qwen3.5:4b", "think": False, "desc_first": True, "variants": ["B", "D"]},
    {"name": "gemma3-4b-descfirst", "model": "gemma3:4b", "think": None, "desc_first": True, "variants": ["B", "D"]},
]
ROUND2 = [  # 2차(11-07): 확인에서 가장 나았던 '설명 먼저 + 키운 그림만(D)' 을 네 모델 모두에, 장면 30개. --round2 로 돈다
    {"name": "r2-qwen3.5-2b", "model": "qwen3.5:2b", "think": False, "desc_first": True, "variants": ["D"]},
    {"name": "r2-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "desc_first": True, "variants": ["D"]},
    # 검출기 라벨을 믿는 문제(T2 — 'bus' 라벨이면 버스라고 함): 라벨·신뢰도를 알려 주지 않으면 어떤가
    {"name": "r2-qwen3.5-4b-nolabel", "model": "qwen3.5:4b", "think": False, "desc_first": True, "variants": ["D"], "no_label": True},
    {"name": "r2-gemma3-4b", "model": "gemma3:4b", "think": None, "desc_first": True, "variants": ["D"]},
    {"name": "r2-qwen3-vl-8b", "model": "qwen3-vl:8b-instruct", "think": None, "desc_first": True, "variants": ["D"]},
]
ROUND3 = [  # 3차(11-07): 그림으로는 멈춤을 못 가른다(2차) — 멈춤·차로는 추적기 사실로 글에 주고 '왜 멈췄나'만 묻는다. --round3
    # 장면은 cases.json 의 round3 중 멈춘 지 3초 이상인 것. D3 = 키운 그림(박스의 3배), D2 = 좁게(2배 — 옆의 사고에 덜 끌리는지)
    {"name": "r3-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r3": True, "variants": ["D3", "D2"]},
    {"name": "r3-qwen3.5-2b", "model": "qwen3.5:2b", "think": False, "r3": True, "variants": ["D3"]},
    {"name": "r3-gemma3-4b", "model": "gemma3:4b", "think": None, "r3": True, "variants": ["D3"]},
    {"name": "r3-qwen3-vl-8b", "model": "qwen3-vl:8b-instruct", "think": None, "r3": True, "variants": ["D3"]},
]
ROUND4 = [  # 4차(11-07): 판정을 묻지 않고 관찰만 묻는다 — 판정은 decide() 규칙이(돌리기 전에 정함). 장면은 3차와 같은 20개. --round4
    # 3차에서 VLM 이 질문의 예시 문구를 근거로 베꼈다 — 예시 문구·검출 라벨·추적기 사실을 모두 뺐다
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen3.5-2b", "model": "qwen3.5:2b", "think": False, "r4": True, "variants": ["D2"]},
    {"name": "r4-gemma3-4b", "model": "gemma3:4b", "think": None, "r4": True, "variants": ["D2"]},
    {"name": "r4-qwen3-vl-8b", "model": "qwen3-vl:8b-instruct", "think": None, "r4": True, "variants": ["D2"]},
]
QUANT = [  # 양자화·크기 비교(11-08 — 사용자: 양자화 모델이 쓸 만한가): 4차 질문·장면 그대로, 같은 4B 를 4비트(지금 앱)·8비트로,
    # 같은 4비트로 9B. 그림 읽는 부분(projector)은 셋 다 BF16 — 언어 부분만 다르다. 기준(4B 4비트)도 같은 폴더에서 다시 돌려
    # 4차와 같은 답이 나오는지(재현)부터 본다. --quant
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen3.5-4b-q8", "model": "qwen3.5:4b-q8_0", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen3.5-9b", "model": "qwen3.5:9b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    # MoE(11-08 — 사용자: Strata 엔진으로 써 보면?): Strata 가 그림용으로 돌리는 Qwen3.6-35B-A3B 와 같은 계열을 Ollama 로.
    # 35B 중 토큰마다 3B 만 쓴다 — 23 GB 라 GPU(8 GB)엔 일부만 올라간다
    {"name": "r4-qwen3.6-35b-a3b", "model": "qwen3.6:35b-a3b", "think": False, "r4": True, "variants": ["D2", "D3"]},
]
DESK16 = [  # 16 GB 데스크탑 후보(11-22 — 사용자: 16 GB 에서 쓸 만한 VLM 을 재 보기): 4차 질문·장면 그대로. 기준(4B 4비트 — 지금 앱)도
    # 이 PC(RTX 5060 Ti 16 GB)에서 다시 돌려 노트북의 결과 8 과 같은 답이 나오는지부터 본다. 9B 는 노트북에선 0.8 GiB 가 CPU 로 넘쳤다.
    # Gemma 4 는 새 계열(앞 세대 gemma3:4b 는 '정상' 쏠림·'모름' 남발)이고 생각 모드를 받는 모델이라 think False 를 보낸다.
    # 26B 는 25.2B 중 3.8B 만 쓰는 MoE 의 QAT 판(16 GB) — 이 GPU 에도 다 안 들어갈 수 있다. --desk16
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen3.5-9b", "model": "qwen3.5:9b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-gemma4-12b", "model": "gemma4:12b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-gemma4-26b-a4b", "model": "gemma4:26b-a4b-it-qat", "think": False, "r4": True, "variants": ["D2", "D3"]},
]
FACT = [  # 결과 14(11-26 — Gemini 조언 '추적기 사실을 프롬프트에 고정' 확인): 지금 앱 모델로, 4차 질문에 추적기의 '멈춤' 사실 한 줄만 더한다.
    # 판정은 여전히 묻지 않는다(3차는 판정을 물어 근거를 지어냈다) — 설명이 멈춘 차를 "주행 중"이라 하지 않게 되는지, 단서 답이 흔들리는지 본다.
    # 기준(4차 그대로)도 같은 폴더에서 다시 돌린다 — 같은 PC·같은 날의 답과 견준다. --fact
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4f-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "fact": True, "variants": ["D2", "D3"]},
    {"name": "r4n-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "nomove": True, "variants": ["D2", "D3"]},   # 사실은 안 주고 설명에 움직임을 쓰지 말라고만
]
CAND = [  # 결과 15(11-26 — 사용자: "셋 다 받아서 재 보기"): 결과 14 ⑥ 의 안 재 본 후보 셋을 4차 질문·장면 그대로. 기준(4B — 지금 앱)도 같은 폴더에서 다시.
    # MiniCPM-V 4.5(Qwen3-8B + SigLIP2)·Gemma 4 E4B 는 생각 모드를 받는 모델이라 think False, Ministral 3 는 생각 모드가 없어 think 를 보내지 않는다. --cand
    # MiniCPM-V 4.5 는 우리 옵션(temperature 0) 그대로면 설명이 같은 문장을 되풀이하다 출력 한도에 걸린다(시험 실행 4/4) — Ollama 판에 반복 억제 값이
    # 없다(서버 기록 repeat_penalty 1.000 · presence_penalty 0 — qwen3.5 는 모델 기본값에 presence_penalty 1.5 가 있다). 모델 코드의 기본값
    # (modeling_minicpmv.py — 샘플링 repetition_penalty 1.03 · 빔 탐색 1.2) 중 작은 쪽 1.03 을 준 판(-rp)을 따로 둔다(1.03~1.2 모두 되풀이가 풀림을 세 장면으로 확인).
    # 1.03 으로도 40번 중 13번이 되풀이로 깨져 큰 쪽 1.2 도 돌렸다(-rp12)
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-minicpm-v4.5-8b", "model": "minicpm-v4.5:8b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-minicpm-v4.5-8b-rp", "model": "minicpm-v4.5:8b", "think": False, "r4": True, "variants": ["D2", "D3"], "options": {"repeat_penalty": 1.03}},
    {"name": "r4-minicpm-v4.5-8b-rp12", "model": "minicpm-v4.5:8b", "think": False, "r4": True, "variants": ["D2", "D3"], "options": {"repeat_penalty": 1.2}},
    {"name": "r4-ministral-3-8b", "model": "ministral-3:8b", "think": None, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-gemma4-e4b", "model": "gemma4:e4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
]
SEQ = [  # 결과 15: 시간순 그림 — 같은 자리를 키운 그림 셋(3초 전 · 1.5초 전 · 지금)을 한 장으로 이어 붙이거나(S3) 석 장으로(M3) 주고,
    # 4차 질문에 '자리를 옮겼나'(box_vehicle_moved) 한 항목을 더한다(SYSTEM4_SEQ). 장면은 make_seq.py 가 움직임을 잰 차량 후보 —
    # 멈춘 차(4차 장면)와 움직인 차(4차에서 빠진 C1~C8 등)를 함께 줘야 그림을 견줘 답하는지 늘 '멈춤'이라 하는지 가른다. --seq
    {"name": "r4s-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "seq": True, "variants": ["S3", "M3"]},
    {"name": "r4s-minicpm-v4.5-8b-rp", "model": "minicpm-v4.5:8b", "think": False, "r4": True, "seq": True, "variants": ["S3", "M3"],
     "options": {"repeat_penalty": 1.03}},   # 반복 억제 없이는 되풀이로 깨진다(CAND 의 설명) — 억제 값을 준 판만 돈다
    {"name": "r4s-minicpm-v4.5-8b-rp12", "model": "minicpm-v4.5:8b", "think": False, "r4": True, "seq": True, "variants": ["S3", "M3"],
     "options": {"repeat_penalty": 1.2}},
    {"name": "r4s-ministral-3-8b", "model": "ministral-3:8b", "think": None, "r4": True, "seq": True, "variants": ["S3", "M3"]},
    {"name": "r4s-gemma4-e4b", "model": "gemma4:e4b", "think": False, "r4": True, "seq": True, "variants": ["S3", "M3"]},
]
QWEN4 = [  # 결과 16(12-05 — 사용자: "Qwen4-35B-A3B 나왔는데 vlm 모델로 테스트 해 보면?" → "받아서 재보기"): 4차 질문·장면 그대로.
    # 기준(4B — 지금 앱)과 같은 크기의 앞 세대 qwen3.6:35b-a3b(노트북 결과 9 — 이 PC 엔 사용자가 11-29 받아 둠)도 같은 폴더에서 다시 돌려
    # 같은 PC 에서 세대 차이(3.6 → 4)를 가른다. 이 PC 는 이제 RTX 5060 Ti 두 장(32 GB) — Ollama 가 큰 모델을 두 장에 나눠 올린다
    # (qwen4 Q4_K_M 37 GB 는 그래도 일부가 RAM). qwen4 는 생각 정도(xhigh·high 기본·low·off)를 받는 모델이라 think False. --qwen4
    {"name": "r4-qwen3.5-4b", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen3.6-35b-a3b", "model": "qwen3.6:35b-a3b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    {"name": "r4-qwen4-35b-a3b", "model": "qwen4:35b-a3b", "think": False, "r4": True, "variants": ["D2", "D3"]},
    # 결과 16 ③: 앱이 VLM 을 앱과 다른 GPU 에 올리게(main_gpu) 고치며 — 같은 4B 를 GPU 1 에 올려도 답이 GPU 0 때와 글자까지 같은지
    {"name": "r4-qwen3.5-4b-gpu1", "model": "qwen3.5:4b", "think": False, "r4": True, "variants": ["D2", "D3"], "options": {"main_gpu": 1}},
]
STRATA ="http://127.0.0.1:8080"   # Strata 엔진(OpenAI 호환) — 사용자가 E:\Strata 에 설치, `strata launch` 로 띄운다
STRATA_POOL = [  # Strata(11-08 — 사용자 요청): Qwen3.6-35B-A3B(Unsloth UD-Q4_K_XL, 그림 읽는 부분은 24 GB 미만 카드면 CPU).
    # JSON 형식을 생성 중에 강제하지 않는다 — 질문(system) 끝에 영어 지시문과 스키마를 붙이고 답을 검사한다
    # (E:\Strata\control\serve\structured.py — prompt_and_validate). 그래서 Ollama 판과 '같은 질문'은 아니다. --strata
    {"name": "r4-strata-qwen3.6-35b-a3b", "model": "qwen3.6-35b-a3b", "think": False, "r4": True, "variants": ["D2", "D3"],
     "api": "openai", "base": STRATA},
]
CLAUDE_POOL = [  # Claude API(11-08 — 사용자 요청): 같은 4차 질문·그림을 강한 모델에 — 로컬 VLM 의 한계가 모델 능력 탓인지 보는 상한선.
    # 형식은 output_config.format(json_schema)으로 생성 중에 강제된다. Opus 5.5 는 temperature 를 못 정하고 생각을 끌 수 없다 — effort low.
    # 실제 CCTV 크롭이 Anthropic 으로 나간다(사용자 승인). 키는 사용자 환경 변수 ANTHROPIC_API_KEY. --claude
    {"name": "r4-claude-opus-5-5", "model": "claude-opus-5-5", "think": None, "r4": True, "variants": ["D2", "D3"],
     "api": "anthropic", "effort": "low"},
]
PRICE_PER_MTOK = {"claude-opus-5-5": (4.0, 20.0), "claude-sonnet-5-5": (2.0, 10.0), "claude-haiku-5-5": (0.10, 0.50)}   # 입력·출력 달러(11-08)
DECIDE_POOL = [  # Kanana 판정 모델(11-08 — 사용자 요청): kakaocorp/kanana-2-v-decide-3b-2611. 글을 만들지 않고 질문마다 답 후보의 확률을 낸다.
    # Ollama 로 못 돌린다 — run_decide.py 가 모델이 주는 파이썬 코드(trust_remote_code)를 transformers 로 직접 부른다(E:\Kanana 가상 환경).
    # BF16 7.33 GB 라 앱·바탕화면과 함께 8 GB GPU 에 들어가지 않아 언어 부분만 8비트(bitsandbytes LLM.int8 — 그림 읽는 부분은 BF16)로 올린다.
    # 8비트로 확률이 얼마나 바뀌는지는 같은 장면을 BF16 그대로 돌려 본다(결과는 round4_decide_ref — GPU 가 비어 있을 때만 들어간다,
    # 아니면 CPU 판으로 몇 장면만)
    {"name": "r4-kanana-decide-3b", "model": "kanana-2-v-decide-3b-2611", "think": None, "r4": True, "variants": ["D2", "D3"],
     "api": "decide", "quant": "int8", "device": "cuda"},
    {"name": "r4-kanana-decide-3b-bf16", "model": "kanana-2-v-decide-3b-2611", "think": None, "r4": True, "variants": ["D2", "D3"],
     "api": "decide", "quant": "bf16", "device": "cuda"},
    {"name": "r4-kanana-decide-3b-bf16cpu", "model": "kanana-2-v-decide-3b-2611", "think": None, "r4": True, "variants": ["D3"],
     "api": "decide", "quant": "bf16", "device": "cpu"},
]
MIRAGE_POOL = [  # Mirage(11-09 — 사용자 요청): Cactus Compute 의 22 MB 비전 모델(51.3M · 2비트, Apache-2.0, CPU). run_mirage.py 가 그림마다 두 번 부른다 —
    # describe(장면·물체 이름·상자·관계)와 form(항목 이름 + 고를 답 — 질문 글은 엔진이 무시한다). 사용자가 E:\Cactus 에 설치(외부 코드라 자동 모드가 막았다)
    {"name": "r4-mirage-form", "model": "mirage (cactus 4.1.0)", "think": None, "r4": True, "variants": ["D2", "D3"], "api": "mirage", "mode": "form"},
    {"name": "r4-mirage-describe", "model": "mirage (cactus 4.1.0)", "think": None, "r4": True, "variants": ["D2", "D3"], "api": "mirage", "mode": "describe"},
]
OPTIONS ={"temperature": 0, "seed": 7, "num_ctx": 8192}   # 올릴 때도 같은 값 — 다르면 첫 호출에서 모델을 다시 올린다
VARIANTS = {"A": ["full"], "B": ["full", "crop"], "C": ["full", "crop", "prev", "next"], "D": ["crop"], "D3": ["crop"], "D2": ["crop2"],
            "S3": ["seq"], "M3": ["seq1", "seq2", "seq3"]}   # 결과 15 — 시간순 그림을 한 장으로 이어 붙임 · 석 장으로

ENUMS = {
    "object_type": ["car", "truck", "bus", "motorcycle", "bicycle", "person", "emergency_vehicle", "tow_truck", "work_vehicle", "none", "unknown"],
    "object_state": ["stopped", "moving", "unknown"],
    "location": ["travel_lane", "shoulder", "median_side", "intersection", "sidewalk_or_plaza", "parking", "unknown"],
    "people_on_road": ["none", "few", "many", "unknown"],
    "emergency_vehicles": ["yes", "no", "unknown"],
    "cones_or_signs": ["yes", "no", "unknown"],
    "damage_visible": ["yes", "no", "unknown"],
    "smoke_or_fire": ["yes", "no", "unknown"],
    "congestion": ["none", "light", "heavy", "unknown"],
    "verdict": ["incident", "normal", "detection_error", "cannot_judge"],
}
def make_schema(desc_first=False):
    """Ollama 는 JSON 을 properties 순서대로 쓰게 한다 — desc_first 면 설명을 먼저 쓰고 나서 고른다."""
    props = {k: {"type": "string", "enum": v} for k, v in ENUMS.items()}
    desc = {"description_ko": {"type": "string"}}
    props = {**desc, **props} if desc_first else {**props, **desc}
    return {"type": "object", "properties": props, "required": list(props)}

SYSTEM = """너는 도로 CCTV 관제 보조다. 유고(돌발상황) 감지 규칙이 고른 '후보'를 확인한다.
첫 그림은 CCTV 화면 전체이고 빨간 박스가 후보다. 그림이 더 있으면 다음은 후보 주변을 키운 것, 그다음은 2초 전과 2초 뒤 화면이다(같은 자리에 빨간 박스).
보이는 것만 답하고, 확실하지 않은 항목은 unknown 을 고른다. 화면에 겹친 글자(지명·안내 문구)는 카메라가 덧씌운 것이니 판단 근거로 쓰지 않는다.
항목 뜻:
- object_type: 빨간 박스 안 물체. emergency_vehicle = 소방차·구급차·경찰차, tow_truck = 견인차, work_vehicle = 도로 작업·안전 차량, none = 차량·사람이 없음
- object_state: 박스 안 물체가 멈춰 있는지(그림이 한 장이면 대개 unknown)
- location: 박스 안 물체가 있는 곳
- people_on_road: 차로·갓길 위에 차 밖으로 나온 사람(few = 1~3명, many = 4명 이상)
- emergency_vehicles · cones_or_signs · damage_visible · smoke_or_fire · congestion: 화면 전체에 대해
verdict:
- incident: 박스 안 물체가 사고·고장·사고 처리 현장의 일부다(멈춘 사고·고장 차량, 그 현장에 출동한 소방·구급·경찰·견인·작업 차량, 차로 위 사람)
- normal: 박스 안 물체가 정상 상황이다(달리는 중, 신호 대기, 정상 주차, 평범한 정체, 보행)
- detection_error: 박스 안에 차량·사람이 없다(나무·건물·표지판·글자·그림자·빈 도로)
- cannot_judge: 화면이 검거나 심하게 흔들리거나 흐려 판단할 수 없다
description_ko 는 박스 안 물체와 주변 상황을 한국어 한두 문장으로 쓴다."""
# 확인(PROBES)용: 그림 구성이 입력 방식마다 달라(D 는 키운 그림 한 장) 첫 문단만 일반화했다 — 나머지는 SYSTEM 과 같다
SYSTEM_PROBE = SYSTEM.replace(
    "첫 그림은 CCTV 화면 전체이고 빨간 박스가 후보다. 그림이 더 있으면 다음은 후보 주변을 키운 것, 그다음은 2초 전과 2초 뒤 화면이다(같은 자리에 빨간 박스).",
    "그림은 사용자 글에 적힌 순서다(CCTV 화면 전체·후보 주변을 키운 그림·2초 전과 뒤 화면 중 일부). 모든 그림에서 빨간 박스가 후보다.")
assert SYSTEM_PROBE != SYSTEM

IMAGE_TEXT = {"full": "CCTV 화면 전체(빨간 박스 = 후보)", "crop": "후보 주변을 키운 그림", "crop2": "후보 주변을 키운 그림",
              "prev": "2초 전 화면", "next": "2초 뒤 화면",
              "seq": "같은 자리를 키운 그림 세 장을 왼쪽부터 3초 전 · 1.5초 전 · 지금 순서로 이어 붙인 것",
              "seq1": "3초 전", "seq2": "1.5초 전", "seq3": "지금"}

# ── 3차: 추적기 사실을 주고 '왜 멈췄나'만 묻는다. 판정 이름도 바꿨다(2차에서 detection_error 를 '아무 일 없음' 뜻으로 썼다)
ENUMS3 = {
    "object_type": ENUMS["object_type"],
    "emergency_vehicles": ["yes", "no", "unknown"],
    "people_on_road": ["none", "few", "many", "unknown"],
    "damage_visible": ["yes", "no", "unknown"],
    "queue_or_signal": ["yes", "no", "unknown"],
    "parking_area": ["yes", "no", "unknown"],
    "verdict": ["accident_or_breakdown", "normal_stop", "not_vehicle", "unusable_image"],
}


def make_schema3():
    props = {"description_ko": {"type": "string"}, "cause_evidence": {"type": "string"},
             **{k: {"type": "string", "enum": v} for k, v in ENUMS3.items()}}
    return {"type": "object", "properties": props, "required": list(props)}


SYSTEM3 = """너는 도로 CCTV 관제 보조다. 유고 감지 규칙이 '차로 구역 안에서 몇 초째 멈춰 있는 차량'을 후보로 골랐다.
멈춤과 위치는 추적기가 이미 확인했으니 다시 따지지 않는다. 네 일은 그림에서 '왜 멈췄는지'를 찾는 것이다.
그림은 후보 주변을 키운 것이고 빨간 박스가 후보다. 보이는 것만 쓰고, 확실하지 않으면 unknown 을 고른다. 화면에 겹친 글자(지명·안내 문구)는 근거로 쓰지 않는다.
verdict:
- accident_or_breakdown: 박스 안 차량이 사고·고장으로 멈췄거나 그 현장 처리의 일부다(손상·비상등·차 밖의 사람·삼각대, 현장에 출동한 소방·구급·경찰·견인·작업 차량)
- normal_stop: 정상적인 정차다(신호 대기 줄, 차들이 줄지어 선 정체, 주차장·길가 주차, 정류장·요금소)
- not_vehicle: 박스 안에 차량이 없다(나무·건물·표지판·글자·그림자·빈 도로)
- unusable_image: 화면이 검거나 심하게 흔들리거나 흐려 볼 수 없다
cause_evidence 에는 판정 근거가 된 '보이는 단서'를 짧게 쓴다(예: '소방차와 구조대원', '앞뒤로 줄지어 선 차들과 정지선').
description_ko 는 박스 안 차량과 주변을 한국어 한두 문장으로 쓴다."""

# ── 4차: 관찰만 묻는다(예·아니오·모름). 판정은 decide() 가 단서로 — 규칙은 돌리기 전에 정했다
YN = ["yes", "no", "unknown"]
ENUMS4 = {
    "image_usable": YN, "vehicle_in_box": YN, "vehicle_type": ENUMS["object_type"],
    "emergency_vehicle_near": YN, "flashing_lights": YN, "people_on_road": YN, "visible_damage": YN,
    "door_or_trunk_open": YN, "cones_or_triangle": YN,
    "vehicles_stopped_ahead": YN, "signal_or_stop_line": YN, "parking_area": YN,
}


def make_schema4():
    props = {"description_ko": {"type": "string"}, **{k: {"type": "string", "enum": v} for k, v in ENUMS4.items()}}
    return {"type": "object", "properties": props, "required": list(props)}


SYSTEM4 = """너는 도로 CCTV 화면을 보고 사실만 적는 관찰자다. 그림은 CCTV 화면의 일부를 키운 것이고 빨간 박스가 확인할 대상이다.
판단하거나 추측하지 말고 그림에 보이는 것만 답한다. 보이지 않거나 확실하지 않으면 unknown 을 고른다. 화면에 겹친 글자는 무시한다.
항목:
- image_usable: 그림이 대상을 알아볼 만큼 선명한가(검은 화면·심한 흔들림·심한 흐림이면 no)
- vehicle_in_box: 빨간 박스 안에 차량이 있는가
- vehicle_type: 박스 안 차량의 종류(차량이 없으면 none)
- emergency_vehicle_near: 박스 안이나 그 주변에 소방차·구급차·경찰차·견인차가 보이는가
- flashing_lights: 경광등이나 비상등을 켠 차량이 보이는가
- people_on_road: 차로 위(보도·횡단보도는 빼고)에 차 밖으로 나와 서 있거나 걷는 사람이 보이는가
- visible_damage: 박스 안 차량에 찌그러지거나 부서진 곳이 보이거나, 도로에 파편이 보이는가
- door_or_trunk_open: 박스 안 차량의 문·트렁크·보닛이 열려 있는가
- cones_or_triangle: 라바콘이나 삼각대가 도로에 놓여 있는가
- vehicles_stopped_ahead: 박스 안 차량 바로 앞(같은 차로)에 다른 차량이 바짝 붙어 줄지어 있는가
- signal_or_stop_line: 신호등·정지선·횡단보도가 박스 안 차량 가까이 보이는가
- parking_area: 박스 안 차량이 주차장이나 주차 칸 안에 있는가
description_ko 는 보이는 것을 한국어 한두 문장으로 쓴다."""

# 결과 14: 설명에서 움직임을 빼라는 두 문장만 더한 것(돌리기 전에 정한 글). 그림 한 장으로는 멈춤·주행을 못 가르는데도 설명이 멈춘 차를 "주행 중"이라 쓴다 —
# '멈췄다'는 사실을 주면(FACT 의 fact) 줄을 지어내는 쪽으로 쏠려서, 사실은 주지 않고 쓰지 말라고만 한다
SYSTEM4_NOMOVE = SYSTEM4 + "\n그림 한 장으로는 차량이 달리는 중인지 멈춰 있는지 알 수 없다. description_ko 에 차량의 움직임(주행 중·정차·지나감 등)은 쓰지 않는다."

# ── 결과 15: 시간순 그림(11-26). 4차 질문에서 그림을 설명하는 문장과 설명 지시만 바꾸고 항목 하나(box_vehicle_moved)를 맨 앞에 더한다 — 돌리기 전에 정한 글.
#    그림은 같은 자리(박스의 3배)를 SEQ_OFFSETS 초 전·지금에 키운 것(make_seq.py). 4차 장면이 멈춘 지 3초 이상이라 3초 전부터 —
#    4초 전이면 test4 신호 대기 줄(N1·R2 — 멈춘 지 3.5초)이 아직 서기 전이다. 추적기의 '멈춤' 사실은 주지 않는다(결과 14 ④)
SEQ_OFFSETS = (-3.0, -1.5, 0.0)
SYSTEM4_SEQ = SYSTEM4.replace(
    "그림은 CCTV 화면의 일부를 키운 것이고 빨간 박스가 확인할 대상이다.",
    "그림은 CCTV 화면의 같은 자리를 키운 것 세 장이고 시간순이다 — 3초 전 · 1.5초 전 · 지금(한 장으로 이어 붙였으면 왼쪽부터). "
    "빨간 박스는 '지금' 그림에서 확인할 대상의 자리이고 세 장 모두 같은 자리에 그려져 있다.").replace(
    "항목:\n",
    "항목('지금' 그림을 보고 답한다 — box_vehicle_moved 만 세 장을 견준다):\n"
    "- box_vehicle_moved: '지금' 박스 안에 있는 차량이 세 그림 사이에 자리를 옮겼는가"
    "(앞의 두 그림에서 그 차량이 다른 자리에 있거나 보이지 않으면 yes, 세 그림 모두 박스 안 같은 자리에 있으면 no)\n").replace(
    "description_ko 는 보이는 것을 한국어 한두 문장으로 쓴다.",
    "description_ko 는 보이는 것을 한국어 한두 문장으로 쓴다. 박스 안 차량이 세 그림에서 같은 자리에 있는지 자리를 옮겼는지도 쓴다.")
assert SYSTEM4_SEQ.count("box_vehicle_moved") == 2 and "세 장이고 시간순" in SYSTEM4_SEQ and "자리를 옮겼는지도 쓴다" in SYSTEM4_SEQ
ENUMS4_SEQ = {"box_vehicle_moved": YN, **ENUMS4}   # 설명 다음, 다른 항목보다 먼저 답한다


def make_schema4_seq():
    props = {"description_ko": {"type": "string"}, **{k: {"type": "string", "enum": v} for k, v in ENUMS4_SEQ.items()}}
    return {"type": "object", "properties": props, "required": list(props)}


INCIDENT_CUES = ("emergency_vehicle_near", "flashing_lights", "people_on_road", "visible_damage", "door_or_trunk_open")
NORMAL_CUES = ("vehicles_stopped_ahead", "signal_or_stop_line", "parking_area")


def decide(p):
    """4차 판정 규칙(돌리기 전에 정함): 화면 불량 → 차량 아님 → 사고 단서가 하나라도 → 정상 맥락 → 아무 단서도 없으면
    규칙(차로에 멈춘 차)의 후보를 그대로 둔다(사고·고장). 라바콘·삼각대는 표시용 — 주차장 옆 라바콘 같은 정상 장면이 있어 판정엔 안 쓴다"""
    if p["image_usable"] == "no":
        return "unusable_image"
    if p["vehicle_in_box"] == "no":
        return "not_vehicle"
    if any(p[k] == "yes" for k in INCIDENT_CUES):
        return "accident_or_breakdown"
    if any(p[k] == "yes" for k in NORMAL_CUES):
        return "normal_stop"
    return "accident_or_breakdown"


# 항목 이름(화면 출력·report.py) — 4차 단서는 앱(VlmAnnotator.cs 의 CueTable)과 같은 이름
FIELD_KO = {
    "object_type": "물체 종류", "object_state": "상태", "location": "위치", "people_on_road": "차로 위 사람",
    "emergency_vehicles": "출동 차량", "cones_or_signs": "라바콘·표지", "damage_visible": "손상", "smoke_or_fire": "연기·불",
    "congestion": "정체", "queue_or_signal": "줄·신호", "parking_area": "주차 구역", "cause_evidence": "근거",
    "image_usable": "선명함", "vehicle_in_box": "박스 안 차량", "vehicle_type": "차종", "emergency_vehicle_near": "출동 차량",
    "flashing_lights": "경광등", "visible_damage": "손상", "door_or_trunk_open": "문·트렁크 열림", "cones_or_triangle": "라바콘·삼각대",
    "vehicles_stopped_ahead": "앞에 선 차", "signal_or_stop_line": "신호·정지선", "description_ko": "설명", "verdict": "판정",
    "box_vehicle_moved": "자리 옮김",
}


# ── Kanana 판정 모델(DECIDE_POOL): 4차 항목을 SYSTEM4 와 같은 글자로 묻는다 — 예/아니오 11개(noul) + 차종 고르기(choice).
#    더해서 3차의 판정(왜 멈췄나 — SYSTEM3 의 후보 글 그대로)을 고르기 질문 하나로 직접 묻는다(앱에 넣을 판정이 아니라 재 보기만).
#    상태(state)는 그림을 설명하는 글 한 줄 — 4차처럼 검출 라벨·추적기 사실은 주지 않는다(판정 질문의 글에만 '멈춰 있다'가 있다)
DECIDE_STATE = "그림은 도로 CCTV 화면의 일부를 키운 것이고 빨간 박스가 확인할 대상이다. 화면에 겹친 글자는 무시한다."
DECIDE_YES = 0.5   # 예/아니오 질문은 P(예) ≥ 이 값이면 yes, 아니면 no — 돌리기 전에 정함('모름'은 없다)
DECIDE_VERDICT_ASK = "추적기: 박스 안 차량은 차로 구역 안에서 몇 초째 거의 움직이지 않았다(멈춤·위치는 확인됨). 왜 멈췄는가"
VEHICLE_KO = {"car": "승용차", "truck": "트럭", "bus": "버스", "motorcycle": "오토바이", "bicycle": "자전거", "person": "사람",
              "emergency_vehicle": "소방차·구급차·경찰차", "tow_truck": "견인차", "work_vehicle": "작업 차량", "none": "차량 없음"}


# Mirage form — 4차 항목 이름 그대로, 고를 답은 '모름'을 뺀 값(엔진이 '답하지 않음'을 따로 넣는다 → unknown). 판정은 3차 후보 이름으로 하나 더
MIRAGE_FORM = {**{k: [x for x in v if x != "unknown"] for k, v in ENUMS4.items()},
               "why_stopped": ["accident_or_breakdown", "normal_stop", "not_vehicle", "unusable_image"]}


def decide_questions():
    """Kanana 판정 모델에 보내는 질문들 — 항목 설명은 SYSTEM4·SYSTEM3 에서 글자 그대로 떼어 온다(따로 쓰면 어긋난다)"""
    items = dict(re.findall(r"^- (\w+): (.+)$", SYSTEM4, flags=re.M))
    qs = {k: ({"type": "choice", "instructions": items[k], "criteria": VEHICLE_KO} if k == "vehicle_type"
              else {"type": "noul", "instructions": items[k]}) for k in ENUMS4}
    verdicts = dict(re.findall(r"^- (\w+): (.+)$", SYSTEM3.split("verdict:")[1].split("cause_evidence")[0], flags=re.M))
    qs["direct_verdict"] = {"type": "choice", "instructions": DECIDE_VERDICT_ASK, "criteria": verdicts}
    return qs


def cue_text(p):
    """4차 답 한 줄 — '예'라고 한 단서와, 판정을 가르는 '아니오'(선명하지 않음·박스에 차 없음)"""
    yes = [FIELD_KO[k] for k in (*INCIDENT_CUES, *NORMAL_CUES, "cones_or_triangle") if p.get(k) == "yes"]
    flags = [t for k, t in (("image_usable", "선명하지 않음"), ("vehicle_in_box", "박스에 차 없음")) if p.get(k) == "no"]
    moved = f"자리 옮김 {p['box_vehicle_moved']} · " if "box_vehicle_moved" in p else ""   # 결과 15(시간순 그림)
    return moved + "단서 " + ("·".join(yes) or "없음") + (f" ({', '.join(flags)})" if flags else "")


def question(cfg, info, variant):
    """한 번 호출의 질문 — system 글·사용자 글·보낼 그림(out/cases/<id>/ 의 이름)·스키마·검사할 허용 값.
    report.py 도 이걸로 장면마다 보낸 질문 원문을 보인다(따로 만들면 실제 질문과 어긋날 수 있다)"""
    imgs = VARIANTS[variant]
    if cfg.get("api") == "mirage":   # Mirage: 질문 글이 없다 — form 은 항목 이름 + 고를 답, describe 는 묻지 않고 기록을 받아 미리 정한 낱말 표로 단서를 뽑는다
        if cfg.get("mode") == "form":
            lines = [f"- {k}: {' / '.join(v)} (답하지 않음 '-' 은 unknown)" for k, v in MIRAGE_FORM.items()]
            system = "\n".join(["(Mirage form — 항목 이름이 곧 질문이다. 질문 글(description)은 엔진이 쓰지 않는다)", *lines])
        else:
            system = "(Mirage describe — 장면·물체 이름·속성·관계를 받아 run_mirage.cues_from_describe 의 낱말 표로 4차 항목을 채운다)"
        return {"system": system, "text": "(질문 글 없음 — 그림만)", "images": imgs, "schema": make_schema4(), "enums": ENUMS4, "texts": ("description_ko",)}
    if cfg.get("api") == "decide":   # 판정 모델: 상태 글 + 그림 + 질문 목록(질문마다 따로 한 번씩 본다) — 답 꼴은 4차와 같게 바꿔 둔다
        lines = [f"- {k} ({q['type']}): {q['instructions']}" + (f" — 후보: {' · '.join(q['criteria'])}" if q.get("criteria") else "")
                 for k, q in decide_questions().items()]
        system = "\n".join([f"(판정 모델 — 질문마다 답 후보의 확률. 예/아니오는 P(예) ≥ {DECIDE_YES} 면 yes)", "질문:", *lines])
        return {"system": system, "text": f"state: {DECIDE_STATE}", "images": imgs, "schema": make_schema4(), "enums": ENUMS4,
                "texts": ("description_ko",)}
    if cfg.get("r4"):
        ask = "보이는 것만 JSON 으로 답하라."
        if cfg.get("fact"):   # 결과 14: 멈춤만 사실로 준다 — 3차 문장에서 '차로 구역 안'·검출 라벨·'왜 멈췄는지'는 뺐다(돌리기 전에 정한 글)
            ask = f"추적기: 박스 안 차량은 {info['stopped_s']:.0f}초째 거의 움직이지 않았다(멈춤은 확인됨). " + ask
        system, schema, enums, texts = SYSTEM4_NOMOVE if cfg.get("nomove") else SYSTEM4, make_schema4(), ENUMS4, ("description_ko",)
        if cfg.get("seq"):   # 결과 15: 시간순 그림 — 그림 설명을 바꾸고 '자리를 옮겼나' 한 항목을 더한 질문
            system, schema, enums = SYSTEM4_SEQ, make_schema4_seq(), ENUMS4_SEQ
    elif cfg.get("r3"):
        ask = (f"추적기: 박스 안 차량은 {info['stopped_s']:.0f}초째 거의 움직이지 않았고 차로 구역 안에 있다(멈춤·위치는 확인됨). "
               f"검출기 라벨 '{info['label']}'(신뢰도 {info['score']:.2f}). 왜 멈췄는지 JSON 으로 답하라.")
        system, schema, enums, texts = SYSTEM3, make_schema3(), ENUMS3, ("description_ko", "cause_evidence")
    else:
        ask = ("빨간 박스 안 물체를 확인해 JSON 으로 답하라." if cfg.get("no_label") else
               f"검출기는 빨간 박스 안 물체를 '{info['label']}'(으)로 봤다(신뢰도 {info['score']:.2f}). 이 후보를 확인해 JSON 으로 답하라.")
        system = SYSTEM_PROBE if cfg.get("desc_first") else SYSTEM
        schema, enums, texts = make_schema(cfg.get("desc_first", False)), ENUMS, ("description_ko",)
    text = "\n".join([f"그림 {len(imgs)}장: " + " / ".join(f"{i + 1}) {IMAGE_TEXT[k]}" for i, k in enumerate(imgs)), ask])
    return {"system": system, "text": text, "images": imgs, "schema": schema, "enums": enums, "texts": texts}


def call(path, body=None, timeout=900, base=API):
    req = urllib.request.Request(base + path, data=None if body is None else json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"}, method="GET" if body is None else "POST")
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return json.loads(r.read().decode("utf-8"))


def server_up():
    try:
        call("/api/version", timeout=3)
        return True
    except Exception:
        return False


def gpu_mem_each():
    """GPU 마다 쓰는 메모리(MiB) — 12-05 데스크탑이 RTX 5060 Ti 두 장이 되며 Ollama 가 큰 모델을 두 장에 나눠 올린다"""
    try:
        out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"], capture_output=True, text=True)
        return [int(x) for x in out.stdout.strip().splitlines()]
    except Exception:
        return None


def gpu_mem_mib():
    # 모든 GPU 의 합 — 예전엔 첫 줄(첫 GPU)만 읽었다. GPU 가 하나인 PC 에선 같은 값
    each = gpu_mem_each()
    return sum(each) if each else None


def openai_body(cfg, q, images_b64):
    """OpenAI 호환 서버(Strata)에 보낼 같은 질문 — 그림은 data URL, 형식은 response_format json_schema, 생각 끄기는 chat_template_kwargs"""
    content = [{"type": "image_url", "image_url": {"url": "data:image/jpeg;base64," + b}} for b in images_b64]
    content.append({"type": "text", "text": q["text"]})
    return {"model": cfg["model"], "stream": False,
            "messages": [{"role": "system", "content": q["system"]}, {"role": "user", "content": content}],
            "response_format": {"type": "json_schema", "json_schema": {"name": "observation", "schema": q["schema"], "strict": True}},
            "temperature": OPTIONS["temperature"], "seed": OPTIONS["seed"], "max_tokens": cfg.get("num_predict", 768),
            "chat_template_kwargs": {"enable_thinking": bool(cfg["think"])}}


def anthropic_client():
    """공식 SDK 클라이언트. 키는 환경 변수 — 이 프로세스가 키를 넣기 전에 뜬 앱에서 왔으면 사용자 환경 변수(레지스트리)에서 읽는다.
    키 값은 어디에도 찍거나 저장하지 않는다"""
    import anthropic
    key = os.environ.get("ANTHROPIC_API_KEY")
    if not key and sys.platform == "win32":
        import winreg
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as k:
                key = winreg.QueryValueEx(k, "ANTHROPIC_API_KEY")[0]
        except OSError:
            key = None
    return anthropic.Anthropic(api_key=key) if key else anthropic.Anthropic()


def claude_call(client, cfg, q, images_b64):
    """같은 질문을 Claude 에 — 그림은 base64 블록(글보다 먼저), 형식은 output_config.format 의 json_schema(additionalProperties false 를 더함),
    생각은 Opus 5.5 가 늘 켜므로 effort 로만 줄인다. 거절되면 다른 모델이 잇는 fallbacks 'default' — 누가 답했는지는 기록에 남긴다"""
    content = [{"type": "image", "source": {"type": "base64", "media_type": "image/jpeg", "data": b}} for b in images_b64]
    content.append({"type": "text", "text": q["text"]})
    return client.beta.messages.create(
        model=cfg["model"], max_tokens=cfg.get("max_tokens", 4096), system=q["system"],
        messages=[{"role": "user", "content": content}],
        output_config={"format": {"type": "json_schema", "schema": {**q["schema"], "additionalProperties": False}},
                       "effort": cfg.get("effort", "low")},
        betas=["server-side-fallback-2026-07-01"], fallbacks="default")


def check(parsed, enums=ENUMS, texts=("description_ko",)):
    bad = [k for k, v in enums.items() if parsed.get(k) not in v]
    bad += [k for k in texts if not isinstance(parsed.get(k), str)]
    return bad


# 키운 그림(out/cases/<id>/<이름>.jpg) — 이름 → (박스의 몇 배, 최소 변 px). make_cases.py 가 이 값으로 그림을 만들고
# run_mirage.py 가 같은 값으로 그림 안 박스 위치를 되찾는다(따로 적으면 어긋난다)
CROPS = {"crop": (3.0, 256), "crop2": (2.0, 160)}


def crop_rect(frame_wh, box, factor, min_side):
    """박스 주변을 자를 사각형 (x1, y1, x2, y2) — 박스 가운데에 변이 max(min_side, factor × 긴 변)인 정사각형을 두고
    프레임 밖으로 나가는 쪽만 자른다(옮기지 않는다 — 가장자리에서는 박스가 그림 가운데에 있지 않다)"""
    w, h = frame_wh
    cx, cy = (box[0] + box[2]) / 2, (box[1] + box[3]) / 2
    side = max(min_side, factor * max(box[2] - box[0], box[3] - box[1]))
    return (int(max(0, cx - side / 2)), int(max(0, cy - side / 2)), int(min(w, cx + side / 2)), int(min(h, cy + side / 2)))


def done_pairs(res_path):
    """결과 jsonl 에서 이미 성공한 (장면, 입력) — 다시 돌리면 건너뛴다. run_decide·run_mirage 도 이걸 쓴다(꼴이 바뀌면 한 곳)"""
    done = set()
    if res_path.exists():
        for line in res_path.read_text(encoding="utf-8").splitlines():
            r = json.loads(line)
            if r.get("error") is None:
                done.add((r["case"], r["variant"]))
    return done


def stopped_scene(cid, info, round3):
    """3·4차 장면인가 — 규칙이 고를 '멈춘 차'만(3초 이상). 러너마다 따로 쓰면 장면 집합이 어긋난다"""
    return cid in round3 and info.get("stopped_s", 0) >= 3


def run_config(cfg, cases, out_dir, round3=()):
    res_path = out_dir / f"{cfg['name']}.jsonl"
    done = done_pairs(res_path)
    # 모델 올리기 — 걸린 시간과 VRAM 을 남긴다
    before = gpu_mem_mib()
    t0 = time.time()
    client = None
    if cfg.get("api") == "anthropic":   # Claude API: 올릴 모델이 없다 — SDK 판만 남긴다
        import anthropic
        client = anthropic_client()
        meta = {"config": cfg, "load_s": 0, "api": "anthropic", "sdk": anthropic.__version__}
        print(f"== {cfg['name']} Claude API {cfg['model']} · SDK {anthropic.__version__} · effort {cfg.get('effort')}", flush=True)
    elif cfg.get("api") == "openai":   # Strata: `strata launch` 가 이미 올려 두었다 — 서버 상태와 그때의 GPU 메모리만 남긴다
        status = call("/v1/status", base=cfg["base"], timeout=30)
        meta = {"config": cfg, "load_s": round(time.time() - t0, 2), "gpu_mib_before": before, "gpu_mib_after_load": gpu_mem_mib(),
                "server": {k: status.get(k) for k in ("service", "model", "engine", "structured_output", "vision", "context", "concurrency")}}
        print(f"== {cfg['name']} 서버 {status.get('model')} · 엔진 {status.get('engine')} · GPU 메모리 {meta['gpu_mib_after_load']} MiB", flush=True)
    else:
        opts = {**OPTIONS, **cfg.get("options", {})}   # 설정마다 더한 옵션(결과 15 — MiniCPM-V 의 repeat_penalty)
        warm = call("/api/generate", {"model": cfg["model"], "prompt": "", "keep_alive": "20m", "options": opts})
        meta = {"config": cfg, "load_s": round(time.time() - t0, 2), "load_duration_s": round(warm.get("load_duration", 0) / 1e9, 2),
                "gpu_mib_before": before, "gpu_mib_after_load": gpu_mem_mib(), "options": opts}
        ps = call("/api/ps").get("models", [])
        # 같은 계열(qwen3.5:4b · 4b-q8_0 · 9b)을 잇달아 올리면 앞 모델이 잠깐 남아 있을 수 있다 — 이름이 똑같은 것을 먼저 본다
        hit = [m for m in ps if m.get("name") == cfg["model"]] or [m for m in ps if m.get("name", "").startswith(cfg["model"].split(":")[0])]
        for m in hit[:1]:
            meta.update(size_gib=round(m["size"] / 2**30, 2), size_vram_gib=round(m.get("size_vram", 0) / 2**30, 2))
        print(f"== {cfg['name']} 올림 {meta['load_s']}초 · {meta.get('size_vram_gib')}/{meta.get('size_gib')} GiB 가 GPU", flush=True)

    with res_path.open("a", encoding="utf-8") as f:
        for c in cases:
            d = HERE / "out" / "cases" / c["id"]
            info = json.loads((d / "case.json").read_text(encoding="utf-8"))
            if cfg.get("seq"):
                if not (d / "seq.json").exists():
                    continue   # 시간순 그림은 make_seq.py 가 움직임을 잰 차량 후보만(멈춘 차 + 움직인 차)
            elif (cfg.get("r3") or cfg.get("r4")) and not stopped_scene(c["id"], info, round3):
                continue   # 3·4차는 규칙이 고를 '멈춘 차'만
            for v in VARIANTS:
                if (c["id"], v) in done or v not in cfg.get("variants", ["A", "B", "C"]):
                    continue
                q = question(cfg, info, v)
                images = [base64.b64encode((d / f"{k}.jpg").read_bytes()).decode() for k in q["images"]]
                body = None   # Claude API 는 claude_call 이 SDK 로 보낸다
                if cfg.get("api") == "openai":
                    body = openai_body(cfg, q, images)
                elif not cfg.get("api"):
                    body = {"model": cfg["model"], "stream": False, "keep_alive": "20m", "format": q["schema"],
                            "messages": [{"role": "system", "content": q["system"]},
                                         {"role": "user", "content": q["text"], "images": images}],
                            "options": {**OPTIONS, **cfg.get("options", {}), "num_predict": cfg.get("num_predict", 768)}}
                    if cfg["think"] is not None:
                        body["think"] = cfg["think"]
                rec = {"config": cfg["name"], "case": c["id"], "variant": v, "error": None}
                t0 = time.time()
                try:
                    if cfg.get("api") == "anthropic":
                        r = claude_call(client, cfg, q, images)
                        wall = round(time.time() - t0, 2)
                        usage = r.usage
                        price_in, price_out = PRICE_PER_MTOK.get(r.model, PRICE_PER_MTOK.get(cfg["model"], (0, 0)))
                        rec.update(wall_s=wall, done_reason=r.stop_reason, prompt_tokens=usage.input_tokens, out_tokens=usage.output_tokens,
                                   total_s=wall, load_s=0, content=next((b.text for b in r.content if b.type == "text"), ""),
                                   thinking_chars=sum(len(getattr(b, "thinking", "") or "") for b in r.content if b.type == "thinking"),
                                   served_by=r.model,
                                   fallback=any(getattr(e, "type", None) == "fallback_message" for e in (getattr(usage, "iterations", None) or [])),
                                   cost_usd=round((usage.input_tokens * price_in + usage.output_tokens * price_out) / 1e6, 5))
                        if r.stop_reason == "refusal":
                            rec["stop_details"] = str(getattr(r, "stop_details", None))[:300]
                    elif cfg.get("api") == "openai":
                        r = call("/v1/chat/completions", body, base=cfg["base"])
                        choice, usage = r["choices"][0], r.get("usage") or {}
                        rec.update(wall_s=round(time.time() - t0, 2), done_reason=choice.get("finish_reason"),
                                   prompt_tokens=usage.get("prompt_tokens"), out_tokens=usage.get("completion_tokens"),
                                   total_s=round(time.time() - t0, 2), load_s=0, content=choice["message"].get("content") or "",
                                   thinking_chars=len(choice["message"].get("reasoning_content") or ""))
                    else:
                        r = call("/api/chat", body)
                        rec.update(wall_s=round(time.time() - t0, 2), done_reason=r.get("done_reason"),
                                   prompt_tokens=r.get("prompt_eval_count"), out_tokens=r.get("eval_count"),
                                   total_s=round(r.get("total_duration", 0) / 1e9, 2), load_s=round(r.get("load_duration", 0) / 1e9, 2),
                                   prompt_s=round(r.get("prompt_eval_duration", 0) / 1e9, 2), eval_s=round(r.get("eval_duration", 0) / 1e9, 2),
                                   content=r["message"].get("content", ""), thinking_chars=len(r["message"].get("thinking") or ""))
                    try:
                        parsed = json.loads(rec["content"])
                        rec.update(parsed=parsed, invalid=check(parsed, q["enums"], q["texts"]))
                        if cfg.get("r4") and not rec["invalid"]:
                            parsed["verdict"] = decide(parsed)   # 모델 답이 아니라 규칙 — 채점은 3차 정답으로
                    except json.JSONDecodeError:
                        rec.update(parsed=None, invalid=["json"])
                except urllib.error.HTTPError as e:   # 서버가 거절한 사유(Strata 는 형식 검사 실패를 4xx 로)도 남긴다
                    rec.update(wall_s=round(time.time() - t0, 2), error=f"{e} {e.read().decode('utf-8', 'replace')[:300]}")
                except (urllib.error.URLError, TimeoutError, OSError) as e:
                    rec.update(wall_s=round(time.time() - t0, 2), error=str(e))
                except Exception as e:   # Claude SDK 의 오류(APIStatusError 등 — 메시지에 키는 없다). 다른 길의 예외는 그대로 올린다
                    if cfg.get("api") != "anthropic":
                        raise
                    rec.update(wall_s=round(time.time() - t0, 2), error=f"{type(e).__name__}: {e}"[:400])
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
                f.flush()
                if not cfg.get("api") and rec["error"] is None and "size_gib_after_first" not in meta:
                    # 빈 요청으로 올린 직후의 /api/ps 는 다 올라간 크기가 아닐 수 있다 — gemma4:12b 는 1.24 GiB 만 보이고
                    # 첫 그림 호출이 30초 걸렸다(11-22). 그림을 한 번 읽은 뒤 크기·GPU 메모리를 다시 잰다
                    for m in [x for x in call("/api/ps").get("models", []) if x.get("name") == cfg["model"]][:1]:
                        meta.update(size_gib_after_first=round(m["size"] / 2**30, 2),
                                    size_vram_gib_after_first=round(m.get("size_vram", 0) / 2**30, 2), gpu_mib_after_first=gpu_mem_mib(),
                                    gpu_mib_each_after_first=gpu_mem_each())
                p = rec.get("parsed") or {}
                print(f"{cfg['name']} {c['id']} {v}: {p.get('verdict', '-'):14} {p.get('object_type', p.get('vehicle_type', '-')):18} "
                      f"{rec['wall_s']:6.1f}초 출력 {rec.get('out_tokens')}토큰{' 생각 ' + str(rec.get('thinking_chars')) + '자' if cfg['think'] else ''}"
                      f"{' 오류 ' + rec['error'] if rec['error'] else ''}{' 형식 어긋남 ' + str(rec.get('invalid')) if rec.get('invalid') else ''}", flush=True)
                if p:   # 점수만으론 무엇을 봤는지 안 보인다(11-08 사용자) — 단서와 설명 원문도 바로 찍는다
                    print(f"    {cue_text(p) + ' | ' if cfg.get('r4') else ''}{p.get('description_ko', '')}", flush=True)
    (out_dir / f"{cfg['name']}.meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=1), encoding="utf-8")
    return meta


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("configs", nargs="*", help="설정 이름(없으면 모두)")
    ap.add_argument("--cases", help="장면 id 를 쉼표로(없으면 모두) — 시험 삼아 몇 개만")
    ap.add_argument("--results", default="results", help="out/ 아래 결과 폴더 이름")
    ap.add_argument("--probe", action="store_true", help="1차 결과 뒤 확인(PROBES)을 돈다")
    ap.add_argument("--round2", action="store_true", help="2차(ROUND2)를 돈다")
    ap.add_argument("--round3", action="store_true", help="3차(ROUND3)를 돈다")
    ap.add_argument("--round4", action="store_true", help="4차(ROUND4)를 돈다")
    ap.add_argument("--quant", action="store_true", help="4차 장면으로 양자화·크기 비교(QUANT)를 돈다")
    ap.add_argument("--desk16", action="store_true", help="4차 장면으로 16 GB 데스크탑 후보(DESK16)를 돈다")
    ap.add_argument("--strata", action="store_true", help="4차 장면을 Strata 엔진(STRATA_POOL — 먼저 strata launch)으로 돈다")
    ap.add_argument("--claude", action="store_true", help="4차 장면을 Claude API(CLAUDE_POOL — 돈이 든다, 그림이 밖으로 나간다)로 돈다")
    ap.add_argument("--fact", action="store_true", help="4차 질문에 추적기의 '멈춤' 사실 한 줄을 더한 것(FACT — 결과 14)을 기준과 함께 돈다")
    ap.add_argument("--cand", action="store_true", help="4차 장면으로 안 재 본 후보 셋(CAND — 결과 15)을 기준과 함께 돈다")
    ap.add_argument("--qwen4", action="store_true", help="4차 장면으로 Qwen4-35B-A3B(QWEN4 — 결과 16)를 기준·앞 세대와 함께 돈다")
    ap.add_argument("--seq", action="store_true", help="시간순 그림(SEQ — 결과 15: 먼저 make_seq.py)을 돈다")
    ap.add_argument("--num-ctx", type=int, help="num_ctx 를 바꿔 돈다(기본 8192 — 결과 14: GPU 메모리와 답이 달라지는지)")
    a = ap.parse_args()
    sys.stdout.reconfigure(errors="replace")   # 콘솔이 cp949 면 설명의 '—' 같은 글자가 긴 실행을 멈추게 한다
    spec = json.loads((HERE / "cases.json").read_text(encoding="utf-8"))
    cases, round3 = spec["cases"], spec.get("round3", {})
    if a.cases:
        cases = [c for c in cases if c["id"] in a.cases.split(",")]
    if a.num_ctx:
        OPTIONS["num_ctx"] = a.num_ctx
    pool = (CLAUDE_POOL if a.claude else STRATA_POOL if a.strata else SEQ if a.seq else QWEN4 if a.qwen4 else CAND if a.cand else FACT if a.fact else DESK16 if a.desk16 else QUANT if a.quant else ROUND4 if a.round4 else ROUND3 if a.round3
            else ROUND2 if a.round2 else PROBES if a.probe else CONFIGS)
    configs = [c for c in pool if not a.configs or c["name"] in a.configs]
    out_dir = HERE / "out" / a.results
    out_dir.mkdir(parents=True, exist_ok=True)
    started = None
    if not server_up():
        # 모델 폴더는 정하지 않는다 — 사용자의 Ollama 설정(환경 변수 OLLAMA_MODELS, 없으면 `ollama pull` 이 받는 기본 폴더)을 따라야
        # 받아 둔 모델이 보인다. 예전엔 노트북의 E:/Ollama/models 를 박아 둬, 그 폴더가 없는 PC 에선 빈 폴더로 서버를 띄우고
        # 첫 호출이 404(model not found)로 멈췄다 (2026-11-20 — 데스크탑으로 옮긴 뒤)
        started = subprocess.Popen([str(OLLAMA), "serve"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(30):
            if server_up():
                break
            time.sleep(1)
        else:
            started.kill()
            sys.exit(f"Ollama 서버를 30초 안에 띄우지 못함 ({OLLAMA})")
        print(f"Ollama 서버를 띄움(PID {started.pid})", flush=True)
    try:
        prev_model = None   # Ollama 에 올린 앞 모델 — Strata 쪽 모델은 `strata launch --stop` 이 내린다
        for cfg in configs:
            ollama = not cfg.get("api")
            if prev_model and (not ollama or prev_model != cfg["model"]):
                call("/api/generate", {"model": prev_model, "keep_alive": 0})   # 앞 모델을 내린다
                prev_model = None
            run_config(cfg, cases, out_dir, round3)
            if ollama:
                prev_model = cfg["model"]
        if prev_model:
            call("/api/generate", {"model": prev_model, "keep_alive": 0})
    finally:
        if started:
            started.terminate()
    try:   # 장면별 보고서(그림·답 원문·정답) — 실패해도 결과(jsonl)는 이미 남았다
        import report
        print(f"보고서: {report.build(out_dir)}", flush=True)
    except Exception as e:
        print(f"보고서를 못 만듦: {e!r} (report.py 로 다시)", flush=True)


if __name__ == "__main__":
    sys.exit(main())
