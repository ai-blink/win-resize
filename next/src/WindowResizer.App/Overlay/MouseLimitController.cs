using System.Windows.Threading;
using WindowResizer.Core.Windowing;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.App.Overlay;

/// <summary>
/// 마우스를 가둔 동안 그 창 안에 풀기 단추를 띄운다. 단추가 실제로 클릭을 받을 수 있을 때만 감시기에 확인을 보낸다 -
/// 화면이 멈췄거나 다른 창에 가려 누를 수 없으면 확인이 끊기고, 감시기가 스스로 가둠을 푼다.
/// </summary>
public sealed class MouseLimitController : IDisposable
{
    private readonly WindowGuard _guard;
    private readonly Func<string, string> _text;
    private readonly Win32Windows _windows = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
    private MouseLimitWindow? _window;

    public MouseLimitController(WindowGuard guard, Func<string, string> text)
    {
        _guard = guard;
        _text = text;
        _timer.Tick += (_, _) => Update();
        _timer.Start();
    }

    private void Update()
    {
        if (_guard.ConfinedArea is not { } area)
        {
            _window?.Hide();
            return;
        }

        if (_window is null)
        {
            _window = new MouseLimitWindow(_text);
            _window.ReleaseRequested += Release;
        }
        if (!_window.IsVisible) _window.Show();

        if (_windows.GetRect(_window.Handle) is not { } rect) return;
        var place = MouseLimitButton.Place(area, rect.Width, rect.Height);
        if (rect.X != place.X || rect.Y != place.Y) Win32Windows.MoveTo(_window.Handle, place.X, place.Y);

        // 갇힌 사용자의 유일한 출구일 수 있으니 다른 항상 위 창에 양보하지 않는다.
        if (!Win32Windows.ReceivesClicks(_window.Handle)) Win32Windows.RaiseTopmost(_window.Handle);
        if (Win32Windows.ReceivesClicks(_window.Handle)) _guard.ConfirmReleaseButton();
    }

    private void Release()
    {
        _guard.ReleaseMouse(GuardNoticeKind.ConstraintReleased);
        _window?.Hide();
    }

    public void Dispose()
    {
        _timer.Stop();
        _window?.Close();
        _window = null;
    }
}
