using WindowResizer.Core.Hotkeys;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.Infrastructure.Tests;

/// <summary>탈출 키 감시의 등록·해제 순서. 실제 전역 단축키는 등록하지 않는다.</summary>
[TestClass]
public sealed class EscapeKeyWatcherTests
{
    private static readonly HotkeyCombination Escape = HotkeyCombination.Parse("Escape");

    [TestMethod]
    public void The_key_is_held_only_while_watched_and_a_press_can_stop_watching_without_blocking()
    {
        var source = new FakeHotkeys();
        EscapeKeyWatcher? watcher = null;
        var presses = 0;
        watcher = new EscapeKeyWatcher(source, () => { presses++; watcher!.Watch(null); });
        using (watcher)
        {
            Assert.IsNull(source.Held);
            watcher.Watch(Escape);
            Assert.IsTrue(SpinWait.SpinUntil(() => source.Held == Escape, TimeSpan.FromSeconds(5)));

            var press = new Thread(source.Press) { IsBackground = true };
            press.Start();
            Assert.IsTrue(press.Join(TimeSpan.FromSeconds(2)), "눌림 처리가 등록 해제를 기다리면 메시지 스레드가 멈춘다");
            Assert.AreEqual(1, presses);
            Assert.IsTrue(SpinWait.SpinUntil(() => source.Held is null, TimeSpan.FromSeconds(5)), "풀었으면 키를 놓아준다");
        }
        Assert.IsTrue(source.Disposed);
    }

    [TestMethod]
    public void Quick_changes_end_in_the_last_wanted_state()
    {
        var source = new FakeHotkeys();
        using var watcher = new EscapeKeyWatcher(source, () => { });
        for (var i = 0; i < 50; i++)
        {
            watcher.Watch(Escape);
            watcher.Watch(null);
        }
        watcher.Watch(Escape);

        Assert.IsTrue(SpinWait.SpinUntil(() => source.Held == Escape && source.Count == 1, TimeSpan.FromSeconds(5)));
    }

    private sealed class FakeHotkeys : IGlobalHotkeys
    {
        private readonly object _gate = new();
        private readonly Dictionary<int, HotkeyCombination> _held = new();
        private int _next = 1;
        public bool Disposed { get; private set; }
        public event Action<int, HotkeyCombination>? Pressed;

        public int Count { get { lock (_gate) return _held.Count; } }
        public HotkeyCombination? Held { get { lock (_gate) return _held.Count == 0 ? null : _held.Values.Single(); } }

        public void Press() => Pressed?.Invoke(1, Escape);

        public int? Register(HotkeyCombination combination, out int errorCode)
        {
            errorCode = 0;
            lock (_gate) { _held[_next] = combination; return _next++; }
        }

        public bool Unregister(int id) { lock (_gate) return _held.Remove(id); }
        public void Dispose() => Disposed = true;
    }
}
