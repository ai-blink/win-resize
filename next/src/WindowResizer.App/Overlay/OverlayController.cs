using System.Windows.Threading;
using WindowResizer.App.ViewModels;
using WindowResizer.Core.Overlay;
using WindowResizer.Core.Windowing;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.App.Overlay;

/// <summary>
/// 오버레이 버튼 창들의 주인(PyQt5 main_window 의 오버레이 부분). 두 원천만 따른다:
/// <list type="bullet">
/// <item>무엇을 띄울지 - 프로필의 <c>overlay_style.enabled</c>(<see cref="MainViewModel.Profiles"/>). 편집 창, 오버레이
///   페이지, 우클릭 닫기, 모두 닫기가 전부 프로필을 바꾸고, 여기는 그 목록에 맞춰 창을 만들거나 닫는다.</item>
/// <item>어떻게 - 전역 설정(<see cref="OverlayViewModel"/>). 감추기, 잠금, 발동 방식, 드웰 시간.</item>
/// </list>
/// 자리는 설정의 배치에서 가져오고, 없거나 지금 화면 밖이면 오른쪽 아래 계단식 기본 자리다(D-023).
/// </summary>
public sealed class OverlayController : IDisposable
{
    private readonly MainViewModel _main;
    private readonly ForegroundTracker _tracker;
    private readonly Func<string, string> _text;
    private readonly Win32Windows _windows = new();
    private readonly Dictionary<string, OverlayButtonWindow> _buttons = new();
    private OverlayToggleWindow? _toggle;
    private readonly DispatcherTimer _raiseTimer = new() { Interval = TimeSpan.FromMilliseconds(1000) };
    private readonly OverlayRaisePolicy _raisePolicy = new();
    private bool _disposed;

    public OverlayController(MainViewModel main, ForegroundTracker tracker, Func<string, string> text)
    {
        _main = main;
        _tracker = tracker;
        _text = text;
        _raiseTimer.Tick += (_, _) => RaiseAll();
        _raiseTimer.Start();
        _main.Overlay.Changed += OnSettingsChanged;
        _main.Overlay.ButtonPreview += OnPreview;
        Reconcile();
        SyncToggle();
    }

    public IReadOnlyCollection<OverlayButtonWindow> Buttons => _buttons.Values;

    /// <summary>감추기 스위치 창. 스위치를 띄우지 않는 설정이면 null.</summary>
    public OverlayToggleWindow? Toggle => _toggle;

    /// <summary>프로필 목록에 맞춘다. 있는 창은 고치고, 새로 켠 것은 만들고, 끈 것은 닫는다. 몇 번 불러도 같다.</summary>
    public void Reconcile()
    {
        if (_disposed) return;

        var wanted = _main.Overlay.Settings.Buttons.ToDictionary(b => b.Id);

        foreach (var id in _buttons.Keys.Where(id => !wanted.ContainsKey(id)).ToList())
        {
            _buttons[id].Close();
            _buttons.Remove(id);
        }

        foreach (var (id, model) in wanted)
        {
            var isNew = !_buttons.TryGetValue(id, out var button);
            button ??= Create(id);
            button.Configure(model.Name, model.Style, _main.Overlay.Settings);
            button.SetInfo(OverlayMenuInfo.Position(model, _text));
            if (isNew) Place(button);
        }
    }

    private OverlayButtonWindow Create(string id)
    {
        var button = new OverlayButtonWindow(id, _text);
        button.Triggered += OnTriggered;
        button.Moved += (b, point) => _main.Overlay.RememberPosition(b.ProfileId, point);
        button.EditRequested += b => _main.EditOverlayButton(b.ProfileId);
        button.OverwriteRequested += b => _main.OverwriteButtonPlace(b.ProfileId);
        button.DuplicateRequested += b => _main.Overlay.DuplicateButton(b.ProfileId);
        button.DeleteRequested += b => _main.DeleteOverlayButton(b.ProfileId);
        _buttons[id] = button;
        return button;
    }

    /// <summary>
    /// 띄우고 자리를 잡는다. 감춘 상태여도 한 번은 띄운다 - 그래야 창 핸들이 생겨 활성화 방지 스타일이 걸린다
    /// (PyQt5 와 같은 이유). 크기는 띄운 뒤에야 물리 픽셀로 알 수 있다.
    /// </summary>
    private void Place(OverlayButtonWindow button)
    {
        button.Show();
        var size = _windows.GetRect(button.Handle) ?? new PixelRect(0, 0, (int)button.Width, (int)button.Height);
        var monitors = _windows.EnumerateMonitors();

        var point = _main.Overlay.Settings.Layout.TryGetValue(button.ProfileId, out var saved) &&
                    OverlayPlacement.IsVisibleOn(saved, size.Width, size.Height, monitors.Select(m => m.Bounds))
            ? saved
            : OverlayPlacement.NextButton(
                (monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.First()).WorkArea,
                size.Width, size.Height, _buttons.Count - 1);

        Win32Windows.MoveTo(button.Handle, point.X, point.Y);
        if (point != saved) _main.Overlay.RememberPosition(button.ProfileId, point);
        if (_main.Overlay.Hidden) button.Hide();
    }

    private void OnTriggered(OverlayButtonWindow button)
    {
        var target = _tracker.Target;
        var title = target is { } hwnd ? Win32Windows.DescribeWindow(hwnd).Title : "";
        button.ShowFeedback(_main.ApplyButtonToWindow(button.ProfileId, target, title));
    }

    /// <summary>속성 창에서 고치는 값을 실제 버튼에 그대로 보인다. null 이면 저장된 값으로 되돌린다.</summary>
    private void OnPreview(string id, OverlayButton? preview)
    {
        if (_disposed || !_buttons.TryGetValue(id, out var window)) return;
        if (preview is null) Reconcile();
        else window.Configure(preview.Name, preview.Style, _main.Overlay.Settings);
    }

    private void OnSettingsChanged(string property)
    {
        if (property == nameof(OverlayViewModel.Hidden))
        {
            // 감추는 것은 프로필 버튼뿐이다. 스위치는 자기 자신을 숨기지 않는다 - 숨으면 다시 켤 방법이 없다.
            foreach (var button in _buttons.Values)
            {
                if (_main.Overlay.Hidden) button.Hide();
                else button.Show();
            }
        }
        else
        {
            Reconcile();
        }
        SyncToggle();
    }

    /// <summary>설정에 맞춰 스위치를 띄우거나 치우고, 그림(감춤 여부)과 잠금을 맞춘다. 몇 번 불러도 같다.</summary>
    private void SyncToggle()
    {
        if (_disposed) return;
        var settings = _main.Overlay.Settings;

        if (!settings.ToggleVisible)
        {
            if (_toggle is null) return;
            _toggle.Close();
            _toggle = null;
            return;
        }

        if (_toggle is null)
        {
            _toggle = new OverlayToggleWindow(_text);
            _toggle.Clicked += _ => _main.Overlay.Hidden = !_main.Overlay.Hidden;
            _toggle.Moved += (_, point) => _main.Overlay.RememberTogglePosition(point);
            // 스위치를 치우면 감춘 버튼도 다시 보인다(뷰모델이 처리). 여기서는 설정만 바꾼다.
            _toggle.CloseRequested += _ => _main.Overlay.ToggleVisible = false;
            _toggle.Configure(settings.Hidden, settings.Locked);
            PlaceToggle(_toggle);
            return;
        }
        _toggle.Configure(settings.Hidden, settings.Locked);
    }

    /// <summary>저장된 자리가 지금 화면에 있으면 거기, 아니면 오른쪽 아래 기본 자리(PyQt5 <c>_default_toggle_position</c>).</summary>
    private void PlaceToggle(OverlayToggleWindow toggle)
    {
        toggle.Show();
        var size = _windows.GetRect(toggle.Handle) ?? new PixelRect(0, 0, (int)toggle.Width, (int)toggle.Height);
        var monitors = _windows.EnumerateMonitors();
        var saved = _main.Overlay.Settings.TogglePosition;

        var point = saved is { } s && OverlayPlacement.IsVisibleOn(s, size.Width, size.Height, monitors.Select(m => m.Bounds))
            ? s
            : OverlayPlacement.DefaultToggle((monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.First()).WorkArea, size.Width, size.Height);

        Win32Windows.MoveTo(toggle.Handle, point.X, point.Y);
        if (saved != point) _main.Overlay.RememberTogglePosition(point);
    }


    /// <summary>
    /// 다른 항상 위 창이나 전체 화면 앱에 가려진 버튼과 스위치만 맨 앞으로 다시 올린다. 메뉴를 열었거나, 끌고 있거나, 화면에서
    /// 창을 고르는 동안은 쉰다. 화면 키보드에는 양보한다(<see cref="OverlayRaisePolicy"/>).
    /// </summary>
    private void RaiseAll()
    {
        if (_disposed) return;
        var handles = _buttons.Values.Where(b => b.IsVisible).Select(b => b.Handle).ToList();
        if (_toggle is { IsVisible: true }) handles.Add(_toggle.Handle);
        if (handles.Count == 0) return;
        if (_buttons.Values.Any(b => b.IsBusy) || _toggle is { IsBusy: true } ||
            System.Windows.Application.Current.Windows.OfType<WindowScreenPicker>().Any()) return;

        var order = Win32Windows.TopmostWindowsInOrder();
        foreach (var handle in handles)
        {
            if (_windows.GetRect(handle) is not { } rect) continue;
            var above = order.TakeWhile(w => w.Handle != handle).Where(w => !w.IsOwn).Select(w => new CoveringWindow(w.Rect, w.Yields));
            if (_raisePolicy.ShouldRaise(handle, rect, above)) Win32Windows.RaiseTopmost(handle);
        }
    }

    public void Dispose()
    {
        _raiseTimer.Stop();
        _disposed = true;
        _main.Overlay.Changed -= OnSettingsChanged;
        _main.Overlay.ButtonPreview -= OnPreview;
        foreach (var button in _buttons.Values) button.Close();
        _buttons.Clear();
        _toggle?.Close();
        _toggle = null;
    }
}
