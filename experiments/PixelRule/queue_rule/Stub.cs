// Roi.cs 가 화면 식별의 ViewInfo 를 참조한다 — OpenCV 를 끌어오지 않으려고 같은 모양만 둔다
namespace DetectView { internal sealed record ViewInfo(int Id, byte[] RefJpeg); }
