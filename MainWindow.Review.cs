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
        private string? _reviewDropNote;                        // 다시 써도 실패한 채 영상을 내렸다 — 다음 상태 문구에 붙인다 (LoadReview · ResetToIdle)

        // ---------- 열기 · 내리기 ----------

        // 영상을 연 직후 (LoadRoi 옆). 못 읽으면 빈 기록으로 시작하고 사유를 돌려준다 — 파일은 .bad 로 복사해 둔다(고르면 저장이 덮어쓴다 — 구역 파일과 같다)
        private string? LoadReview(string videoPath)
        {
            string path = ReviewStore.PathFor(videoPath);
            string? warn = null;
            try { _review = ReviewStore.Load(path); }
            catch (Exception ex)   // 검수는 부가 기능 — 못 읽어도 영상 열기를 막지 않는다
            {
                _review = ReviewStore.Empty(path);
                warn = $"검수 파일을 읽지 못했습니다 ({Path.GetFileName(path)}): {ex.Message}";
                try { File.Copy(path, path + ".bad", true); } catch { /* 복사 실패는 무시 — 사유는 이미 알렸다 */ }
            }
            _reviewSaveError = null;
            _shownFrameMs = double.NaN;
            UpdateReviewUi();
            if (TakeReviewDropNote() is { } dropped) warn = warn == null ? dropped : $"{dropped} · {warn}";
            return warn;
        }

        // 다시 써도 실패한 채 내린 영상의 사유 (한 번만 — 꺼내면 비운다). 다음 소스의 첫 상태 문구에 붙인다:
        // 파일은 LoadReview · 정지·열기 실패는 ResetToIdle · 카메라는 시작 문구. HUD 는 루프가 상태를 계속 고쳐 써서 꺼내지 않고 HUD 를 내릴 때까지 붙여 둔다 (UpdateHudStatus)
        private string? TakeReviewDropNote()
        {
            string? n = _reviewDropNote;
            _reviewDropNote = null;
            return n;
        }

        private string WithReviewDropNote(string status) => TakeReviewDropNote() is { } dropped ? $"{status} · {dropped}" : status;

        // 소스를 내릴 때 (ClearRoi 옆) — 기록은 이미 파일에 있다. 저장이 실패한 채면 내리기 전에 한 번 더 쓴다
        private void ClearReview()
        {
            if (_review != null && FlushReview() is { } why)
            {
                _reviewDropNote = $"검수를 저장하지 못한 채 영상을 내렸습니다 ({Path.GetFileName(_review.FilePath)}): {why}";
                Txt_Status.Text = _reviewDropNote;
            }
            _review = null;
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
            if (!item.Reviewable) return;
            _reviewRows.Add(item);
            if (item.Review != null) return;   // 사용자 표시 — 만들 때 달았다
            var e = item.Event;
            if (e.Kind != ZoneEventKind.Incident || e.Box == null) return;   // 자리를 모르면 기록할 수 없다 (칩은 '검수 전'으로 남고 누르면 사유)
            var m = _reviewRows.Select(r => r.Review).FirstOrDefault(r => r != null && ReviewStore.SameCandidate(r, e))
                 ?? _review?.Marks.FirstOrDefault(r => ReviewStore.SameCandidate(r, e))
                 ?? new ReviewMark
                 {
                     Src = ReviewMark.SrcCandidate,
                     Ms = e.Ms,
                     FromMs = Math.Max(0, e.Ms - e.DwellMs),
                     Box = e.Box,
                     Track = e.TrackId,
                     Label = e.Label,
                 };
            item.AttachReview(m);
        }

        // 로그를 비웠다 (소스 전환 · [비우기]) — 기록(파일)은 그대로
        private void ForgetReviewRows()
        {
            _reviewRows.Clear();
            _replayItem = null;
            HideReviewStrip();
        }

        // ---------- 고르기 ----------

        // role: normal · subject · responder · unsure, null = 지우기 (사용자 표시면 표시 자체를 지운다)
        private void SetReview(EventListItem item, string? role)
        {
            if (_review == null || !item.Reviewable) return;
            var m = item.Review;
            if (m == null)
            {
                Txt_Status.Text = "이 후보는 박스 자리를 몰라 검수를 기록할 수 없습니다";
                return;
            }
            string who = item.LabelText;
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
                Txt_Status.Text = $"{okText} ({Path.GetFileName(_review.FilePath)})";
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

        // 저장이 실패한 채 남은 기록을 한 번 더 쓴다 — 영상을 내리기 전 · 창을 닫기 전. 다시 실패하면 사유 (실패가 없었으면 null)
        private string? FlushReview()
        {
            if (_review == null || _reviewSaveError == null) return null;
            try
            {
                _review.Save();
                _reviewSaveError = null;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        private static string? RoleForKey(Key k) => k switch
        {
            Key.D1 or Key.NumPad1 => "normal",
            Key.D2 or Key.NumPad2 => "subject",
            Key.D3 or Key.NumPad3 => "unsure",
            _ => null,
        };

        private static bool IsClearKey(Key k) => k is Key.D0 or Key.NumPad0;

        // 이벤트 목록에서 고른 행에 1 · 2 · 3 · 0 (MainWindow.Replay.cs 의 EventList_KeyDown 이 Enter 다음에 부른다)
        private bool HandleReviewKey(EventListItem it, Key key)
        {
            if (!it.Reviewable || Keyboard.Modifiers != ModifierKeys.None) return false;
            if (RoleForKey(key) is { } role) { SetReview(it, role); return true; }
            if (IsClearKey(key)) { SetReview(it, null); return true; }
            return false;
        }

        // ---------- 행의 칩 메뉴 ----------

        private void Btn_EventReview_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button b || b.DataContext is not EventListItem it) return;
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

        // 그 행을 골라 보이고 다시 본다
        private void ReplayRow(EventListItem it)
        {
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
            if (_review == null) return;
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
            _review.Done = !_review.Done;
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
            Btn_Review.IsEnabled = file;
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
            _mode != SourceMode.File || _review == null ? "영상을 열면 표시할 수 있습니다"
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
            if (!_eventItems.Contains(it)) return;
            EventList.SelectedItem = it;
            EventList.ScrollIntoView(it);
        }

        // [UI] 재생 루프가 프레임을 내보냈다 (같은 디스패치) — 화면의 시각을 기억하고, 저장된 사용자 표시를 재생이 지나면 그 행을 로그에 넣는다
        // (유고 후보가 다시 선언되는 것처럼 — 다시 열어 재생하면 지난번 표시가 보인다). 다시 보는 동안은 로그에 쌓지 않는다(다시 보기와 같은 규칙)
        private void NoteShownFrame(double posMs, bool replaying)
        {
            double prev = _shownFrameMs;
            _shownFrameMs = posMs;
            if (_review == null || replaying || double.IsNaN(prev)) return;
            double step = posMs - prev;
            if (step <= 0 || step > 1500) return;   // 시크로 건너뛴 구간은 지나간 것이 아니다
            foreach (var m in _review.Marks)
                if (m.Src == ReviewMark.SrcManual && m.Ms > prev && m.Ms <= posMs && !_reviewRows.Any(r => ReferenceEquals(r.Review, m)))
                    AddUserMarkRow(m);
        }

        // 창 어디서든: 놓친 사고 표시 중 Esc 로 그만, 판정 줄이 떠 있으면 1 · 2 · 3 · 0 · Esc (목록이 먼저 처리한 키는 오지 않는다)
        private void Window_ReviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.Escape && _markMode) { SetMarkMode(false); Txt_Status.Text = "놓친 사고 표시를 그만뒀습니다"; e.Handled = true; return; }
            if (_stripItem == null || ReviewStrip.Visibility != Visibility.Visible) return;
            if (e.Key == Key.Escape) { HideReviewStrip(); e.Handled = true; return; }
            if (Keyboard.FocusedElement is TextBox) return;
            e.Handled = HandleReviewKey(_stripItem, e.Key);
        }
    }
}
