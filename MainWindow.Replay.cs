using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DetectView
{
    /// <summary>다시 볼 구간 (영상 시각 ms) — UI 가 만들어 시크와 함께 재생 루프에 넘긴다 (불변)</summary>
    internal sealed record ReplayRange(double StartMs, double EndMs);

    /// <summary>
    /// 후보 장면 다시 보기 (2026-12-01 셋째 리뷰 — 시안 '다시 보기' 안 2, 사용자 선택). 이벤트 로그의 유고 후보 행에서([다시 보기] 버튼 · 두 번 누르기 · Enter)
    /// 그 차가 멈추기 시작하기 2초 전부터 선언 2초 뒤까지 재생하고 멈춘다 — 정상으로 선 것인지 차로에 고립된 것인지 다시 볼 수 있게.
    /// 다시 보는 동안 생기는 이벤트는 로그에 쌓지 않는다: 시크하면 추적기가 새 번호를 붙여 같은 후보가 또 선언된다(#6 → #15 — 중복 행).
    /// 판정(박스 강조·헤더의 유고 표시)은 평소처럼 보인다. 루프 쪽(언제 시작·끝내고 무엇을 버리는지)은 MainWindow.Playback.cs 의 replay 와 AnalysisPipeline 의 조용한 프레임(AnalysisInput.Quiet)
    /// </summary>
    public partial class MainWindow
    {
        private const double ReplayLeadMs = 2000;   // 멈추기 시작하기 이만큼 전부터
        private const double ReplayTailMs = 2000;   // 선언 이만큼 뒤까지

        private bool _replayActive;          // [UI] 다시 보기 중 (끝나거나 다른 곳으로 옮기면 내린다 — 루프가 알린다)
        private string? _replayNote;         // [UI] 상태바에 띄운 다시 보기 문구 — 그대로일 때만 걷는다
        private string _statusBeforeReplay = "";

        private void Btn_EventReplay_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is EventListItem it)
            {
                EventList.SelectedItem = it;   // 끝나면 판정 줄이 이 행을 묻고, 숫자 키도 이 행에 간다 (MainWindow.Review.cs)
                StartReplay(it);
            }
        }

        private void EventList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 버튼(다시 보기) 위의 두 번 누르기는 버튼이 이미 처리했다
            if (e.OriginalSource is DependencyObject src && ItemsControl.ContainerFromElement(EventList, src) is ListBoxItem { DataContext: EventListItem it })
                StartReplay(it);
        }

        private void EventList_KeyDown(object sender, KeyEventArgs e)
        {
            if (EventList.SelectedItem is not EventListItem it) return;
            if (e.Key == Key.Enter && it.Event.Kind == ZoneEventKind.Incident)
            {
                StartReplay(it);
                e.Handled = true;
                return;
            }
            e.Handled = HandleReviewKey(it, e.Key, e.IsRepeat);   // 검수 1 · 2 · 3 · 0 (MainWindow.Review.cs)
        }

        // 행에서 다시 보기 — 끝나면 판정 줄이 그 행을 묻는다 (MainWindow.Review.cs)
        private void StartReplay(EventListItem it)
        {
            if (!StartReplay(it.Event)) return;
            _replayItem = it;
            HideReviewStrip();
        }

        // [UI] 그 후보의 장면으로 옮기고 재생한다. 멈추기 시작한 때 = 선언 시각 − 선언 때까지 멈춘 시간(ZoneEvent.DwellMs)
        private bool StartReplay(ZoneEvent ev)
        {
            if (ev.Kind != ZoneEventKind.Incident || _mode != SourceMode.File || _file == null || _sahiBusy) return false;
            double start = Math.Max(0, ev.Ms - ev.DwellMs - ReplayLeadMs);
            double end = ev.Ms + ReplayTailMs;
#if DEBUG
            if (TestFaults.ReplayToEnd()) end = double.MaxValue;   // 시험용: 구간 끝을 영상 길이로 — 파일 끝에 닿아 끝나는 다시 보기 (DETECTVIEW_TEST_FAULTS=replay-to-end)
#endif
            if (_durationMs > 0) end = Math.Min(end, _durationMs);
            // 구간은 시크 요청에 실어 한 번에 넘긴다 — 루프가 시크를 꺼낼 때 같이 꺼낸다 (MainWindow.Playback.cs SeekRequest)
            SeekToMs(start, new ReplayRange(start, end));
            if (_durationMs > 0)
            {
                _isPlaybackUpdatingSlider = true;
                VideoSlider.Value = Math.Min(start, VideoSlider.Maximum);
                _isPlaybackUpdatingSlider = false;
            }
            _replayActive = true;
            if (!_isPlaying) Btn_PlayPause_Click(Btn_PlayPause, new RoutedEventArgs());   // 멈춰 있었으면 재생 (끝·분석 중단 처리도 그 길로)
            bool hours = Math.Max(_durationMs, end) >= 3_600_000;
            ShowReplayNote($"다시 보기 — {FormatTime(start, hours, true)} ~ {FormatTime(end, hours, true)} (이 동안의 이벤트는 로그에 쌓지 않음)");
            return true;
        }

        // [UI] 재생 루프가 다시 보기 구간 끝(선언 2초 뒤)에 닿아 재생을 멈췄다 (_playSignal 은 루프가 내렸다)
        private void OnReplayEnded(double atMs)
        {
            if (_mode != SourceMode.File) { _replayActive = false; return; }
            // 루프가 구간 끝을 본 뒤 이 알림 전에 새 시크가 왔다(구간 끝에서 다른 후보의 [다시 보기] · 슬라이더) — 끝을 알리지 않고 루프가 그 시크를 꺼내게 한다.
            // 새 시크가 다시 보기가 아니면 이 다시 보기는 그만둔 것이다. 예전엔 이 끝 알림이 새 다시 보기를 '재생'으로 멈춰 세우고 '다시 보기 끝'과 새 후보의 판정 줄을 띄워,
            // 시크를 꺼내지 않은 화면이 구간 끝에 멈춰 있었다 (2026-12-19 넷째 리뷰 30번)
            if (SeekPending)
            {
                if (!ReplayQueued) OnReplayCancelled();
                if (_isPlaying) _playSignal.Set();   // 루프가 내린 신호 — 재생 중이던 채로 잇는다
                return;
            }
            _replayActive = false;
            _playSignal.Reset();   // 루프가 내린 뒤 이 알림 전에 재생을 눌렀어도 버튼('재생')과 맞춘다 (OnPlaybackFault 와 같다)
            _isPlaying = false;
            Btn_PlayPause.Content = "재생";
            if (!_isUserDraggingSlider && !SeekPending) UpdateTimeText(atMs);   // 멈췄다 — 0.1초까지
            ShowReplayNote($"다시 보기 끝 — {FormatTime(atMs, Math.Max(_durationMs, atMs) >= 3_600_000, true)} 에서 멈춤 (재생하면 여기서부터 다시 분석)");
            UpdateRoiUi();
            ShowReviewStripFor(_replayItem);   // 본 자리에서 그 후보를 고른다 (판정 줄 — MainWindow.Review.cs)
        }

        // [UI] 다시 보던 구간이 파일 끝에 닿아 끝났다 (OnVideoEnded 가 '재생 완료'로 멈춘 뒤 — suffix 는 그 뒤에 붙일 '검출 실패로 건너뜀' 알림).
        // 끝 프레임은 영상 길이보다 앞이라 구간 끝(길이로 자른다)에 못 닿는다 — 영상 끝 2초 안에 선언된 후보. 보통 다시 보기 끝처럼 판정 줄을 띄우되,
        // 끝 뒤 재생은 처음부터라(_atEof) '여기서부터 다시 분석'이 아니라 그렇게 적는다 (2026-12-18 둘째 리뷰 20번, 사용자 선택 — 예전엔 그만둔 것으로 쳐 판정 줄 없이 '재생 완료'였다)
        private void OnReplayEndedAtEnd(string suffix)
        {
            _replayActive = false;
            if (_mode != SourceMode.File) return;
            double atMs;
            lock (_lastFrameLock) atMs = _lastFramePosMs;   // 멈춘 화면의 프레임 (시간 칸은 '재생 완료'처럼 끝)
            ShowReplayNote($"다시 보기 끝 — 영상 끝 {FormatTime(atMs, Math.Max(_durationMs, atMs) >= 3_600_000, true)} 에서 멈춤 (재생하면 처음부터){suffix}");
            UpdateRoiUi();
            ShowReviewStripFor(_replayItem);   // 본 자리에서 그 후보를 고른다 (판정 줄 — MainWindow.Review.cs)
        }

        // [UI] 다시 보는 중에 다른 곳으로 옮겼다 (루프가 다시 보기를 그만뒀다)
        private void OnReplayCancelled()
        {
            _replayActive = false;
            _replayItem = null;
            ClearReplayNote();
        }

        private void ShowReplayNote(string s)
        {
            // 실패 알림(검출하지 못한 한 장 · 재생 중 오류 · 계속 실패하는 사이 옮김)이 떠 있으면 먼저 걷는다 — 다시 보기는 그 자리를 떠나 다시 검출하며 재생한다.
            // 안 걷으면 다시 보기 알림이 실패 알림을 '앞 문구'로 받아 두었다가 끝난 뒤 이어 재생할 때 되돌려, 옛 실패 알림이 재생 내내 남았다
            // (2026-12-21 Gemini 12-20 밤 6번, Test-FileDetectFault 5b)
            ClearFrameFailNote();
            if (_replayNote == null || Txt_Status.Text != _replayNote) _statusBeforeReplay = Txt_Status.Text;
            _replayNote = s;
            Txt_Status.Text = s;
        }

        // 다시 보기 문구가 아직 상태바에 그대로면 그 전 문구로 되돌린다 (그사이 다른 문구로 바뀌었으면 건드리지 않는다).
        // 실패 알림이 이 문구를 덮고 '앞 문구'로 받아 두었으면 그것도 그 전 문구로 바꾼다 — 예전엔 떠 있는 글자만 봐서, 실패 알림이 걷힐 때 끝났거나 그만둔 다시 보기 문구
        // ('… 에서 멈춤' · '이 동안의 이벤트는 로그에 쌓지 않음')가 되살아나 기록하며 재생하는 내내 남았다 (2026-12-24 코드 리뷰 4번 — Test-FileDetectFault 5c · 5d)
        private void ClearReplayNote()
        {
            if (_replayNote == null) return;
            if (Txt_Status.Text == _replayNote) Txt_Status.Text = _statusBeforeReplay;
            if (_statusBeforeFrameFail == _replayNote) _statusBeforeFrameFail = _statusBeforeReplay;
            _replayNote = null;
        }
    }
}
