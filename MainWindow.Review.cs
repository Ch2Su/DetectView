using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DetectView
{
    /// <summary>
    /// 검수 (2026-12-12 — 시안 '검수' 안 2 '칩 + 판정 줄', 사용자 선택). 유고 후보 행마다 사용자가 정상(오경보) · 돌발 · 판단 보류를 고르고,
    /// 규칙이 놓친 사고는 멈춘 화면에서 그 차를 눌러 표시한다. 고른 것은 영상 옆 <c>&lt;영상&gt;.label.json</c> 에 바로 쓴다 —
    /// <c>experiments/PixelRule/track_tokens.py</c> 의 --label 이 그대로 읽는 꼴이라 평소에 앱을 쓰는 동안 학습용 정답이 쌓인다(ReviewLabels.cs).
    /// <list type="bullet">
    /// <item>판정은 바꾸지 않는다 — 기록만 한다(IncidentDetector 는 검수를 모른다)</item>
    /// <item>행의 칩: 누르면 메뉴(정상 · 돌발 — 문제 차량 · 돌발 — 출동 차량 · 판단 보류 · 지우기). 행을 고른 채 1 · 2 · 3 · 0</item>
    /// <item>판정 줄: [다시 보기]가 끝나 멈춘 자리에 뜬다. 고른 뒤에도 남아 [다음 후보 ›]로 검수 전인 다음 후보를 잇달아 본다(시안은 '고르면 닫힘' — 여러 후보를 훑을 때 줄이 매번 닫혔다 열리지 않게 바꿨다)</item>
    /// <item>[검수] 버튼 메뉴: 놓친 사고 표시 · 검수 전 후보 다시 보기 · 검수 끝(표시 안 한 차는 모두 '아님'). 시안의 머리줄 [놓친 사고 표시] 버튼은 창이 가장 좁을 때(900px)
    /// 머리줄에 들어가지 않아 이 메뉴로 옮겼다</item>
    /// </list>
    /// 같은 차는 시크 뒤 다시 선언되면(번호가 바뀐다) 같은 검수를 나눠 쓴다 — 박스 IoU · 멈춘 구간으로 알아본다(<see cref="ReviewStore.SameCandidate"/>).
    /// UI 스레드에서만 쓴다
    /// </summary>
    public partial class MainWindow
    {
        private ReviewStore? _review;                          // 열린 영상의 검수 기록 (소스를 내리면 null)
        private readonly List<EventListItem> _reviewRows = [];  // 로그 가운데 검수 칩이 붙은 행 (유고 후보 · 사용자 표시 — 오래된 것부터)
        private EventListItem? _replayItem;                     // 지금 다시 보는(또는 다시 본) 후보 행 — 끝나면 판정 줄이 이 행을 묻는다
        private EventListItem? _stripItem;                      // 판정 줄이 묻고 있는 행
        private bool _markMode;                                 // 놓친 사고 표시 중 (멈춘 화면을 누르면 그 차를 기록)
        private double _shownFrameMs = double.NaN;              // 지금 화면에 보이는 프레임의 영상 시각 — 사용자 표시의 t
        // 마지막 저장이 실패한 사유 (null = 화면과 파일이 같다). 실패하면 고른 것은 화면에만 남는다 — 칩 '⚠' · [검수] 버튼 · 판정 줄에 남기고
        // 다음에 고를 때 · [검수] → 다시 저장 · 영상을 내릴 때 · 창을 닫을 때 다시 쓴다(파일은 늘 통째로 쓰니 한 번 성공하면 앞의 것도 다 들어간다).
        // 예전엔 상태바 한 줄뿐이라 칩·진행률이 저장된 것과 같았고 다음 문구에 덮였다 (2026-12-13 UI/UX 리뷰 P1)
        private string? _reviewSaveError;
        // 지금 선언돼 있는 유고 후보(끝 행이 아직 없는 것)의 추적 번호 → 그 행의 검수. 나란히 선 다른 차가 같은 검수를 나눠 쓰지 않게 본다(ReviewStore.PickFor 의 busy).
        // [비우기]로 행이 사라져도 후보는 선언된 채라 그대로 둔다 — 영상을 열 때 · 내릴 때만 비운다
        private readonly Dictionary<int, ReviewMark> _openCandidates = [];
        // [UI] 보이는 프레임의 추적 구간 첫 번호(Tracker.SessionFirstId — 재생 루프가 행을 넣는 디스패치에서 넘긴다). 이 번호 이상인 후보끼리는 번호가 다르면 다른 차다 —
        // 같은 구간에서 다른 번호의 후보가 받은 검수는 잇지 않는다 (ReviewStore.HeldByOtherTracks — 2026-12-21 일곱째 리뷰 47번)
        private int _trackSessionFirst = 1;

        // ---------- 열기 · 내리기 ----------

        // 영상을 연 직후 (LoadRoi 옆). 못 읽으면 빈 기록으로 시작하고 사유를 돌려준다 — 읽지 못한 원본은 덮어쓰지 않게 지킨다 (2026-12-18 리뷰 1번 — RecordFile):
        //   내용이 틀린 파일: .bad 로 복사해 두고 빈 기록으로(고르면 저장이 덮어쓴다 — 구역 파일과 같다). 복사가 안 됐으면 저장 직전에 다시 남겨 보고, 못 남기면 저장이 실패한다
        //   열지 못한 파일(다른 프로그램이 잠금 · 권한): 내용은 멀쩡할 수 있다 — 그대로 두고 고르기 직전에 다시 읽어 본다(RetryUnreadReview)
        private string? LoadReview(string videoPath)
        {
            string path = ReviewStore.PathFor(videoPath);
            string? warn = null;
            _openCandidates.Clear();
            try { _review = ReviewStore.Load(path); }
            catch (Exception ex)   // 검수는 부가 기능 — 못 읽어도 영상 열기를 막지 않는다
            {
                bool locked = ex is IOException or UnauthorizedAccessException;
                _review = !locked && RecordFile.KeepAsBad(path, out _) ? ReviewStore.Empty(path) : ReviewStore.Unread(path);
                warn = $"검수 파일을 읽지 못했습니다 ({Path.GetFileName(path)}): {ex.Message}" + (locked ? " — 파일은 그대로 두고, 고를 때 다시 읽어 봅니다" : "");
            }
            _reviewSaveError = null;
            _shownFrameMs = double.NaN;
            UpdateReviewUi();
            return warn;
        }

        // 소스를 내릴 때 (ClearRoi 옆) — 기록은 이미 파일에 있다. 저장이 실패한 채면 내리기 전에 한 번 더 쓴다
        private void ClearReview()
        {
            if (_review != null && FlushReview() is { } why)
                AddDropNote($"검수를 저장하지 못한 채 영상을 내렸습니다 ({Path.GetFileName(_review.FilePath)}): {why}");
            _review = null;
            _openCandidates.Clear();
            _reviewSaveError = null;
            _shownFrameMs = double.NaN;
            _replayItem = null;
            HideReviewStrip();
            SetMarkMode(false);
            UpdateReviewUi();
        }

        // ---------- 로그 행에 검수 잇기 (MainWindow.Events.cs 가 부른다) ----------

        // 새 행이 로그에 들어왔다. 유고 후보면 같은 후보(시크 뒤 다시 선언된 것 · 지난번에 고른 것)의 검수를 잇고, 없으면 검수 전인 새 검수를 단다(고르기 전엔 파일에 안 쓴다)
        private void AttachReviewTo(EventListItem item)
        {
            if (item.Event.Kind == ZoneEventKind.IncidentEnd) _openCandidates.Remove(item.Event.TrackId);   // 그 후보가 끝났다 — 다시 선언되는 같은 차가 검수를 이을 수 있다
            if (!item.Reviewable) return;
            _reviewRows.Add(item);
            if (item.Review != null) return;   // 사용자 표시 — 만들 때 달았다
            var e = item.Event;
            if (e.Kind != ZoneEventKind.Incident || e.Box == null) return;   // 자리를 모르면 기록할 수 없다 (칩은 '검수 전'으로 남고 누르면 사유)
            // 이 프레임의 다른 차량 박스 (FrameBoxes 는 같은 디스패치에서 이 프레임의 박스로 바뀐 뒤다 — 재생 루프)
            double fw = FrameBoxes.FrameWidth, fh = FrameBoxes.FrameHeight;
            NormBox[] others = fw >= 1 && fh >= 1
                ? FrameBoxes.Dets.Where(d => d.TrackId > 0 && d.TrackId != e.TrackId && DuplicateBoxes.GroupOf(d.Label) == "vehicle").Select(d => NormBox.Of(d, fw, fh)).ToArray()
                : [];
            item.OtherBoxes = others;   // 열 때 읽지 못한 파일을 다시 읽어 이을 때도 같은 것으로 고른다 (RetryUnreadReview)
            // 같은 추적 구간에서 다른 번호의 후보가 받은 검수도 잇지 않는다 — 끝난 후보 옆에 선언된 차가 그 검수를 이어 한쪽을 고르면 다른 쪽 행도 바뀌었다
            // (2026-12-21 일곱째 리뷰 47번). 선언돼 있는 후보의 것(_openCandidates)도 그대로 본다 — 다시 보는 동안 끝난 후보는 끝 행 없이 구간이 바뀔 수 있다
            var held = ReviewStore.HeldByOtherTracks(e, _reviewRows.Select(r => (r.Event, r.Review)), _trackSessionFirst);
            var m = ReviewStore.PickFor(e, _reviewRows.Select(r => r.Review).Concat(_review?.Marks ?? []),
                                        busy: r => held.Contains(r) || _openCandidates.Any(kv => kv.Key != e.TrackId && ReferenceEquals(kv.Value, r)), others)
                 ?? new ReviewMark
                 {
                     Src = ReviewMark.SrcCandidate,
                     Ms = e.Ms,
                     FromMs = Math.Max(0, e.Ms - e.DwellMs),
                     Box = e.Box,
                     Track = e.TrackId,
                     Label = e.Label,
                     View = e.View,
                 };
            item.AttachReview(m);
            _openCandidates[e.TrackId] = m;
        }

        // 로그를 비웠다 (소스 전환 · [비우기]) — 기록(파일)은 그대로
        private void ForgetReviewRows()
        {
            _reviewRows.Clear();
            _replayItem = null;
            HideReviewStrip();
        }

        // ---------- 고르기 ----------

        // 열 때 읽지 못한 검수 파일을 처음 고르기 직전에 다시 읽어 본다 — 잠금이 풀렸으면 읽은 기록으로 바꾸고(아직 고른 것이 없어 잃는 것이 없다) 화면의 후보 행에 지난 검수를 잇는다.
        // 아직 못 읽으면 그대로 둔다: 저장이 원본을 .bad 로 남긴 뒤에만 덮어쓰고, 못 남기면 '저장 실패'로 남는다(ReviewStore.Save). 기록을 바꾸는 길(고르기 · 놓친 사고 표시 · 검수 끝)의 맨 앞에서 부른다
        private void RetryUnreadReview()
        {
            if (_review is not { GuardsOriginal: true, Pristine: true } old) return;
            ReviewStore again;
            try { again = ReviewStore.Load(old.FilePath); }
            catch (Exception ex)
            {
                // 이제 열리는데 내용이 틀렸다 — .bad 로 남겼으면 빈 기록으로 덮어써도 된다. 아직 잠겨 있으면 계속 지킨다
                if (ex is not (IOException or UnauthorizedAccessException) && RecordFile.KeepAsBad(old.FilePath, out _)) _review = ReviewStore.Empty(old.FilePath);
                return;
            }
            _review = again;
            // 행들은 '검수 전'인 새 검수를 달고 있다 — 읽은 기록에 같은 후보가 있으면 그것으로 (같은 새 검수를 나눠 쓰던 행은 같은 것을 받고, 읽은 표시 하나는 한 차에만).
            // 선언할 때처럼 그 프레임의 다른 차 박스도 본다 — 예전엔 여기서만 빼고 골라, 옆 차 B 만 고른 파일을 먼저 선언된 A 가 가져갔다(A 를 고르면 B 의 기록이 덮였다 — 넷째 리뷰 28번)
            // 행마다 받은 것으로 바꾼다 — 같은 새 검수를 나눠 쓰던 행이라도 다른 차면 저마다 다른 것을 받는다(일곱째 리뷰 47번 — ReviewStore.Rematch)
            var rows = _reviewRows.Where(r => r.Event.Kind == ZoneEventKind.Incident && r.Review is { Role: null }).ToList();
            var kept = ReviewStore.Rematch(rows.Select(r => (r.Event, r.Review!, r.OtherBoxes)).ToList(), again.Marks);
            var openBefore = new Dictionary<int, ReviewMark>(_openCandidates);
            for (int i = 0; i < rows.Count; i++)
            {
                if (kept[i] is not { } k) continue;
                var fresh = rows[i].Review;
                rows[i].AttachReview(k);
                // 선언돼 있는 그 후보가 이 행의 새 검수를 들고 있으면 같이 (같은 새 검수를 다른 번호가 들고 있으면 그 번호의 행이 바꾼다)
                int track = rows[i].Event.TrackId;
                if (openBefore.TryGetValue(track, out var open) && ReferenceEquals(open, fresh)) _openCandidates[track] = k;
            }
            UpdateReviewUi();
            // 판정 줄도 다시 그린다 — 다시 본 후보의 행이 지난 검수를 이었으면 '이 후보는?'이 아니다 (일곱째 리뷰 48번 — 예전엔 행만 바뀌고 판정 줄은 물음으로 남았다)
            RefreshReviewStrip();
        }

        // role: normal · subject · responder · unsure, null = 지우기 (사용자 표시면 표시 자체를 지운다)
        private void SetReview(EventListItem item, string? role)
        {
            if (_review == null || !item.Reviewable || _leavingSource) return;   // 영상을 내리는 중엔 고르지 않는다 — 내리기 전 확인을 지난 뒤라 저장이 실패하면 묻지 못하고 잃는다
            // 누를 때 화면에 보이던 검수 — 다시 읽기로 바뀌기 전에 본다. 지우기(0)는 보이던 검수를 지우는 것이라, '검수 전'으로 보이던 후보에 누른 0 은 다시 읽어 이은
            // 지난 검수를 지우지 않는다(이은 것만 알린다 — 한 번 더 누르면 지운다). 예전엔 이은 검수를 곧바로 지워 파일에서 사라지거나(표시가 그것뿐이면 파일째) 했다 —
            // 메뉴의 [검수 지우기]는 그런 행에서 꺼져 있는데 키만 지나갔다 (2026-12-20 여섯째 리뷰 37번 — Test-Incident 10 마)
            string? shownRole = item.Review?.Role;
            RetryUnreadReview();   // 행의 검수가 읽은 기록의 것으로 바뀔 수 있다 — 그 뒤에 꺼낸다
            var m = item.Review;
            if (m == null)
            {
                Txt_Status.Text = "이 후보는 박스 자리를 몰라 검수를 기록할 수 없습니다";
                return;
            }
            string who = item.LabelText;
            if (role == null && m.Src != ReviewMark.SrcManual && shownRole == null)
            {
                if (m.Role != null) Txt_Status.Text = $"검수 파일을 다시 읽어 지난 검수를 이었습니다: {who} → {ReviewStore.RoleLongText(m.Role)} — 지우려면 한 번 더 0";
                return;
            }
            if (m.Src == ReviewMark.SrcManual && role == null)
            {
                _review.Remove(m);
                RemoveRowsOf(m);
                SaveReview($"놓친 사고 표시를 지웠습니다: {who}");
                return;
            }
            m.Role = role;
            if (role != null) _review.Add(m); else _review.Remove(m);
            foreach (var r in _reviewRows) if (ReferenceEquals(r.Review, m)) r.RefreshReview();
            SaveReview(role == null ? $"검수를 지웠습니다: {who}" : $"검수: {who} → {ReviewStore.RoleLongText(role)}", m);
        }

        // 사용자 표시를 지웠다 — 그 표시의 행을 로그에서 뺀다 (헤더 개수 · CSV 에서도)
        private void RemoveRowsOf(ReviewMark m)
        {
            foreach (var r in _reviewRows.Where(r => ReferenceEquals(r.Review, m)).ToList())
            {
                _reviewRows.Remove(r);
                _eventItems.Remove(r);
                if (_eventLog.Remove(r)) _eventCount--;
                if (ReferenceEquals(_stripItem, r)) HideReviewStrip();
            }
            UpdateEventPanel();
        }

        // 기록을 파일로 (고를 때마다). changed = 이번에 바뀐 표시 — 실패하면 그 칩에 ⚠ (지운 사용자 표시 · 검수 끝은 행이 없어 [검수] 버튼에만)
        private void SaveReview(string okText, ReviewMark? changed = null)
        {
            if (_review == null) return;
            try
            {
                _review.Save();
                _reviewSaveError = null;
                Txt_Status.Text = $"{okText} ({Path.GetFileName(_review.FilePath)})"
                    + (_review.KeptOriginalAsBad ? $" — 열 때 읽지 못한 파일은 {Path.GetFileName(_review.FilePath)}.bad 로 남겼습니다" : "");
            }
            catch (Exception ex)   // 이벤트 핸들러에서 새면 앱이 죽는다 — 고른 것은 화면에 남기고 '저장 안 됨'을 남긴다
            {
                _reviewSaveError = ex.Message;
                if (changed != null) changed.Unsaved = true;
                Txt_Status.Text = $"검수 저장 실패 ({Path.GetFileName(_review.FilePath)}): {ex.Message} — 고른 것은 아직 파일에 없습니다. [검수] → 다시 저장";
            }
            AfterReviewSave();
        }

        // 저장에 성공했으면 '저장 안 됨' 칩을 모두 거둔다 (파일을 통째로 쓰니 앞서 실패한 것도 이번에 들어갔다)
        private void AfterReviewSave()
        {
            if (_reviewSaveError == null && _review != null)
            {
                foreach (var m in _review.Marks) m.Unsaved = false;
                foreach (var r in _reviewRows) if (r.Review != null) r.Review.Unsaved = false;
            }
            foreach (var r in _reviewRows) r.RefreshReview();
            RefreshReviewStrip();
            UpdateReviewUi();
        }

        // 저장이 실패한 채 남은 기록을 한 번 더 쓴다 — 영상을 내리기 전 · 창을 닫기 전(ConfirmLeaveUnsaved · 묻는 창의 [다시 저장]). 다시 실패하면 사유 (실패가 없었으면 null)
        private string? FlushReview()
        {
            if (_review == null || _reviewSaveError == null) return null;
            try
            {
                _review.Save();
                _reviewSaveError = null;
                return null;
            }
            catch (Exception ex) { _reviewSaveError = ex.Message; return ex.Message; }   // 메뉴의 다시 저장 줄도 마지막 사유로
        }

        private static string? RoleForKey(Key k) => k switch
        {
            Key.D1 or Key.NumPad1 => "normal",
            Key.D2 or Key.NumPad2 => "subject",
            Key.D3 or Key.NumPad3 => "unsure",
            _ => null,
        };

        private static bool IsClearKey(Key k) => k is Key.D0 or Key.NumPad0;

        // 이벤트 목록에서 고른 행에 1 · 2 · 3 · 0 (MainWindow.Replay.cs 의 EventList_KeyDown 이 Enter 다음에 부른다).
        // 눌린 채 이어 오는 키(repeat — 키 반복)는 받지 않는다: 첫 0 이 '다시 읽어 지난 검수를 이었다'고 알리고 멈춘 뒤 반복된 0 이 그 검수를 곧바로 지웠다
        // (2026-12-21 일곱째 리뷰 48번 — Test-Incident 10 바). 반복도 처리한 것으로 돌려 목록이 글자 찾기로 다른 행을 고르지 않게 한다
        private bool HandleReviewKey(EventListItem it, Key key, bool repeat)
        {
            if (!it.Reviewable || Keyboard.Modifiers != ModifierKeys.None) return false;
            bool clear = IsClearKey(key);
            var role = RoleForKey(key);
            if (role == null && !clear) return false;
            if (repeat) return true;
            SetReview(it, clear ? null : role);
            return true;
        }

        // ---------- 행의 칩 메뉴 ----------

        private void Btn_EventReview_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button b || b.DataContext is not EventListItem it || _leavingSource) return;   // 영상을 내리는 중 (SetReview)
            EventList.SelectedItem = it;   // 숫자 키가 이 행에 가게
            string? role = it.Review?.Role;
            bool manual = it.Event.Kind == ZoneEventKind.UserMark;
            var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
            menu.Items.Add(ReviewMenuItem("1 · 정상 (오경보)", "Mnu_ReviewNormal", "OkBrush", role == "normal", () => SetReview(it, "normal")));
            menu.Items.Add(ReviewMenuItem("2 · 돌발 — 문제 차량", "Mnu_ReviewSubject", "DangerBrush", role is "subject" or "both", () => SetReview(it, "subject")));
            menu.Items.Add(ReviewMenuItem("돌발 — 출동 차량", "Mnu_ReviewResponder", "DangerBrush", role == "responder", () => SetReview(it, "responder")));
            menu.Items.Add(ReviewMenuItem("3 · 판단 보류", "Mnu_ReviewUnsure", "WarnBrush", role == "unsure", () => SetReview(it, "unsure")));
            menu.Items.Add(new Separator());
            var clear = ReviewMenuItem(manual ? "0 · 표시 지우기" : "0 · 검수 지우기", "Mnu_ReviewClear", "SubTextBrush", false, () => SetReview(it, null));
            clear.IsEnabled = manual || role != null;
            menu.Items.Add(clear);
            menu.IsOpen = true;
        }

        private static MenuItem ReviewMenuItem(string header, string id, string brushKey, bool isChecked, Action click)
        {
            var mi = new MenuItem { Header = header, IsChecked = isChecked, Foreground = RoiTheme.Res<Brush>(brushKey, Brushes.White) };
            AutomationProperties.SetAutomationId(mi, id);
            mi.Click += (_, _) => click();
            return mi;
        }

        // ---------- 판정 줄 ----------

        // 다시 보기가 끝나 멈췄다 (OnReplayEnded) — 그 후보를 묻는다
        private void ShowReviewStripFor(EventListItem? it)
        {
            if (it == null || _review == null || !_reviewRows.Contains(it) || it.Event.Kind != ZoneEventKind.Incident) return;
            _stripItem = it;
            ReviewStrip.Visibility = Visibility.Visible;
            RefreshReviewStrip();
        }

        private void HideReviewStrip()
        {
            _stripItem = null;
            ReviewStrip.Visibility = Visibility.Collapsed;
        }

        private void RefreshReviewStrip()
        {
            var it = _stripItem;
            if (it == null) return;
            var e = it.Event;
            bool hours = Math.Max(_durationMs, e.Ms) >= 3_600_000;
            Txt_ReviewQuestion.Inlines.Clear();
            Txt_ReviewQuestion.Inlines.Add(new Run(it.LabelText)
            {
                FontFamily = RoiTheme.Res<FontFamily>("MonoFont", new FontFamily("Consolas")),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = RoiTheme.Res<Brush>("DangerBrush", Brushes.IndianRed),
            });
            Txt_ReviewQuestion.Inlines.Add(new Run($" · 선언 {FormatTime(e.Ms, hours, true)} · 멈춤 {ReviewStore.FormatSeconds(e.DwellMs)}초")
            {
                Foreground = RoiTheme.Res<Brush>("SubTextBrush", Brushes.LightGray),
            });
            string? role = it.Review?.Role;
            Txt_ReviewQuestion.Inlines.Add(new Run(role == null ? " — 이 후보는?" : $" — {ReviewStore.RoleLongText(role)}"));
            if (it.Review?.Unsaved == true)
                Txt_ReviewQuestion.Inlines.Add(new Run(" · 저장 안 됨") { Foreground = RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod), FontWeight = FontWeights.SemiBold });
            Btn_ReviewClose.ToolTip = _reviewSaveError == null
                ? "판정 줄을 닫습니다 (Esc) — 고른 것은 이미 저장됐습니다"
                : "판정 줄을 닫습니다 (Esc) — ⚠ 검수를 저장하지 못했습니다. 고른 것은 화면에만 있습니다 ([검수] → 다시 저장)";
            SetStripActive(Btn_ReviewNormal, role == "normal", "ReviewOkBackBrush");
            SetStripActive(Btn_ReviewIncident, role is "subject" or "responder" or "both", "ReviewDangerBackBrush");
            SetStripActive(Btn_ReviewUnsure, role == "unsure", "ReviewWarnBackBrush");
            Btn_ReviewNext.IsEnabled = NextUnreviewed(it.Event.Ms, it) != null;
            Btn_ReviewNext.ToolTip = Btn_ReviewNext.IsEnabled
                ? "검수 전인 다음 유고 후보를 다시 봅니다 (선언 시각 순 — 끝이면 처음부터)"
                : "검수 전인 다른 유고 후보가 없습니다";
        }

        // 고른 값의 버튼은 그 색 바탕·테두리·굵게 (UIA 로는 ItemStatus '고름')
        private static void SetStripActive(Button b, bool on, string backKey)
        {
            if (on)
            {
                b.Background = RoiTheme.Res<Brush>(backKey, Brushes.Transparent);
                b.BorderBrush = b.Foreground;
                b.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                b.ClearValue(BackgroundProperty);
                b.ClearValue(BorderBrushProperty);
                b.ClearValue(FontWeightProperty);
            }
            AutomationProperties.SetItemStatus(b, on ? "고름" : "");
        }

        private void Btn_ReviewVerdict_Click(object sender, RoutedEventArgs e)
        {
            if (_stripItem == null) return;
            string role = sender == Btn_ReviewNormal ? "normal" : sender == Btn_ReviewUnsure ? "unsure" : "subject";
            SetReview(_stripItem, role);
        }

        private void Btn_ReviewNext_Click(object sender, RoutedEventArgs e)
        {
            var from = _stripItem;
            var next = NextUnreviewed(from?.Event.Ms ?? (double.IsNaN(_shownFrameMs) ? 0 : _shownFrameMs), from);
            if (next == null) { Txt_Status.Text = "검수 전인 유고 후보가 없습니다"; return; }
            ReplayRow(next);
        }

        private void Btn_ReviewClose_Click(object sender, RoutedEventArgs e) => HideReviewStrip();

        // 검수 전인 유고 후보 가운데 afterMs 뒤 첫 것 (없으면 처음부터 — except 는 빼고). 같은 검수를 나눠 쓰는 행은 처음 것 하나로
        private EventListItem? NextUnreviewed(double afterMs, EventListItem? except)
        {
            var seen = new HashSet<ReviewMark>();
            var cands = new List<EventListItem>();
            foreach (var r in _reviewRows)
                if (r.Event.Kind == ZoneEventKind.Incident && r.Review is { Role: null } m && seen.Add(m) && !ReferenceEquals(m, except?.Review))
                    cands.Add(r);
            cands.Sort((a, b) => a.Event.Ms.CompareTo(b.Event.Ms));
            return cands.FirstOrDefault(r => r.Event.Ms > afterMs) ?? cands.FirstOrDefault();
        }

        // 그 행을 골라 보이고 다시 본다. 목록에서 밀려난 행(로그 · 검수 행엔 남아 있다)이면 먼저 목록 맨 위에 되살린다 — 예전엔 보이는 행일 때만 골라,
        // 밀려난 후보를 [검수] → '검수 전 후보 다시 보기'로 보면 앞서 골라 둔 다른 행이 고른 채 남아 목록에서 누른 숫자가 그 행으로 갔다 (2026-12-21 일곱째 리뷰 49번 — Test-Incident 14)
        private void ReplayRow(EventListItem it)
        {
            EnsureRowShown(it);
            if (_eventItems.Contains(it))
            {
                EventList.SelectedItem = it;
                EventList.ScrollIntoView(it);
            }
            StartReplay(it);
        }

        // ---------- [검수] 버튼 ----------

        private void Btn_Review_Click(object sender, RoutedEventArgs e)
        {
            if (_review == null || _leavingSource) return;
            var menu = new ContextMenu { PlacementTarget = Btn_Review, Placement = PlacementMode.Bottom };

            var mark = new MenuItem { Header = "놓친 사고 표시 — 멈춘 화면에서 차를 누름", IsChecked = _markMode };
            AutomationProperties.SetAutomationId(mark, "Mnu_ReviewMark");
            string? why = MarkBlockedWhy();
            mark.IsEnabled = _markMode || why == null;
            mark.ToolTip = _markMode ? "표시를 그만둡니다 (Esc)"
                : why ?? "규칙이 후보로 내지 않은 사고 차를 누르면 '돌발'로 기록합니다 (박스 밖을 누르면 그 자리를 점으로). 여러 대를 잇달아 누를 수 있고 Esc 로 그만둡니다";
            mark.Click += (_, _) => SetMarkMode(!_markMode);
            menu.Items.Add(mark);

            var next = new MenuItem { Header = "검수 전 후보 다시 보기" };
            AutomationProperties.SetAutomationId(next, "Mnu_ReviewNext");
            var target = NextUnreviewed(double.IsNaN(_shownFrameMs) ? 0 : _shownFrameMs, null);
            next.IsEnabled = target != null && !_sahiBusy;
            next.ToolTip = target != null ? "지금 위치 뒤의 검수 전인 유고 후보를 다시 봅니다 — 끝나면 판정 줄에서 고릅니다" : "이 로그엔 검수 전인 유고 후보가 없습니다";
            next.Click += (_, _) => { if (target != null) ReplayRow(target); };
            menu.Items.Add(next);

            menu.Items.Add(new Separator());
            var done = new MenuItem { Header = "검수 끝 — 표시 안 한 차는 모두 '아님'", IsChecked = _review.Done };
            AutomationProperties.SetAutomationId(done, "Mnu_ReviewDone");
            done.ToolTip = _review.Done
                ? "누르면 검수 끝을 거둡니다 — 표시 안 한 차는 다시 '모름'(학습에서 뺌)"
                : "이 영상을 끝까지 보고 놓친 사고도 다 표시했으면 누르세요 — 표시 안 한 차를 학습에서 '아님'으로 씁니다(평소 영상도 '아님' 영상이 된다). 그 전엔 '모름'";
            done.Click += (_, _) => ToggleReviewDone();
            menu.Items.Add(done);

            menu.Items.Add(new Separator());
            if (_reviewSaveError != null)
            {
                var retry = new MenuItem
                {
                    Header = $"⚠ 저장 실패 — 다시 저장 ({Path.GetFileName(_review.FilePath)})",
                    Foreground = RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod),
                    ToolTip = $"마지막 저장이 실패했습니다: {_reviewSaveError}\n고른 것은 화면에만 있습니다 — 누르면 다시 씁니다",
                };
                AutomationProperties.SetAutomationId(retry, "Mnu_ReviewRetry");
                retry.Click += (_, _) => SaveReview("검수를 다시 저장했습니다");
                menu.Items.Add(retry);
            }
            else
            {
                bool saved = File.Exists(_review.FilePath);
                var info = new MenuItem { Header = saved ? $"저장: {Path.GetFileName(_review.FilePath)}" : "저장할 검수가 아직 없습니다", IsEnabled = false };
                AutomationProperties.SetAutomationId(info, "Mnu_ReviewFile");
                menu.Items.Add(info);
            }
            menu.IsOpen = true;
        }

        private void ToggleReviewDone()
        {
            if (_review == null) return;
            // 누른 뜻은 메뉴에 보이던 것의 반대다 — 다시 읽기 전에 정한다. 읽지 못한 채 '검수 전'으로 보이던 파일이 다시 읽어 보니 검수 끝이면 그대로 검수 끝
            // (예전엔 다시 읽은 값을 뒤집어 검수 끝을 거두고, 표시 없는 파일은 빈 기록이 되어 지워졌다 — 2026-12-19 넷째 리뷰 29번)
            bool done = !_review.Done;
            RetryUnreadReview();
            _review.Done = done;
            SaveReview(_review.Done ? "검수 끝 — 표시 안 한 차는 '아님'으로 기록" : "검수 끝을 거뒀습니다 — 표시 안 한 차는 '모름'");
        }

        // 헤더 [검수] 버튼 · 표시 모드 — 재생·SAHI·모드가 바뀔 때 (UpdateRoiUi 끝에서) 와 검수가 바뀔 때
        private void UpdateReviewUi()
        {
            bool file = _mode == SourceMode.File && _review != null;
            if (_markMode && MarkBlockedWhy() != null) SetMarkMode(false);
            if (file && _isPlaying) HideReviewStrip();   // 재생하면(다음 후보 다시 보기 포함) 판정 줄을 닫는다 — 다시 보기가 끝나면 다시 뜬다

            var marks = new HashSet<ReviewMark>();
            foreach (var r in _reviewRows) if (r.Review != null) marks.Add(r.Review);
            int done = marks.Count(m => m.Role != null);
            Btn_Review.Content = marks.Count == 0 ? "검수" : $"검수 {done}/{marks.Count}";
            Btn_Review.IsEnabled = file && !_leavingSource;
            Ui.SetIsActive(Btn_Review, _markMode);
            bool allDone = _review?.Done == true;
            bool unsaved = file && _reviewSaveError != null;
            // 저장 실패가 가장 먼저 — 경고 · 호박색. 글자(검수 N/M — UIA 이름)는 그대로 둔다
            Ui.SetGlyph(Btn_Review, unsaved ? "" : allDone ? "" : "");   // 저장 실패면 경고, 검수 끝이면 체크, 아니면 깃발
            Ui.SetGlyphBrush(Btn_Review, RoiTheme.Res<Brush>(unsaved ? "WarnBrush" : allDone ? "OkBrush" : "AccentBrush", Brushes.LightSkyBlue));
            AutomationProperties.SetItemStatus(Btn_Review, unsaved ? "저장 실패" : allDone ? "검수 끝" : _markMode ? "놓친 사고 표시 중" : "");
            Btn_Review.ToolTip = !file ? "영상을 열면 유고 후보를 검수할 수 있습니다"
                : (unsaved ? $"⚠ 검수를 저장하지 못했습니다 — {_reviewSaveError}\n고른 것은 아직 파일에 없습니다. 메뉴의 [다시 저장]으로 다시 씁니다 (다음에 고를 때 · 영상을 바꿀 때 · 창을 닫을 때도 다시 씁니다)\n\n" : "")
                  + $"검수 — 유고 후보 행의 칩으로 정상 · 돌발 · 판단 보류를 고르고, 놓친 사고는 멈춘 화면에서 표시합니다. 영상 옆 {Path.GetFileName(_review!.FilePath)} 에 바로 저장됩니다 (학습용 정답 — experiments/PixelRule)"
                  + (marks.Count > 0 ? $"\n이 로그의 검수할 행 {marks.Count}개 중 {done}개를 골랐습니다" : "")
                  + (allDone ? "\n검수 끝 — 표시 안 한 차는 '아님'" : "");
        }

        // ---------- 놓친 사고 표시 ----------

        // 표시할 수 없는 까닭 (null = 할 수 있다) — 멈춘 파일의 한 장이 보이고 SAHI·구역 그리기·시크 대기 중이 아닐 때
        private string? MarkBlockedWhy() =>
            _mode != SourceMode.File || _review == null || _leavingSource ? "영상을 열면 표시할 수 있습니다"
            : _isPlaying ? "일시정지한 화면에서 표시합니다"
            : _sahiBusy ? "정밀 분석이 끝나면 표시할 수 있습니다"
            : SeekPending || double.IsNaN(_shownFrameMs) || FrameBoxes.FrameWidth <= 0 ? "화면이 나온 뒤 표시할 수 있습니다"
            : ZoneLayer.Drafting ? "구역을 다 그린 뒤 표시할 수 있습니다"
            : null;

        private void SetMarkMode(bool on)
        {
            if (on && MarkBlockedWhy() is { } why) { Txt_Status.Text = $"놓친 사고 표시: {why}"; return; }
            if (_markMode == on) return;
            _markMode = on;
            MarkLayer.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            MarkHint.Visibility = MarkLayer.Visibility;
            if (on) Txt_Status.Text = "놓친 사고 표시 — 멈춘 화면에서 그 차를 누르세요 (Esc: 그만)";
            UpdateRoiUi();   // 표시 중엔 구역 편집을 끈다 (그 끝에서 UpdateReviewUi — 여기서 _markMode 는 이미 바뀌어 다시 들어오지 않는다)
        }

        private void MarkLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (!_markMode || _review == null || MarkBlockedWhy() != null) return;
            double fw = FrameBoxes.FrameWidth, fh = FrameBoxes.FrameHeight;
            double s = Math.Min(MarkLayer.ActualWidth / fw, MarkLayer.ActualHeight / fh);
            if (!(s > 0)) return;
            var p = e.GetPosition(MarkLayer);
            // 영상은 칸 안에 Uniform 으로 가운데 — 레터박스(검은 띠)를 누르면 무시
            double nx = (p.X - (MarkLayer.ActualWidth - fw * s) / 2) / (fw * s);
            double ny = (p.Y - (MarkLayer.ActualHeight - fh * s) / 2) / (fh * s);
            if (nx < 0 || nx > 1 || ny < 0 || ny > 1) { Txt_Status.Text = "놓친 사고 표시: 영상 밖입니다 — 영상 안의 차를 누르세요"; return; }

            // 누른 자리를 덮는 박스 가운데 가장 작은 것 (큰 차 앞의 작은 차를 고를 수 있게)
            double px = nx * fw, py = ny * fh;
            Det? hit = null;
            foreach (var d in FrameBoxes.Dets)
                if (px >= d.X && px <= d.X + d.W && py >= d.Y && py <= d.Y + d.H && (hit == null || d.W * d.H < hit.Value.W * hit.Value.H))
                    hit = d;
            NormBox? box = hit is { } h ? NormBox.Of(h, fw, fh) : null;
            double t = _shownFrameMs;

            // 같은 프레임에서 같은 차를 또 누르면 새로 만들지 않고 그 행을 고른다
            RetryUnreadReview();   // 읽은 기록에 같은 표시가 이미 있을 수 있다
            var dup = _review.Marks.FirstOrDefault(m => m.Src == ReviewMark.SrcManual && Math.Abs(m.Ms - t) < 50
                && (box is { } b && m.Box is { } mb ? b.IoU(mb) >= 0.7 : box == null && m.Box == null && Math.Abs(m.X - nx) < 0.02 && Math.Abs(m.Y - ny) < 0.02));
            if (dup != null)
            {
                var row = _reviewRows.FirstOrDefault(r => ReferenceEquals(r.Review, dup)) ?? AddUserMarkRow(dup);
                SelectLogRow(row);
                Txt_Status.Text = $"이미 표시한 차입니다: {row.LabelText}";
                return;
            }

            var mark = new ReviewMark
            {
                Src = ReviewMark.SrcManual,
                Ms = t,
                Box = box,
                X = nx,
                Y = ny,
                Track = hit?.TrackId ?? 0,
                Label = hit?.Label ?? "",
                Role = "subject",   // 놓친 사고 = 돌발(문제 차량) — 칩으로 바꿀 수 있다
            };
            _review.Add(mark);
            var item = AddUserMarkRow(mark);
            SelectLogRow(item);
            SaveReview($"놓친 사고 표시: {item.LabelText} · {FormatTime(t, Math.Max(_durationMs, t) >= 3_600_000, true)} — 돌발", mark);
        }

        // 사용자 표시를 로그 행으로 (찍었을 때 · 저장된 표시를 재생이 지날 때). 구역은 발 위치(박스 아래 가운데, 점이면 그 자리)를 덮는 가장 작은 구역 — 무시 구역은 뺀다
        private EventListItem AddUserMarkRow(ReviewMark m)
        {
            double fx = m.Box is { } b ? (b.X1 + b.X2) / 2 : m.X;
            double fy = m.Box is { } b2 ? b2.Y2 : m.Y;
            // 화면 끝에 걸친 박스의 발(1.0)은 어떤 구역에도 들지 않는다 — 감지기와 같은 식으로 가장자리 화소 가운데로 (RoiGeometry.Foot)
            double fw = FrameBoxes.FrameWidth, fh = FrameBoxes.FrameHeight;
            if (fw >= 1 && fh >= 1) (fx, fy) = RoiGeometry.Foot(fx * fw, fy * fh, fw, fh);
            var zone = ZoneLayer.VisibleZones
                .Where(z => z.Kind != RoiKind.Ignore && z.Contains(fx, fy))
                .OrderBy(z => RoiGeometry.Area(z.Points))
                .FirstOrDefault();
            var ev = new ZoneEvent(ZoneEventKind.UserMark, m.Ms, m.Track, m.Label, zone?.Id ?? 0, zone?.Kind ?? RoiKind.Lane) { Box = m.Box };
            var item = new EventListItem(ev);
            item.AttachReview(m);
            AddZoneEventRow(item);
            UpdateEventPanel();
            return item;
        }

        private void SelectLogRow(EventListItem it)
        {
            if (!_eventsExpanded) { _eventsExpanded = true; UpdateEventPanel(); }
            EnsureRowShown(it);
            if (!_eventItems.Contains(it)) return;
            EventList.SelectedItem = it;
            EventList.ScrollIntoView(it);
        }

        // 목록(최근 s_maxEventRows 행)에서 밀려난 검수 행을 맨 위에 다시 보인다 — 로그(_eventLog · 헤더 개수 · CSV)는 그대로. 밀려난 행도 검수 행(_reviewRows)으로 남아 있어
        // '이미 행이 있다'로 보고 다시 넣지 않았다: 표시한 프레임으로 와도, 화면에서 그 차를 다시 눌러도 목록엔 없었다 (2026-12-20 여섯째 리뷰 45번 — Test-Incident 13)
        private void EnsureRowShown(EventListItem it)
        {
            if (_eventItems.Contains(it) || !_eventLog.Contains(it)) return;
            _eventItems.Insert(0, it);
            if (_eventItems.Count > s_maxEventRows) _eventItems.RemoveAt(_eventItems.Count - 1);
        }

        // [UI] 재생 루프가 프레임을 내보냈다 (같은 디스패치) — 화면의 시각을 기억하고, 저장된 사용자 표시를 재생이 지나면 그 행을 로그에 넣는다
        // (유고 후보가 다시 선언되는 것처럼 — 다시 열어 재생하면 지난번 표시가 보인다). 다시 보는 동안은 로그에 쌓지 않는다(다시 보기와 같은 규칙).
        // jumped = 이 프레임이 시크로 온 것(재생 루프가 실제로 건 시크 — 한 장 보기 포함): 건너뛴 구간의 표시는 넣지 않고 이 프레임에 찍은 표시만 넣는다(ReviewStore.ManualMarksDue).
        // 예전엔 앞 프레임과의 시간 차(1.5초)로 시크를 짐작해, 프레임 간격이 긴 영상(화면 녹화)에선 지나간 표시가 빠지고 옮겨 간 프레임 · 첫 프레임의 표시는 안 보였다(2026-12-18 리뷰 9번)
        private void NoteShownFrame(double posMs, bool replaying, bool jumped)
        {
            double prev = _shownFrameMs;
            _shownFrameMs = posMs;
            if (_review == null || replaying) return;
            foreach (var m in _review.ManualMarksDue(prev, posMs, jumped).ToList())
            {
                var row = _reviewRows.FirstOrDefault(r => ReferenceEquals(r.Review, m));
                if (row == null) AddUserMarkRow(m);
                else EnsureRowShown(row);   // 목록에서 밀려났으면 다시 보인다
            }
        }

        // 창 어디서든: 놓친 사고 표시 중 Esc 로 그만, 판정 줄이 떠 있으면 1 · 2 · 3 · 0 · Esc (목록이 먼저 처리한 키는 오지 않는다)
        private void Window_ReviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.Escape && _markMode) { SetMarkMode(false); Txt_Status.Text = "놓친 사고 표시를 그만뒀습니다"; e.Handled = true; return; }
            if (_stripItem == null || ReviewStrip.Visibility != Visibility.Visible) return;
            if (e.Key == Key.Escape) { HideReviewStrip(); e.Handled = true; return; }
            if (Keyboard.FocusedElement is TextBox) return;
            e.Handled = HandleReviewKey(_stripItem, e.Key, e.IsRepeat);
        }
    }
}
