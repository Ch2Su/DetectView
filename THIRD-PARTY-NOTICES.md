# 제3자 고지

DetectView 는 [GNU AGPL-3.0](LICENSE) 으로 공개합니다. 이 저장소에 들어 있는 다른 사람의 저작물은 아래 셋이고, 각각 원래 라이선스를 따릅니다.

| 들어 있는 것 | 원 저작물 | 라이선스 |
|---|---|---|
| `best.onnx` · `best.npu.onnx` · `best.fp16.onnx` | Ultralytics YOLO26m 을 파인튜닝한 모델과 그 NPU 양자화본·FP16 변환본 | AGPL-3.0 |
| `WindowsMlExecutionProvider.cs` | YoloDotNet 의 DirectML 실행 공급자 | MIT |
| `experiments/PixelRule/train.py` · `rule_task.py` (실험 — 앱에 들어가지 않음) | 논문 'Pixel is All You Need' 저장소의 학습 고리·캔버스 그리기 | MIT |

빌드할 때 NuGet 이 내려받는 패키지(OpenCvSharp5 · SkiaSharp · Vortice · DirectShowLib.Standard · Windows ML 등)는 저장소에 들어 있지 않습니다.
목록과 라이선스는 [README 의 라이선스 절](README.md#라이선스)에 있습니다. 빌드한 실행 파일을 배포할 땐 그 패키지들의 고지도 함께 넣어야 합니다.

## Ultralytics YOLO26 — AGPL-3.0

`best.onnx` 는 [Ultralytics](https://github.com/ultralytics/ultralytics) YOLO26m 을 10클래스로 파인튜닝해 ONNX(입력 1280×736)로 내보낸 모델이고,
`best.npu.onnx` 는 그것을 `tools/npu_quantize.py` 로 양자화한 것, `best.fp16.onnx` 는 `tools/fp16_convert.py` 로 FP16 으로 바꾼 것입니다. 세 파일의 메타데이터에도
`license = AGPL-3.0 License (https://ultralytics.com/license)` 가 들어 있습니다.

Ultralytics 는 YOLO 로 학습한 모델과 그 모델을 쓰는 프로젝트에 AGPL-3.0 을 요구합니다([Ultralytics Licensing](https://www.ultralytics.com/license)).
그래서 이 저장소 전체를 AGPL-3.0 으로 공개합니다. 라이선스 전문은 [LICENSE](LICENSE) 에 있습니다.

## YoloDotNet — MIT

`WindowsMlExecutionProvider.cs` 는 [YoloDotNet](https://github.com/NickSwardh/YoloDotNet) 의 `YoloDotNet.ExecutionProvider.DirectML` 1.0.0 에 들어 있는
`DirectMLExecutionProvider` 를 바탕으로 했습니다(세션에 실행 공급자를 붙이는 부분을 Windows ML 의 EP 장치 API 로 바꿈). 이 파일은 MIT 입니다.

```text
MIT License

Copyright (c) Niklas Swärd

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Pixel is All You Need — MIT

`experiments/PixelRule/`(연구용 실험 — 앱에는 들어가지 않습니다)의 `train.py` 는 학습 고리와 굴리기(rollout)를, `rule_task.py` 는 캔버스에 글자 줄·답 칸을 얹는 부분을
[Pixel is All You Need](https://github.com/BXZZcj/Pixel-is-All-You-Need)(arXiv 2611.22820) 저장소의 `pixel_models/draw_tasks.py` 에서 옮겨 고쳤습니다.
그 저장소 자체(모델 `model.py` · 캔버스 `canvas.py` · Liberation 글꼴)는 이 저장소에 들어 있지 않고, 실험을 돌릴 때 따로 받아 가져다 씁니다(받는 법은 `experiments/PixelRule/README.md`).

```text
MIT License

Copyright (c) 2026 The authors of "Pixel is All You Need"

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
