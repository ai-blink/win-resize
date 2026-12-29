using WindowResizer.Core.Hotkeys;

namespace WindowResizer.Infrastructure.Windowing;

/// <summary>
/// 마우스를 가둔 동안만 탈출 키를 전역 단축키로 잡는다. 주기 검사로는 화면 키보드가 보내는 짧은 입력을 놓친다.
/// 잡는 동안 그 키는 다른 프로그램에 가지 않지만, 한 번 누르면 가둠이 풀리면서 바로 놓아준다.
///
/// <see cref="Watch"/> 는 감시 잠금 안에서, 눌림은 등록기의 메시지 스레드에서 온다. 등록은 그 메시지 스레드를 기다려야 하므로
/// 별도 작업에서 한다 - 부른 쪽이나 눌림 처리가 등록을 기다리면 서로 멈춘다.
/// </summary>
public sealed class EscapeKeyWatcher : IDisposable
{
    private readonly IGlobalHotkeys _hotkeys;
    private readonly Action _pressed;
    private readonly object _registering = new();
    private readonly object _wantedGate = new();
    private HotkeyCombination? _wanted;
    private HotkeyCombination? _current;
    private int? _id;
    private bool _disposed;

    /// <param name="pressed">탈출 키가 눌렸다. 등록기의 스레드에서 불린다.</param>
    public EscapeKeyWatcher(Action pressed) : this(new GlobalHotkeys(), pressed) { }

    internal EscapeKeyWatcher(IGlobalHotkeys hotkeys, Action pressed)
    {
        _hotkeys = hotkeys;
        _pressed = pressed;
        _hotkeys.Pressed += OnPressed;
    }

    /// <summary>지켜볼 키를 바꾼다. null 이면 놓아준다. 기다리지 않고 바로 돌아온다.</summary>
    public void Watch(HotkeyCombination? key)
    {
        lock (_wantedGate)
        {
            if (_wanted == key) return;
            _wanted = key;
        }
        Task.Run(Register);
    }

    private void Register()
    {
        lock (_registering)
        {
            if (_disposed) return;
            HotkeyCombination? wanted;
            lock (_wantedGate) wanted = _wanted;
            if (wanted == _current) return;

            if (_id is { } old) _hotkeys.Unregister(old);
            // 다른 프로그램이 이미 잡고 있으면 실패한다. 그래도 주기 검사와 풀기 단추가 남아 있다.
            _id = wanted is { } key ? _hotkeys.Register(key, out _) : null;
            _current = wanted;
        }
    }

    private void OnPressed(int id, HotkeyCombination combination) => _pressed();

    public void Dispose()
    {
        _hotkeys.Pressed -= OnPressed;
        lock (_registering)
        {
            if (_disposed) return;
            _disposed = true;
            _hotkeys.Dispose();
        }
    }
}
