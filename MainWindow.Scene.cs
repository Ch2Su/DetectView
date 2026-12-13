using System.Windows;

namespace DetectView
{
    /// <summary>
    /// 화면 전환 감지의 화면 쪽 (2026-11-03). 감지·추적기 연결과 배지 종류(SceneBadgeKind)는 AnalysisPipeline.cs, 알고리즘은 SceneChange.cs.
    /// 배지는 영상 칸 오른쪽 위(왼쪽 위는 검출 범례) — 사용자가 시안 셋(영상 위 배지 · 상태바 문구만 · 표시 없음) 중 배지를 골랐다.
    /// 앱 안 영상(파일)에서만 쓴다 — HUD 는 바탕화면 전체라 창이 바뀔 때마다 화면이 달라져 전환 감지와 맞지 않는다
    /// </summary>
    public partial class MainWindow
    {
        private SceneBadgeKind _sceneBadge;
        private string _sceneBadgeText = "";

        // UI 스레드에서만. 같은 상태면 건드리지 않는다 (프레임마다 부른다). 글자 앞 ● 는 상태점과 같은 말투
        private void ShowSceneBadge(SceneBadgeKind kind, string? viewText = null)
        {
            // 같은 종류라도 뷰 글자가 바뀌면(V2 → V3) 다시 쓴다
            if (kind == _sceneBadge && (kind != SceneBadgeKind.Changed || (viewText ?? "") == _sceneBadgeText)) return;
            bool movingChanged = (kind is SceneBadgeKind.Moving or SceneBadgeKind.Blank) != (_sceneBadge is SceneBadgeKind.Moving or SceneBadgeKind.Blank);
            _sceneBadge = kind;
            _sceneBadgeText = viewText ?? "";
            if (movingChanged) UpdateRoiUi();   // 움직이는 동안은 구역 편집을 막는다
            if (kind == SceneBadgeKind.None)
            {
                SceneBadge.Visibility = Visibility.Collapsed;
                return;
            }
            (string text, string brush) = kind switch
            {
                SceneBadgeKind.Moving => ("● 화면 이동 중", "WarnBrush"),
                SceneBadgeKind.Blank => ("● 화면 끊김", "WarnBrush"),
                SceneBadgeKind.UnknownView => ("● 뷰를 알 수 없음", "WarnBrush"),
                _ => (string.IsNullOrEmpty(viewText) ? "● 화면 전환 · 번호 새로 매김" : "● " + viewText, "AccentBrush"),
            };
            Txt_SceneBadge.Text = text;
            Txt_SceneBadge.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
            SceneBadge.Visibility = Visibility.Visible;
        }
    }
}
