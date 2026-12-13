using System.Windows;

namespace DetectView
{
    /// <summary>
    /// 구역 · 검수 저장이 실패한 채 소스를 내리거나 창을 닫으려 할 때 묻는 창 (2026-12-13 시안 '저장하지 못한 채 닫기 · 영상 바꾸기' 안 1).
    /// <see cref="MainWindow"/> 의 ConfirmLeaveUnsaved 가 한 번 더 써 보고도 실패할 때만 띄운다.
    /// [다시 저장]이 되면 true(이어 간다) · [저장하지 않고 …]면 true 에 <see cref="Discarded"/> · [취소](Esc · 닫기 단추)면 false
    /// </summary>
    public partial class UnsavedDialog : Window
    {
        private readonly Func<UnsavedSaves> _retry;
        private int _failedRetries;

        /// <summary>사용자가 고친 것을 버리기로 했다 — 부르는 쪽은 내릴 때 다시 쓰지 않는다</summary>
        public bool Discarded { get; private set; }

        internal UnsavedDialog(string body, string discardLabel, UnsavedSaves saves, Func<UnsavedSaves> retry)
        {
            InitializeComponent();
            Txt_UnsavedBody.Text = body;
            Btn_UnsavedDiscard.Content = discardLabel;   // 문자열 그대로 — UIA 이름 (UI 테스트가 글자로 본다)
            _retry = retry;
            ShowSaves(saves);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            MainWindow.ApplyTitleBarTheme(this, "PopupColor");   // 제목 표시줄도 창 바탕색으로 (기본은 흰 제목 표시줄)
        }

        private void ShowSaves(UnsavedSaves s)
        {
            bool zones = s.ZoneWhy != null, review = s.ReviewWhy != null;
            Row_Zones.Visibility = zones ? Visibility.Visible : Visibility.Collapsed;
            Row_Review.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
            Row_Line.Visibility = zones && review ? Visibility.Visible : Visibility.Collapsed;
            Txt_UnsavedZones.Text = s.ZoneText ?? "";
            Txt_UnsavedZonesFile.Text = s.ZoneFile == null ? "" : System.IO.Path.GetFileName(s.ZoneFile);
            Txt_UnsavedZonesFile.ToolTip = s.ZoneFile;
            Txt_UnsavedReview.Text = s.ReviewText ?? "";
            Txt_UnsavedReviewFile.Text = s.ReviewFile == null ? "" : System.IO.Path.GetFileName(s.ReviewFile);
            Txt_UnsavedReviewFile.ToolTip = s.ReviewFile;

            // 사유는 보통 둘이 같다(같은 폴더) — 다를 때만 나눠 적는다
            string why = s.ZoneWhy != null && s.ReviewWhy != null && s.ZoneWhy != s.ReviewWhy
                ? $"사유: 구역 — {s.ZoneWhy} · 검수 — {s.ReviewWhy}"
                : $"사유: {s.ZoneWhy ?? s.ReviewWhy}";
            string tried = _failedRetries == 0 ? "방금 한 번 더 써 봤지만 실패했습니다" : $"[다시 저장]도 실패했습니다 ({_failedRetries}번)";
            Txt_UnsavedReason.Text = $"{why}\n{tried} — 영상 폴더에 쓸 권한이 없거나 다른 프로그램이 파일을 잡고 있을 수 있습니다. 고친 뒤 [다시 저장]을 누르세요.";
        }

        private void Retry_Click(object sender, RoutedEventArgs e)
        {
            var s = _retry();
            if (s.AllSaved) { DialogResult = true; return; }
            _failedRetries++;   // 창은 남고 사유 줄만 바뀐다 (한쪽만 써졌으면 그 줄은 사라진다)
            ShowSaves(s);
        }

        private void Discard_Click(object sender, RoutedEventArgs e)
        {
            Discarded = true;
            DialogResult = true;
        }
    }

    /// <summary>실패한 채 남은 저장을 다시 써 본 결과 — 아직 실패한 쪽만 사유(…Why)와 설명이 있다</summary>
    internal sealed record UnsavedSaves(string? ZoneWhy, string? ZoneText, string? ZoneFile, string? ReviewWhy, string? ReviewText, string? ReviewFile)
    {
        public bool AllSaved => ZoneWhy == null && ReviewWhy == null;
    }
}
