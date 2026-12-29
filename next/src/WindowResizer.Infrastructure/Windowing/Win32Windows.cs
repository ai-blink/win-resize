using System.Runtime.InteropServices;
using System.Text;
using WindowResizer.Core.Profiles;
using WindowResizer.Core.Windowing;
using static WindowResizer.Infrastructure.Windowing.NativeMethods;

namespace WindowResizer.Infrastructure.Windowing;

/// <summary>열거된 최상위 창 하나.</summary>
public sealed record DesktopWindow(nint Handle, WindowInfo Info, uint ProcessId, PixelRect Rect, bool IsMaximized, bool IsMinimized);

/// <summary>화면에 보이는 항상 위 창 하나.</summary>
/// <param name="Yields">화면 키보드나 메뉴라서 오버레이 버튼이 양보할 창인가.</param>
public sealed record TopmostWindow(nint Handle, PixelRect Rect, bool IsOwn, bool Yields);

/// <summary>모니터 하나. 좌표는 물리 픽셀, 가상 데스크톱 기준.</summary>
public sealed record MonitorArea(string DeviceName, PixelRect Bounds, PixelRect WorkArea, bool IsPrimary);

/// <summary>
/// <see cref="IWindowOperations"/> 의 Win32 구현.
///
/// 모든 호출은 스레드 DPI 컨텍스트를 per-monitor v2 로 바꾼 채 한다. 그래야 어떤 호스트
/// (DPI 를 모르는 테스트 호스트 포함)에서 불려도 좌표가 물리 픽셀이다. 인식하지 않는 스레드는
/// 배율이 걸린 모니터에서 가상화된 좌표를 받는다 - 저장된 프로필과 단위가 어긋난다.
/// </summary>
public sealed class Win32Windows : IWindowOperations
{
    public bool IsWindow(nint window) => NativeMethods.IsWindow(window);

    public bool IsMaximized(nint window) => IsZoomed(window);

    public bool IsMinimized(nint window) => IsIconic(window);

    /// <summary>
    /// 아무 일도 하지 않는 메시지를 보내 답이 오는지 본다. <c>IsHungAppWindow</c> 는 5초가 지나야 참이라 그것만으로는 막 멈춘
    /// 창을 놓친다. 권한이 높은 창은 메시지를 막을 수 있는데, 그건 멈춘 것이 아니다.
    /// </summary>
    public bool IsResponding(nint window)
    {
        if (IsHungAppWindow(window)) return false;
        if (SendMessageTimeoutW(window, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, RespondTimeoutMs, out _) != 0) return true;
        return Marshal.GetLastPInvokeError() == ERROR_ACCESS_DENIED;
    }

    private const uint RespondTimeoutMs = 500;

    public PixelRect? GetRect(nint window)
    {
        using var _ = new DpiScope();
        return GetWindowRect(window, out var r) ? ToRect(r) : null;
    }

    /// <summary>
    /// <c>rcNormalPosition</c> 은 도구 창이 아니면 <b>작업 영역 좌표</b>다 - 작업 표시줄이 왼쪽/위에
    /// 있으면 화면 좌표와 그만큼 어긋난다. 창이 속한 모니터의 작업 영역 오프셋을 더해 화면 좌표로 바꾼다.
    /// 최소화된 창도 <c>MonitorFromWindow</c> 는 최소화 전 위치의 모니터를 돌려준다.
    /// </summary>
    public WindowPlacement? GetPlacement(nint window)
    {
        using var _ = new DpiScope();
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(window, ref p)) return null;

        var normal = ToRect(p.rcNormalPosition);
        if ((GetWindowLongPtr(window, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) == 0)
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            var monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
            if (monitor != 0 && GetMonitorInfoW(monitor, ref info))
            {
                normal = normal with
                {
                    X = normal.X + info.rcWork.Left - info.rcMonitor.Left,
                    Y = normal.Y + info.rcWork.Top - info.rcMonitor.Top,
                };
            }
        }
        return new WindowPlacement(normal, (p.flags & WPF_RESTORETOMAXIMIZED) != 0);
    }

    public bool Restore(nint window)
    {
        using var _ = new DpiScope();
        ShowWindow(window, SW_RESTORE);
        return !IsZoomed(window) && !IsIconic(window);
    }

    public bool Maximize(nint window)
    {
        using var _ = new DpiScope();
        ShowWindow(window, SW_SHOWMAXIMIZED);
        return IsZoomed(window);
    }

    public bool Minimize(nint window)
    {
        using var _ = new DpiScope();
        ShowWindow(window, SW_MINIMIZE);
        return IsIconic(window);
    }

    /// <summary>
    /// <c>MoveWindow</c> 의 BOOL 은 진짜 성공 여부다(<c>ShowWindow</c> 와 다르다).
    /// 창이 최소 크기를 강제하면 요청과 결과가 다를 수 있으므로 여기서는 사각형 일치를 요구하지 않는다.
    /// 일치 여부는 호출자가 <see cref="GetRect"/> 로 확인한다.
    /// </summary>
    public bool Move(nint window, PixelRect rect)
    {
        using var _ = new DpiScope();
        return MoveWindow(window, rect.X, rect.Y, rect.Width, rect.Height, true);
    }

    public bool SetTopmost(nint window, bool topmost)
    {
        using var _ = new DpiScope();
        SetWindowPos(window, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        var isTopmost = (GetWindowLongPtr(window, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        return isTopmost == topmost;
    }

    /// <summary>보이고 제목이 있는 최상위 창. 목록에 무엇을 숨길지는 이 계층의 결정이 아니다.</summary>
    public IReadOnlyList<DesktopWindow> EnumerateWindows()
    {
        using var _ = new DpiScope();
        var handles = new List<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) && GetWindowTextLengthW(hwnd) > 0) handles.Add(hwnd);
            return true;
        }, 0);

        var result = new List<DesktopWindow>(handles.Count);
        foreach (var hwnd in handles)
        {
            if (!GetWindowRect(hwnd, out var r)) continue;
            GetWindowThreadProcessId(hwnd, out var pid);
            var exePath = GetExecutablePath(pid);
            var info = new WindowInfo(
                Title: GetTitle(hwnd),
                ProcessName: exePath.Length > 0 ? Path.GetFileName(exePath) : "",
                ClassName: GetClassName(hwnd),
                ExecutablePath: exePath);
            result.Add(new DesktopWindow(hwnd, info, pid, ToRect(r), IsZoomed(hwnd), IsIconic(hwnd)));
        }
        return result;
    }

    /// <summary>창 목록에 보여 줄 창. 규칙은 PyQt5 USER_WINDOWS 필터(<see cref="WindowListFilter"/>).</summary>
    public IReadOnlyList<DesktopWindow> EnumerateUserWindows() =>
        EnumerateWindows().Where(w => WindowListFilter.IsUserWindow(w.Info, w.Rect)).ToList();

    public IReadOnlyList<PixelRect> GetMonitors() => EnumerateMonitors().Select(m => m.Bounds).ToList();

    public IReadOnlyList<MonitorArea> EnumerateMonitors()
    {
        using var _ = new DpiScope();
        return ReadMonitors();
    }

    /// <summary>
    /// 모니터마다 작업 영역. 물리 픽셀이 아니라 부른 스레드가 보는 좌표다 - 이 앱의 WPF 창 자리와 같은 단위라 창을 놓을 때 쓴다.
    /// </summary>
    public static IReadOnlyList<PixelRect> WorkAreas() => ReadMonitors().Select(m => m.WorkArea).ToList();

    /// <summary>사각형이 가장 많이 걸친 모니터의 작업 영역. 어디에도 안 걸치면 주 모니터, 모니터를 못 읽으면 null.</summary>
    public static PixelRect? WorkAreaAt(PixelRect window)
    {
        var monitors = ReadMonitors();
        if (monitors.Count == 0) return null;
        return monitors.OrderByDescending(m => Core.Windowing.ScreenVisibility.Intersect(window, m.Bounds) is { } seen ? (long)seen.Width * seen.Height : 0)
            .ThenByDescending(m => m.IsPrimary)
            .First().WorkArea;
    }

    private static List<MonitorArea> ReadMonitors()
    {
        var monitors = new List<MonitorArea>();
        EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref RECT _, nint _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfoW(monitor, ref info))
            {
                monitors.Add(new MonitorArea(
                    info.szDevice, ToRect(info.rcMonitor), ToRect(info.rcWork),
                    (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
            }
            return true;
        }, 0);
        return monitors;
    }

    /// <summary>
    /// 실행 파일 전체 경로. 권한이 부족하면(상승된 프로세스 등) 빈 문자열이다 -
    /// 그 창은 경로 매칭이 불일치가 된다. PyQt5 도 같다.
    /// </summary>
    public static string GetExecutablePath(uint processId)
    {
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == 0) return "";
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageNameW(process, 0, buffer, ref size) ? buffer.ToString(0, size) : "";
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>창에 닫기를 요청한다. 응답은 기다리지 않는다.</summary>
    public static bool RequestClose(nint window) => PostMessageW(window, WM_CLOSE, 0, 0);

    private static string GetTitle(nint hwnd)
    {
        var length = GetWindowTextLengthW(hwnd);
        var buffer = new StringBuilder(length + 1);
        GetWindowTextW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    /// <summary>
    /// 오버레이 창이 절대 활성화되지 않게 한다(PyQt5 <c>apply_no_activate_style</c>). 활성화되는 순간 "직전에 쓰던
    /// 창"이 오버레이 자신으로 바뀌어 엉뚱한 창에 프로필을 적용한다. WS_EX_TOOLWINDOW 는 작업 표시줄과 Alt+Tab
    /// 에서 감춘다. 성공하면 true(스타일을 다시 읽어 확인한다).
    /// </summary>
    public static bool MakeOverlayWindow(nint hwnd)
    {
        var style = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)style);
        var after = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        return (after & WS_EX_NOACTIVATE) != 0 && (after & WS_EX_TOOLWINDOW) != 0;
    }

    /// <summary>
    /// 창 메시지 훅(WPF <c>HwndSourceHook</c> 모양). 클릭으로 활성화하려는 <c>WM_MOUSEACTIVATE</c> 에 "활성화하지 않음"
    /// 으로 답한다. 2026-09-27 실측: WS_EX_NOACTIVATE 만 건 WPF 버튼을 누르자 이 앱의 본창이 전경으로 올라왔다 -
    /// 그러면 직전 창이 바뀌어 엉뚱한 창에 적용된다. 스타일과 이 훅을 두 겹으로 둔다(PyQt5 도 두 겹이었다).
    /// </summary>
    public static nint NoActivateHook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_MOUSEACTIVATE = 0x0021;
        const int MA_NOACTIVATE = 3;
        if (message != WM_MOUSEACTIVATE) return 0;
        handled = true;
        return MA_NOACTIVATE;
    }

    /// <summary>크기와 겹침 순서는 두고 왼쪽 위만 옮긴다. 좌표는 물리 픽셀이다.</summary>
    public static bool MoveTo(nint hwnd, int x, int y)
    {
        using var _ = new DpiScope();
        return SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>
    /// 항상 위 창들 가운데서도 맨 앞으로 올린다. 다른 항상 위 창이 활성화되면 그 창이 위로 올라가 오버레이가 가려진다.
    /// 크기, 자리, 활성 상태는 건드리지 않는다.
    /// </summary>
    public static bool RaiseTopmost(nint hwnd) =>
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);

    /// <summary>
    /// 보이는 항상 위 창을 위에서부터. 일반 창은 항상 위 창을 가릴 수 없어서 보지 않는다. 클릭이 통과하는 창(화면 효과)과
    /// 숨겨 둔 창(cloaked, Windows 입력 도구가 늘 이렇게 떠 있다)은 가린 것이 아니라 뺀다.
    /// </summary>
    public static IReadOnlyList<TopmostWindow> TopmostWindowsInOrder()
    {
        using var _ = new DpiScope();
        var own = (uint)Environment.ProcessId;
        var result = new List<TopmostWindow>();
        EnumWindows((hwnd, _) =>
        {
            var style = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            if ((style & WS_EX_TOPMOST) == 0 || (style & WS_EX_TRANSPARENT) != 0) return true;
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return true;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            result.Add(new TopmostWindow(hwnd, ToRect(r), pid == own,
                Core.Overlay.OverlayRaisePolicy.YieldsTo((style & WS_EX_NOACTIVATE) != 0, GetClassName(hwnd))));
            return true;
        }, 0);
        return result;
    }

    /// <summary>창 한가운데를 지금 누르면 이 창이 그 클릭을 받는가. 다른 창에 가렸거나 화면 밖이면 거짓이다.</summary>
    public static bool ReceivesClicks(nint hwnd)
    {
        using var _ = new DpiScope();
        if (!GetWindowRect(hwnd, out var r)) return false;
        var hit = WindowFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 });
        return hit != 0 && GetAncestor(hit, GA_ROOT) == hwnd;
    }

    /// <summary>마우스 커서 위치. 물리 픽셀 화면 좌표.</summary>
    public static (int X, int Y) GetCursorPosition()
    {
        using var _ = new DpiScope();
        return GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);
    }

    /// <summary>
    /// 지금 전경 창의 항상 위를 뒤집는다(PyQt5 <c>_toggle_always_on_top</c> 과 같이 프로필과 무관하다).
    /// 전경 창이 없으면 null. 결과의 <c>Topmost</c> 는 뒤집은 뒤 창이 실제로 그 상태인가가 아니라 요청한 상태다 -
    /// 실패하면 <c>Succeeded</c> 가 false 다.
    /// </summary>
    public static (string Title, bool Topmost, bool Succeeded)? ToggleForegroundTopmost()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0) return null;

        var wasTopmost = (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        var windows = new Win32Windows();
        var succeeded = windows.IsResponding(hwnd) && windows.SetTopmost(hwnd, !wasTopmost);
        return (GetTitle(hwnd), !wasTopmost, succeeded);
    }

    /// <summary>창 하나의 매칭 정보. 오버레이가 직전 창의 제목과 경로를 알려 줄 때 쓴다.</summary>
    public static WindowInfo DescribeWindow(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        var exePath = GetExecutablePath(pid);
        return new WindowInfo(GetTitle(hwnd), exePath.Length > 0 ? Path.GetFileName(exePath) : "", GetClassName(hwnd), exePath);
    }

    public static string GetClassNameOf(nint hwnd) => GetClassName(hwnd);

    private static string GetClassName(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassNameW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static PixelRect ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
}

/// <summary>스레드 DPI 인식을 잠시 per-monitor v2 로 바꾸고 원래대로 돌린다.</summary>
internal readonly struct DpiScope : IDisposable
{
    private readonly nint _previous;

    public DpiScope() => _previous = SetThreadDpiAwarenessContext(DpiAwarenessPerMonitorV2);

    public void Dispose()
    {
        if (_previous != 0) SetThreadDpiAwarenessContext(_previous);
    }
}
