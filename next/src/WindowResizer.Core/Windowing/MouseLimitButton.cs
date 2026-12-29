using WindowResizer.Core.Overlay;

namespace WindowResizer.Core.Windowing;

/// <summary>
/// 마우스 제한을 한 번 클릭으로 푸는 단추를 어디에 둘지(순수). 제한이 걸리면 커서가 창 밖으로 못 나가므로 단추는
/// 반드시 제한 영역 안에, 화면에 보이는 자리에 있어야 한다. 좌표는 물리 픽셀이다.
/// </summary>
public static class MouseLimitButton
{
    /// <summary>제한 영역이 이보다 작으면 단추를 누를 자리가 없다 - 그런 창에는 제한을 걸지 않는다.</summary>
    public const int MinArea = 60;

    private const int RightInset = 12;

    /// <summary>제목 줄의 닫기 단추와 겹치지 않게 그 아래에 둔다.</summary>
    private const int TopInset = 56;

    public static bool Fits(PixelRect area) => area.Width >= MinArea && area.Height >= MinArea;

    /// <summary>창에서 한 모니터에 보이는 가장 큰 부분. 어디에도 안 보이면 null, 모니터를 못 읽었으면 창 그대로.</summary>
    public static PixelRect? VisibleArea(PixelRect window, IReadOnlyList<PixelRect> monitors)
    {
        if (monitors.Count == 0) return window;
        return monitors.Select(m => ScreenVisibility.Intersect(window, m))
            .Where(r => r is not null)
            .OrderByDescending(r => (long)r!.Value.Width * r.Value.Height)
            .FirstOrDefault();
    }

    /// <summary>오른쪽 위. 영역이 좁으면 왼쪽 위에 맞춰 넘친 쪽이 아니라 첫머리가 보이게 한다.</summary>
    public static ScreenPoint Place(PixelRect area, int width, int height)
    {
        var x = Math.Max(area.X, area.Right - width - RightInset);
        var y = Math.Max(area.Y, Math.Min(area.Y + TopInset, area.Bottom - height));
        return new ScreenPoint(x, y);
    }
}
