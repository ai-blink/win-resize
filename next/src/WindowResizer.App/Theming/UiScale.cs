using System.Windows;
using WindowResizer.Core.Windowing;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.App.Theming;

/// <summary>
/// 화면 크기(설정 페이지, 75-250%). PyQt5 <c>ui_scale_manager.py</c> 395줄은 위젯 트리를 돌며 최소 크기, 여백, 스타일
/// 시트의 숫자를 다시 계산했다. WPF 는 창의 루트에 <c>ScaleTransform</c> 을 <c>LayoutTransform</c> 으로 걸면
/// 글자와 여백과 컨트롤이 함께 커지고 레이아웃도 그 크기로 다시 잡힌다 - 걸어 두기만 하면 된다.
///
/// 창은 <see cref="Attach"/> 로 한 번 등록한다. 창 크기와 최소 크기도 같은 비율로 따라가야 커진 내용이 잘리지 않는다. 다만 작업
/// 영역까지만 커지고, 그래도 모자라는 내용은 <see cref="ScaleHost"/> 의 스크롤로 닿는다.
/// 오버레이 버튼 창은 등록하지 않는다 - 버튼은 화면에서 누르기 쉬운 고정 크기(44 px)여야 한다.
/// </summary>
public static class UiScale
{
    public static double Factor { get; private set; } = 1.0;

    /// <summary>등록한 창이 모두 새 배율을 적용한 뒤가 아니라 배율이 바뀌자마자 불린다.</summary>
    public static event Action? Changed;

    public static void Set(double factor)
    {
        if (Math.Abs(Factor - factor) < 0.0001) return;
        Factor = factor;
        Changed?.Invoke();
    }

    public static void Attach(Window window)
    {
        var minWidth = window.MinWidth;
        var minHeight = window.MinHeight;
        var applied = 1.0;
        var moveWhenNormal = false;

        ScaleHost? host = null;
        if (window.Content is FrameworkElement root)
        {
            window.Content = null;
            window.Content = host = new ScaleHost { Content = root };
        }

        void Apply()
        {
            var ratio = Factor / applied;
            applied = Factor;

            host?.SetScale(Factor);

            // 최소 크기가 화면보다 크면 창을 줄일 수도, 닫기 단추에 닿을 수도 없다. 모자라는 내용은 ScaleHost 가 스크롤로 보여 준다.
            var smallest = SmallestWorkArea(window);
            window.MinWidth = Math.Min(minWidth * Factor, smallest.Width);
            window.MinHeight = Math.Min(minHeight * Factor, smallest.Height);

            // 창 크기는 지금 크기에 비율만 곱한다 - 사용자가 늘린 크기를 기본값으로 되돌리지 않는다.
            if (window.WindowState == WindowState.Normal)
            {
                var work = WorkArea(window);
                if (!double.IsNaN(window.Width)) window.Width = Math.Min(window.Width * ratio, work.Width);
                if (!double.IsNaN(window.Height)) window.Height = Math.Min(window.Height * ratio, work.Height);
                if (ratio != 1.0) KeepOnScreen(window);
            }
            else if (ratio != 1.0) moveWhenNormal = true;
        }

        void OnStateChanged(object? sender, EventArgs e)
        {
            if (!moveWhenNormal || window.WindowState != WindowState.Normal) return;
            moveWhenNormal = false;
            KeepOnScreen(window);
        }

        Apply();
        Changed += Apply;
        window.StateChanged += OnStateChanged;
        // 부모 창 가운데에 뜨는 창은 부모가 화면 끝에 있으면 밖으로 나갈 수 있다.
        window.Loaded += (_, _) => { if (window.WindowStartupLocation == WindowStartupLocation.CenterOwner) KeepOnScreen(window); };
        window.Closed += (_, _) => Changed -= Apply;
    }

    /// <summary>창이 작업 영역보다 크면 줄이고, 밖으로 나간 쪽은 안으로 밀어 넣는다. 아직 자리가 없는 창은 크기만 줄인다.</summary>
    public static void KeepOnScreen(Window window)
    {
        var work = WorkArea(window);
        if (window.Width > work.Width) window.Width = work.Width;
        if (window.Height > work.Height) window.Height = work.Height;
        var place = Inside(new Rect(
            double.IsNaN(window.Left) ? work.Left : window.Left, double.IsNaN(window.Top) ? work.Top : window.Top,
            Math.Max(window.Width, window.MinWidth), Math.Max(window.Height, window.MinHeight)), work);
        if (!double.IsNaN(window.Left) && window.Left != place.X) window.Left = place.X;
        if (!double.IsNaN(window.Top) && window.Top != place.Y) window.Top = place.Y;
    }

    /// <summary>사각형을 영역 안으로 민 왼쪽 위(순수). 영역보다 크면 왼쪽 위를 맞춘다 - 제목 줄이 보여야 한다.</summary>
    public static Point Inside(Rect window, Rect area) => new(
        Math.Max(area.Left, Math.Min(window.X, area.Right - window.Width)),
        Math.Max(area.Top, Math.Min(window.Y, area.Bottom - window.Height)));

    /// <summary>창이 놓인 모니터의 작업 영역(DIP). 아직 자리가 없으면 주 모니터.</summary>
    public static Rect WorkArea(Window window)
    {
        if (double.IsNaN(window.Left) || double.IsNaN(window.Top) || double.IsNaN(window.Width) || double.IsNaN(window.Height))
            return SystemParameters.WorkArea;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        return Dip(Win32Windows.WorkAreaAt(new PixelRect(
            (int)(window.Left * dpi.DpiScaleX), (int)(window.Top * dpi.DpiScaleY),
            (int)(window.Width * dpi.DpiScaleX), (int)(window.Height * dpi.DpiScaleY))), dpi) ?? SystemParameters.WorkArea;
    }

    /// <summary>모니터들 가운데 가장 작은 너비와 높이. 최소 크기는 창을 어느 모니터로 옮겨도 화면보다 커지지 않아야 한다.</summary>
    private static Size SmallestWorkArea(Window window)
    {
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        var areas = Win32Windows.WorkAreas().Select(a => Dip(a, dpi)!.Value).DefaultIfEmpty(SystemParameters.WorkArea).ToList();
        return new Size(areas.Min(a => a.Width), areas.Min(a => a.Height));
    }

    private static Rect? Dip(PixelRect? area, DpiScale dpi) => area is not { } r
        ? null
        : new Rect(r.X / dpi.DpiScaleX, r.Y / dpi.DpiScaleY, r.Width / dpi.DpiScaleX, r.Height / dpi.DpiScaleY);
}
