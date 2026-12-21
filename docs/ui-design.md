# 화면 디자인

지금 화면의 배치와, 화면을 고칠 때 지킬 규칙·까닭. 모양은 시안 B '관제 콘솔' · 색 조합 B2 '스틸 블루'다(2026-11-01 사용자가 고름 — 개편 경과와 고르지 않은 시안은 git 기록).

## 배치 (`MainWindow.xaml`)

- **왼쪽 패널 232px**: 소스(파일 열기 · 카메라 콤보 + 새로고침(아이콘만) + 카메라 시작 · 모니터 콤보 + 화면 HUD) / 분석(SAHI) / 구역(목록·추가·지우기·선택한 구역 유형) / 추론 장치 / 맨 아래 정지.
  기본 창 높이 820 에서 패널 전체가 스크롤 없이 보이게 둔다 — 구역 목록은 3줄까지(그 위로는 목록 안에서 스크롤), 구역 파일 이름은 줄을 따로 두지 않고 개수 칸(`V2 · 3개`) 툴팁에.
  구역 저장이 실패하면 그 칸이 호박색(`WarnBrush`) `⚠ 저장 안 됨 · V2 · 3개` 이고 툴팁 맨 위에 사유(검수의 칩 `⚠` · [검수] `저장 실패` 와 같은 뜻).
- **저장하지 못한 채 닫기 · 영상 바꾸기 전에 묻는 창**(`UnsavedDialog` — 시안 안 1, 2026-12-13): 폭 500 · 바탕 `PopupBrush`(제목 표시줄도 같은 색 — `MainWindow.ApplyTitleBarTheme`) · 호박색 경고 아이콘 + 제목 ·
  못 쓴 것 칸(`FieldBrush` — 실패한 쪽 줄만, 파일 이름은 `MonoFont`) · 사유 · 오른쪽 아래 [다시 저장](`AccentButton` — 기본) [저장하지 않고 …](`DangerButton`) [취소](`SideButton`).
  `AccentButton` 은 이 창 때문에 더한 스타일이다(재생 버튼과 같은 색, 아이콘 없음)
  낮은 창(최소 높이 600)에선 패널 위쪽만 스크롤되고 정지는 늘 아래. 가로 툴바는 최소 폭(900)에서 두 줄로 넘어가 쓰지 않는다
- **영상 칸**(모서리 눈금은 영상 뒤 장식): 영상 위에 구역(`ZoneLayer`), 그 위에 박스(`FrameBoxes`). 왼쪽 위는 검출 범례, 오른쪽 위는 화면 전환 배지(`SceneBadge` — `● 뷰 V2 · 아는 화면` 등, 파일만).
  놓친 사고 표시 중엔 맨 위에 마우스를 받는 투명 층(`MarkLayer` — 십자 커서)과 왼쪽 아래 파란 안내(`MarkHint`)
- **재생 줄**(재생/일시정지 · 슬라이더 · 시간), 그 아래 판정 줄(`ReviewStrip` — 다시 보기가 끝난 뒤에만)과 이벤트 로그 패널(파일만)
- **상태바**(창 전체 폭 `StatusBarPanel`): 상태 점 · 문구 · 장치(NPU·TensorRT) 준비 진행 · 해상도 · FPS · 검출 수. FPS·검출 칸은 폭 고정이라 값이 바뀌어도 다른 글자가 안 밀린다(docs/screen-hud.md 의 상태바 항목)

**자주 바뀌는 표시는 `StatusBarPanel`(한 Border = HUD 캡처 무시 영역) 안에만 둔다** — 그 밖에서 화면이 바뀌면 HUD 대상 모니터에서 '새 화면'이 돼 정지 화면에서도 추론이 돈다.
같은 까닭으로 그 밖엔 계속 도는 애니메이션을 두지 않는다(슬라이더 썸의 빛 번짐은 정적 효과이고 HUD 땐 슬라이더가 숨는다). 오버레이는 클릭 통과·캡처 제외·단일 비주얼이다.

## 모양은 `App.xaml` 한 곳

- 색(`BaseColor`·`AccentColor`… 와 같은 이름의 `…Brush`, 얼려 둠), 글꼴(`UiFont` · `MonoFont` — 시간·박스 라벨 · `IconFont`), 크기, 버튼·콤보·슬라이더·툴팁·스크롤바·목록 스타일, 박스 `Box.*`, 구역 `Roi.*`. 창은 `TextFormattingMode=Display`(작은 글자가 또렷)
- **코드는 색을 직접 쓰지 않고 키로 찾는다. 키 이름을 바꾸면 코드도 같이** — 제목 표시줄(`OnSourceInitialized`: DWM 다크 모드 + 캡션·테두리·글자 색, 색 지정은 Windows 11 부터),
  상태 점·`● LIVE/HUD`·FPS 칸 문제 문구·장치 준비 진행·전환 배지(`SetResourceReference`), 박스(`BoxLayer`), 구역(`RoiTheme`), 이벤트 행·VLM 칩(`MainWindow.Events.cs`)
- 버튼 아이콘은 `Content` 가 아니라 첨부 속성 `Ui.Glyph` 로 그린다(`Content` 가 문자열이 아니면 UIA 이름이 빈다). 지금 켜진 소스 버튼(파일 열기·카메라 시작·화면 HUD)은 강조 바탕 — `ApplyModeToUi` 의 `Ui.IsActive`. 상태 점은 소스가 있으면 초록
- 색 의미: 경고(호박) = 장치(NPU·TensorRT) 준비 진행·준비 대기·GPU 로 되돌리는 중·캡처 끊김·모니터 없음, 위험(빨강) = 캡처·검출 오류·추론 장치 전환 실패·`● LIVE/HUD`·정지 버튼

## 박스 그리기 — `BoxLayer`

파일 재생·카메라·SAHI·HUD 오버레이의 박스·라벨·범례는 모두 `BoxLayer.cs` 가 `OnRender` 한 번에 그린다. 영상에 굽지 않는다(`ProcessFrame`·`RunSahi` 는 박스를 돌려주기만 한다). 색·수치는 `App.xaml` 의 `Box.*`, 계산은 `BoxLayer` 안의 `Theme`(값의 뜻은 두 파일의 주석).

- 모양: 클래스 색 모서리 꺾쇠(팔 길이 = 짧은 변의 1/5, 8 DIP 까지. 둘레에 어두운 테두리 — 밝은 배경용) + 꺾쇠를 잇는 1px 테두리(불투명도 85% · 배율을 반올림한 장치 픽셀 — 그 두께를 뺀 폭·높이는 0 아래로 내리지 않는다:
  배율 350% 이상에서 가장 작은 상자(4 장치 픽셀)보다 두꺼워 음수가 되면 `Rect` 가 던져 앱이 꺼졌다 — 2026-12-19 셋째 리뷰 High 3, `Test-FileDetectFault` 11) + 상자 위 고정폭 라벨. 라벨은 모든 상자를 그린 뒤에 그린다 — 이웃 상자 선이 글자를 가로지르지 않게
- 라벨 글자: `CAR 0.95`, 추적기를 거치면 `CAR #12 정지 0.95`. 유고 후보는 클래스 색 대신 `Box.Incident`(빨강)로 `TRUCK #6 유고 후보` — 검출 점수를 붙이지 않는다(뒤에 붙은 0.95 가 유고 확률로 읽혔다).
  선언된 후보(유고 후보 · 갓길 정차)의 박스는 검출이 0.3초까지 빠져도 같은 모양으로 그려 둔다(`Det.Held` — 깜빡임 보정, docs/incident-detection.md '유고 규칙'의 앱 연결)
- **작은 물체의 라벨·꺾쇠는 줄이고 옅게 한다**: 화면에서 물체 크기 √(폭×높이)가 `Box.FullSizeFrom`(48 DIP) 아래면 그 비율로 줄이고(하한 `Box.MinScale` — 읽으라는 게 아니라 자리 표시, `Theme.SizeScale`·`CornerPens`),
  `Box.TinySize`(14 DIP)까지 직선으로 `Box.TinyOpacity` 만큼 옅게 한다(`Theme.SizeOpacity`). 까닭: 크기가 늘 같으면 멀리 있는 작은 차가 꺾쇠에 덮여 안 보였고, 신호대기 행렬(test4 26초)의 작은 차 수십 대는 줄이기만 해선 라벨이 덩어리로 겹쳤다.
  넓이로 재는 것은 서 있는 사람(좁고 높음)·버스(넓고 낮음)처럼 한 변만 작은 물체를 작은 물체로 치지 않으려고. 유고 후보는 작아도 그대로 그린다(경고라서)
- **글자를 못 읽을 만큼 작은 물체는 라벨 없이 박스만 그린다**(2026-12-21 시안 '작은 박스 라벨' 안 2 — 사용자 선택): 같은 크기 √(폭×높이)가 `Box.LabelFrom`(32 DIP — 글자 약 7px) 아래면 라벨을 뺀다(`Theme.ShowsLabel`, 0 = 늘 그린다).
  유고 후보 · 갓길 정차는 작아도 라벨을 그린다. 범례의 개수와 UIA 로 내보내는 번호(`TrackText`)는 라벨과 상관없이 모든 박스다. 창을 키우면 같은 물체도 커져 라벨이 돌아온다.
  기준별로 라벨이 빠지는 박스(테스트 영상 여섯에서 고른 79장 · 박스 928개): 기본 창(영상 칸 약 936 DIP) 24 → 33% · **32 → 53%** · 48 → 67%, 최대화(약 1656) 32 → 25%, HUD 1920×1080 32 → 13%.
  32 에 걸친 물체의 라벨 깜빡임은 없었다(test1 · 2 · 4 의 이어진 45장씩) — 그래서 옅어지는 구간이나 이력은 두지 않았다
- 앱 안에선 `FrameBoxes` 가 `Show(dets, 프레임 폭, 높이)` 로 영상과 같은 Uniform 자리에 그린다 — 창·영상 크기와 상관없이 선·글자 크기가 같다. HUD 는 `Update(dets, 배율)` + `LooksSame`(보이는 결과가 같으면 다시 그리지 않는다 — docs/screen-hud.md)
- **`OnRenderSizeChanged` 에서 `InvalidateVisual` 을 더하지 않는다**(`BoxLayer`·`RoiLayer`) — 크기가 바뀌면 WPF 가 `OnRender` 를 다시 불러 영상 자리에 다시 맞춘다. 더하면 같은 그림을 두 번 그릴 뿐이다(실측은 docs/testing.md)

- **박스 색은 형광색**(2026-12-21 시안 '박스 색' · '꺾쇠 모양' — 사용자 선택: 형광색 · 꺾쇠 8 · 또렷한 테두리. 그 전은 파스텔 · 꺾쇠 14 · 테두리 30%). 색을 바꿀 땐 영상 위에서 재 본다 — 그때 잰 값(OKLab 거리, 클수록 잘 갈린다):
  테스트 영상 다섯의 박스 둘레 화소와의 거리(하위 10%) car 0.13 → 0.17 · person 0.17 → 0.25 · truck 0.15 → 0.19, 가장 헷갈리던 person ↔ 유고 후보 0.054 → 0.125, 차 박스 ↔ 차로 구역(`Roi.lane`) 0.053 → 0.099.
  지금 가장 가까운 짝은 scooter ↔ bicycle 0.091 · responder ↔ bicycle 0.097. 유고 후보 · 갓길 정차 박스는 이벤트 로그의 `DangerColor` · `WarnColor` 와 같은 계열이지만 더 진하다

## 클래스별 개수 범례

`BoxLayer` 가 박스·라벨을 다 그린 뒤 그 요소의 왼쪽 위 모서리에 그린다(`LegendMargin` — 앱 안 영상 칸 8 DIP, HUD 오버레이는 모니터 모서리라 16). 머리 줄 `검출  N`(SAHI 결과면 `검출 · SAHI`) 아래로 클래스마다 색 막대·이름·개수 한 줄,
폭은 최소 128 DIP(자릿수가 바뀌어도 안 흔들리게), 박스가 없으면 안 그린다. 사용자가 시안 셋 중 영상 위 범례를 골랐다 — 왼쪽 패널 목록은 HUD 캡처 무시 영역 밖이고, 상태바 위 줄은 오버레이에 안 보인다.

- **줄 순서는 고정**(`LegendOrder` = `App.xaml` 의 `Box.*` 순서): car·truck·pickup·responder·bus·motorcycle·scooter·bicycle·person·cone, 목록 밖 라벨은 그 뒤 이름순 — 개수순이면 재생 중 개수가 엇갈릴 때마다 줄이 자리를 바꾼다.
  pickup 은 truck 과 헷갈리는 것이라 truck 바로 아래, responder(출동 차량)는 그 아래, cone(라바콘)은 차가 아니라 맨 끝
- 클래스 색 `Box.<라벨>`(목록 밖은 `Box.Other`)은 색상환에서 서로 떨어뜨린다: car 하늘 190° · truck 29° · bus 259° · motorcycle 167° · scooter 60° · bicycle 77° · person 330° · pickup 자홍 300° · responder 초록 140°(빨강은 유고 후보 `Box.Incident` 몫이라 피했다) · cone 흰색(주황은 truck 과 겹친다).
  클래스를 더할 때 함께 고칠 곳은 CLAUDE.md '절대 건드리면 안 되는 것들' 2번
- 박스와 같은 렌더 패스라 늘 같은 프레임이고, HUD 에선 박스와 함께 `LooksSame` 에 묶여 정지 화면에서 다시 그리지 않는다(새 화면 고리 없음). 레터박스가 있으면 그 검은 띠 위고, 띠가 없으면 영상 왼쪽 위를 가린다
- 그림이라 UIA 로 안 보여서 범례 글자 `CAR 7 · TRUCK 1`(`LegendText`)을 **검출 수 칸 `Txt_DetectionCount` 의 UIA `ItemStatus`** 로(`ShowClassCounts`), 라벨의 추적 번호 `#12 정지 · #15`(`TrackText`)를 `ItemType` 으로(`ShowTrackMarks`) 내보낸다.
  닫힌 오버레이는 알리지 않으니 HUD 를 내릴 때(`CloseOverlay`) 걷는다. 그리지 않는 속성이라 HUD 캡처에 새 화면을 만들지 않는다

## 이벤트 로그 패널 (`EventLogPanel`)

영상 칸·재생 줄 **아래**, 영상(파일)일 때만. 접으면 머리줄 한 줄(`이벤트 N건` · `⚠ 유고 후보 N` · `갓길 정차 N` · [검수 N/M] · [VLM 설명] · [CSV 저장] · [비우기]), 펼치면 목록 112px 만큼 영상 칸이 줄어든다.

- 유고 후보 행: 옅은 빨강 바탕(`IncidentRowBrush`)·왼쪽 막대·위아래 여백·굵은 글자, 행 끝에 [다시 보기](`Btn_EventReplay`). 끝 행은 초록 `유고 해소 (다시 움직임)`(끝낼 때 차가 움직이고 있을 때만) 또는 호박 `관찰 끊김 (사유) — 확인 필요`(멈춘 채 구역만 벗어난 `구역 벗어남` 도).
- 갓길 정차(한 단계 낮은 후보 — 2026-12-12 시안 '갓길 정차 알림' 안 2, 사용자 선택): 같은 꼴에 호박 — 바탕 `ShoulderRowBrush`(같은 농도 0.10) · 막대·글자 `WarnBrush`, 글자 `갓길 정차 (낮음)`.
  박스는 `Box.ShoulderStop`(호박 — `WarnColor` 와 같은 값) 꺾쇠에 라벨 `TRUCK #12 갓길 정차`, 머리줄은 빨간 `⚠ 유고 후보 N` 옆에 호박 `갓길 정차 N`(`Txt_EventShoulder` — 둘을 한 `StackPanel` 에 두어 없는 쪽은 자리를 안 차지한다).
  시안에서 알고 고른 대가: 호박이 '관찰 끊김' 글자 · 검수 '보류' 칩 · 갓길 구역 선과 겹치고(행은 바탕·막대로 갈린다), 박스 호박은 truck 주황 · scooter 노랑과 가까워 라벨 글자로 읽는다
  행 바탕·막대·여백은 `LogListItem` 의 `bd` 가 항목(`EventListItem.RowBack`·`RowEdge`·`RowPadding`)에서 받는다 — 마우스·선택 강조 트리거가 그 위를 덮는다
- **검수**(2026-12-12 시안 '검수' 안 2 '칩 + 판정 줄' — 사용자 선택, docs/incident-detection.md '유고 규칙'의 검수):
  - 유고 후보 · 사용자 표시 행 끝(다시 보기 왼쪽)에 둥근 칩(`ReviewChip` 스타일 · `Btn_EventReview`) — 검수 전은 테두리만, 정상 초록 · 돌발 빨강 · 보류 호박(바탕은 그 색을 옅게 — `ReviewOkBackBrush`·`ReviewDangerBackBrush`·`ReviewWarnBackBrush`). 누르면 메뉴
  - 사용자가 찍은 차의 행은 후보 행과 같은 꼴에 파랑(`UserMarkRowBrush` · 막대 `AccentBrush` — 막대 색은 항목의 `RowEdgeBrush`), 라벨 `✚ TRUCK #126`(박스 밖이면 `✚ 점`)
  - 판정 줄: 옆 막대 빨강, 질문 글자 + [정상 (오경보)] [돌발] [판단 보류](앞에 옅은 단축키 숫자 — `ReviewStripButton` 의 `Tag`, 고른 값은 그 색 바탕·테두리·굵게) · [다음 후보 ›] · 닫기(✕). 뜨고 닫힐 때 영상 칸이 한 줄(약 36px)만큼 줄었다 는다(시안에서 알고 고른 대가)
  - 머리줄 [검수 N/M] 은 메뉴 버튼(깃발 아이콘, 검수 끝이면 초록 체크, 저장이 실패한 채면 호박색 경고 — 칩엔 `⚠ ` · 호박색 테두리, 놓친 사고 표시 중엔 강조 바탕). 시안은 머리줄에 [놓친 사고 표시] 버튼을 따로 뒀지만 최소 폭(900)에서 머리줄이 넘쳐 메뉴로 옮겼다
  - 메뉴(`ContextMenu` · `MenuItem`)는 앱에서 이 둘뿐이라 `App.xaml` 에 어두운 모양을 따로 그렸다(기본 모양은 밝은 바탕에 회색 세로줄). 하위 메뉴는 그리지 않는다
- [VLM 설명] 토글은 켜지면 강조 바탕(`Ui.IsActive`). 유고 후보 행에 VLM 상태가 있으면 둘째 줄(`VLM` 표 · 단서 칩 · 설명 한 줄 — 칩 색은 위험 계열 / 강조 계열 / 기본, 모두 `App.xaml` 키)이 붙는다 — 사용자가 시안 셋 중 '두 줄 행'을 골랐다(docs/vlm-annotation.md)
- 지금 뷰에 구역이 없으면 이벤트 버튼 오른쪽 끝에 `이 뷰(V2)엔 구역이 없습니다`. 구역을 그리는 동안엔 영상 아래 가운데에 조작 안내가 뜨고 점 셋부터 첫 점이 크게 보인다(`RoiLayer.DrawHint`·`DrawDraft`)

## 테스트가 기대는 것 (바꾸면 `tests/ui/` 도 같이)

- `x:Name` 들(UIA AutomationId), 버튼 `Content` 문자열(UIA 이름 — 아이콘은 `Ui.Glyph`), 문자열 툴팁(UIA HelpText)
- 콤보 항목 `GPU`/`TensorRT`/`NPU`(TensorRT 는 같은 GPU 를 다른 런타임으로 쓰는 것이라 GPU 바로 아래), 슬라이더 템플릿의 `PART_Track`(Slider 와 `Window_Deactivated` 가 쓴다), 오버레이 창 제목 `DetectView Overlay`
- 검출 수 칸의 UIA `ItemStatus`(범례 글자)와 `ItemType`(추적 번호)
- 검수: 칩 글자(`검수 전` · `정상` · `돌발` · `돌발 · 출동` · `보류`), 메뉴 항목의 AutomationId(`Mnu_Review*`), [검수] 글자 `검수 N/M` 과 `ItemStatus`(`검수 끝` · `놓친 사고 표시 중` · `저장 실패`), 저장 실패 칩의 `⚠ ` · 판정 줄 끝 `· 저장 안 됨` · 닫기 툴팁, 판정 줄 버튼 `ItemStatus` `고름`, 질문 글자 꼴, 안내 `Txt_MarkHint`
- 묻는 창: 창 AutomationId `Dlg_Unsaved`(메인 창의 자식) · `Txt_UnsavedBody` · `Txt_UnsavedZones` · `Txt_UnsavedReview` · `Txt_UnsavedReason` · `Btn_UnsavedRetry` · `Btn_UnsavedDiscard`(글자 `저장하지 않고 열기` 등) · `Btn_UnsavedCancel`
- 구역: 개수 칸 `Txt_ZoneCount` 글자 `V1 · N개`(`Test-CameraPose` · `Test-FileDetectFault` 도 본다) · 저장 실패 때 앞머리 `⚠ 저장 안 됨 · ` 와 툴팁 `구역을 저장하지 못했습니다`
