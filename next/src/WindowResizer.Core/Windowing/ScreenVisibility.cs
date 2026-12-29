namespace WindowResizer.Core.Windowing;

/// <summary>창 자리가 지금 연결된 화면에서 보이고 잡을 수 있는가(순수). 모니터를 뺐거나 배치를 바꾸면 저장한 자리가 화면 밖이 된다.</summary>
public static class ScreenVisibility
{
    /// <summary>이만큼은 한 모니터 안에 걸쳐야 마우스로 잡아 옮길 수 있다. 창이 더 작으면 창 크기만큼.</summary>
    public const int MinVisibleWidth = 80;
    public const int MinVisibleHeight = 40;

    /// <summary>모니터를 하나도 못 읽었으면(<paramref name="monitors"/> 가 비었으면) 판단하지 않고 참이다 - 적용을 통째로 막지 않는다.</summary>
    public static bool IsReachable(PixelRect rect, IReadOnlyList<PixelRect> monitors) =>
        monitors.Count == 0 || monitors.Any(m =>
            Intersect(rect, m) is { } seen &&
            seen.Width >= Math.Min(rect.Width, MinVisibleWidth) &&
            seen.Height >= Math.Min(rect.Height, MinVisibleHeight));

    /// <summary>겹친 부분. 겹치지 않으면 null.</summary>
    public static PixelRect? Intersect(PixelRect a, PixelRect b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var width = Math.Min(a.Right, b.Right) - x;
        var height = Math.Min(a.Bottom, b.Bottom) - y;
        return width > 0 && height > 0 ? new PixelRect(x, y, width, height) : null;
    }
}
