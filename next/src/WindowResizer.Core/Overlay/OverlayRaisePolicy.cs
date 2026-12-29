using WindowResizer.Core.Windowing;

namespace WindowResizer.Core.Overlay;

/// <summary>오버레이 버튼보다 위에 있는 다른 프로그램의 창 하나.</summary>
/// <param name="Yields">이 창에는 양보한다(<see cref="OverlayRaisePolicy.YieldsTo"/>).</param>
public readonly record struct CoveringWindow(PixelRect Rect, bool Yields);

/// <summary>
/// 가려진 오버레이 버튼을 맨 앞으로 다시 올릴지 정한다(순수). 주기적으로 무조건 올리면 화면 키보드와 메뉴를 덮고, 똑같이
/// 자기를 올리는 프로그램과 번갈아 깜박인다.
/// </summary>
public sealed class OverlayRaisePolicy
{
    /// <summary>연달아 이만큼 올려도 다시 가려지면 상대도 자기를 올리는 것이다 - 가림이 풀릴 때까지 물러난다.</summary>
    public const int MaxRaisesInARow = 3;

    private static readonly HashSet<string> YieldingClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "OSKMainClass",        // Windows 화면 키보드
        "IPTip_Main_Window",   // Windows 터치 키보드
        "#32768",              // 열려 있는 메뉴
    };

    private readonly Dictionary<nint, int> _raises = new();

    /// <summary>
    /// 양보할 창인가: 화면 키보드와 메뉴. 화면 키보드는 누를 때 활성 창을 뺏지 않아야 하므로 모두 "활성화 안 함" 창이다 -
    /// 이름을 모르는 화면 키보드와 안구 마우스 메뉴도 이 성질로 알아본다.
    /// </summary>
    public static bool YieldsTo(bool noActivate, string className) => noActivate || YieldingClasses.Contains(className);

    /// <param name="above">이 버튼보다 위에 있는 다른 프로그램의 창들.</param>
    public bool ShouldRaise(nint button, PixelRect rect, IEnumerable<CoveringWindow> above)
    {
        var covering = above.Where(w => Covers(w.Rect, rect)).ToList();
        if (covering.Count == 0)
        {
            _raises.Remove(button);
            return false;
        }
        if (covering.Any(w => w.Yields)) return false;

        var raises = _raises.GetValueOrDefault(button);
        if (raises >= MaxRaisesInARow) return false;
        _raises[button] = raises + 1;
        return true;
    }

    /// <summary>버튼의 4분의 1 이상을 가렸는가. 창의 보이지 않는 테두리가 스친 정도는 가린 것이 아니다.</summary>
    private static bool Covers(PixelRect window, PixelRect button) =>
        ScreenVisibility.Intersect(window, button) is { } hidden &&
        4L * hidden.Width * hidden.Height >= (long)button.Width * button.Height;
}
