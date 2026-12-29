using WindowResizer.Core.Hotkeys;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.Infrastructure.Tests;

/// <summary>등록 조율기의 스레드 순서. 실제 전역 단축키는 등록하지 않는다.</summary>
[TestClass]
public sealed class HotkeyRegistrarTests
{
    private static HotkeyBinding Binding(string id, string text) =>
        new(HotkeyAction.ApplyProfile, HotkeyCombination.Parse(text), text, id, id);

    /// <summary>
    /// 메시지 스레드가 "눌림"을 처리하는 도중에 화면 스레드의 등록 요청이 들어온 순서. 실제 등록기는 눌림 처리가 끝나야
    /// 요청을 처리하므로, 눌림 처리가 등록 쪽 잠금을 기다리면 둘 다 영원히 멈춘다.
    /// </summary>
    [TestMethod]
    [DataRow("replace")]
    [DataRow("probe")]
    public void A_press_that_arrives_while_registering_does_not_wait_for_the_registration(string call)
    {
        var source = new FakeHotkeys();
        using var registrar = new HotkeyRegistrar(source);
        var pressed = new List<string>();
        registrar.Activated += b => { lock (pressed) pressed.Add(b.ProfileId!); };
        registrar.Replace([Binding("a", "Ctrl+Alt+F1")]);
        var id = source.Registered.Single().Key;

        source.PressDuringNextCall = id;
        if (call == "replace") registrar.Replace([Binding("a", "Ctrl+Alt+F1"), Binding("b", "Ctrl+Alt+F2")]);
        else registrar.Probe(HotkeyCombination.Parse("Ctrl+Alt+F9"));

        Assert.IsFalse(source.PressTimedOut, "눌림 처리가 등록이 끝나기를 기다렸다 - 실제 앱에서는 교착이다");
        lock (pressed) CollectionAssert.AreEqual(new[] { "a" }, pressed);
    }

    [TestMethod]
    public void Replace_drops_the_old_bindings_and_reports_each_result()
    {
        var source = new FakeHotkeys { ErrorFor = c => c == HotkeyCombination.Parse("Ctrl+Alt+F2") ? 1409 : 0 };
        using var registrar = new HotkeyRegistrar(source);
        var pressed = new List<string>();
        registrar.Activated += b => pressed.Add(b.ProfileId!);
        registrar.Replace([Binding("old", "Ctrl+Alt+F1")]);

        var results = registrar.Replace([Binding("new", "Ctrl+Alt+F1"), Binding("busy", "Ctrl+Alt+F2")]);

        CollectionAssert.AreEqual(new[] { true, false }, results.Select(r => r.Registered).ToArray());
        Assert.AreEqual(1409, results[1].ErrorCode);
        source.Press(source.Registered.Single().Key);
        CollectionAssert.AreEqual(new[] { "new" }, pressed);
        Assert.AreEqual(0, registrar.Probe(HotkeyCombination.Parse("Ctrl+Alt+F1")), "자기가 등록한 조합은 쓸 수 있는 것으로 본다");
        Assert.AreEqual(1409, registrar.Probe(HotkeyCombination.Parse("Ctrl+Alt+F2")));
    }

    [TestMethod]
    public void A_held_key_is_reported_once_so_toggles_do_not_flip_back()
    {
        // MOD_NOREPEAT(0x4000) + Ctrl(2) + Alt(1)
        Assert.AreEqual(0x4003u, GlobalHotkeys.ModifierFlags(HotkeyCombination.Parse("Ctrl+Alt+T")));
    }

    private sealed class FakeHotkeys : IGlobalHotkeys
    {
        private int _next = 1;
        public Dictionary<int, HotkeyCombination> Registered { get; } = new();
        public Func<HotkeyCombination, int> ErrorFor { get; set; } = _ => 0;
        public int? PressDuringNextCall { get; set; }
        public bool PressTimedOut { get; private set; }
        public event Action<int, HotkeyCombination>? Pressed;

        public void Press(int id) => Pressed?.Invoke(id, Registered[id]);

        public int? Register(HotkeyCombination combination, out int errorCode)
        {
            PressFirst();
            errorCode = ErrorFor(combination);
            if (errorCode != 0) return null;
            Registered[_next] = combination;
            return _next++;
        }

        public bool Unregister(int id)
        {
            PressFirst();
            return Registered.Remove(id);
        }

        private void PressFirst()
        {
            if (PressDuringNextCall is not { } id) return;
            PressDuringNextCall = null;
            var combination = Registered[id];
            var messageThread = new Thread(() => Pressed?.Invoke(id, combination)) { IsBackground = true };
            messageThread.Start();
            if (!messageThread.Join(TimeSpan.FromSeconds(2))) PressTimedOut = true;
        }

        public void Dispose() { }
    }
}
