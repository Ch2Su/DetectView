# media\noframes.avi 를 만든다 — 열리기는 하지만(OpenCV IsOpened = true · FPS 30 · FRAME_COUNT 0) 프레임이 하나도 없는 AVI.
# Test-VfrPlayback 의 '프레임 없는 파일' 단계가 쓴다: 다른 영상을 보다 이 파일을 열면 앞 영상의 화면이 남지 않고
# '재생 완료' 대신 '프레임을 읽지 못했습니다'가 나와야 한다 (2026-12-12 GPT-6.3 Astra 리뷰 P2 — 리뷰가 OpenCvSharp 5.1 로 같은 꼴의 파일을 만들어 보였다).
# 만든 명령 (저장소 루트에서):
#   uv run --no-project --python 3.12 --with opencv-python-headless==4.12.0.88 python tests/ui/media/make_noframes.py
import sys
from pathlib import Path

import cv2

out = Path(__file__).with_name("noframes.avi")
w = cv2.VideoWriter(str(out), cv2.VideoWriter_fourcc(*"MJPG"), 30.0, (640, 360))
if not w.isOpened():
    sys.exit("VideoWriter 를 열지 못했습니다")
w.release()   # 프레임을 하나도 쓰지 않고 닫는다

cap = cv2.VideoCapture(str(out))
print(f"{out.name}: {out.stat().st_size} B · 열림 {cap.isOpened()} · FPS {cap.get(cv2.CAP_PROP_FPS)} · "
      f"FRAME_COUNT {cap.get(cv2.CAP_PROP_FRAME_COUNT)} · 첫 read {cap.read()[0]}")
cap.release()
