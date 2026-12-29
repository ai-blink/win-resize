using WindowResizer.Core.Profiles;
using WindowResizer.Core.Windowing;

namespace WindowResizer.Core.Tests;

/// <summary>적용 순서. 순서 의존이라 실제 창 없이 기록용 가짜로 잰다.</summary>
[TestClass]
public sealed class ProfileApplierTests
{
    private static readonly nint Target = 42;

    // tests/test_profile_preview_and_auto_apply.py
    //   test_maximized_target_is_restored_before_normal_geometry_is_applied
    [TestMethod]
    public void Maximized_target_is_restored_before_normal_geometry_is_applied()
    {
        var windows = new RecordingWindows { Maximized = true };

        var outcome = new ProfileApplier(windows).Apply(Target, Config(30, 40, 500, 300));

        Assert.AreEqual(ApplyOutcome.Applied, outcome);
        CollectionAssert.AreEqual(
            new[] { "restore", "move 30,40 500x300", "topmost False" },
            windows.Calls);
    }

    [TestMethod]
    public void Normal_target_is_moved_without_a_restore()
    {
        var windows = new RecordingWindows();

        new ProfileApplier(windows).Apply(Target, Config(0, 0, 800, 600));

        CollectionAssert.AreEqual(new[] { "move 0,0 800x600", "topmost False" }, windows.Calls);
    }

    [TestMethod]
    public void Failed_restore_stops_before_moving()
    {
        var windows = new RecordingWindows { Maximized = true, RestoreSucceeds = false };

        var outcome = new ProfileApplier(windows).Apply(Target, Config(0, 0, 800, 600));

        Assert.AreEqual(ApplyOutcome.RestoreFailed, outcome);
        CollectionAssert.AreEqual(new[] { "restore" }, windows.Calls);
    }

    [TestMethod]
    public void Maximized_profile_is_moved_then_maximized_and_not_restored_first()
    {
        var windows = new RecordingWindows { Maximized = true };
        var config = Config(0, 0, 800, 600);
        config.IsMaximized = true;
        config.AlwaysOnTop = true;

        new ProfileApplier(windows).Apply(Target, config);

        CollectionAssert.AreEqual(new[] { "move 0,0 800x600", "maximize", "topmost True" }, windows.Calls);
    }

    [TestMethod]
    public void Invalid_configuration_or_missing_window_touches_nothing()
    {
        var windows = new RecordingWindows();

        Assert.AreEqual(ApplyOutcome.InvalidConfiguration, new ProfileApplier(windows).Apply(Target, Config(0, 0, 0, 600)));
        windows.Exists = false;
        Assert.AreEqual(ApplyOutcome.WindowGone, new ProfileApplier(windows).Apply(Target, Config(0, 0, 800, 600)));
        Assert.IsEmpty(windows.Calls);
    }

    [TestMethod]
    public void A_place_on_a_monitor_that_is_gone_is_refused_and_nothing_is_touched()
    {
        var windows = new RecordingWindows { Maximized = true, Monitors = [new PixelRect(0, 0, 1920, 1080)] };

        Assert.AreEqual(ApplyOutcome.OffScreen, new ProfileApplier(windows).Apply(Target, Config(2500, 100, 800, 600)));
        Assert.AreEqual(ApplyOutcome.OffScreen, new ProfileApplier(windows).Apply(Target, Config(1900, 100, 800, 600)), "20px 만 걸친 창은 잡을 수 없다");
        Assert.IsEmpty(windows.Calls);

        windows.Monitors = [new PixelRect(0, 0, 1920, 1080), new PixelRect(1920, 0, 1920, 1080)];
        Assert.AreEqual(ApplyOutcome.Applied, new ProfileApplier(windows).Apply(Target, Config(2500, 100, 800, 600)), "모니터를 다시 꽂으면 적용된다");
    }

    [TestMethod]
    public void A_window_that_does_not_respond_is_left_alone()
    {
        var windows = new RecordingWindows { Maximized = true, Responding = false };

        Assert.AreEqual(ApplyOutcome.NotResponding, new ProfileApplier(windows).Apply(Target, Config(0, 0, 800, 600)));
        Assert.IsEmpty(windows.Calls, "멈춘 창에 동기 호출을 하면 앱도 멈춘다");
    }

    [TestMethod]
    public void Places_that_hang_over_the_edge_are_still_applied()
    {
        IReadOnlyList<PixelRect> one = [new PixelRect(0, 0, 1920, 1080)];

        Assert.IsTrue(ScreenVisibility.IsReachable(new PixelRect(-7, 0, 974, 1087), one), "스냅한 창의 보이지 않는 테두리");
        Assert.IsTrue(ScreenVisibility.IsReachable(new PixelRect(-8, -8, 1936, 1096), one), "최대화한 창");
        Assert.IsTrue(ScreenVisibility.IsReachable(new PixelRect(1900, 1060, 20, 20), one), "아주 작은 창");
        Assert.IsTrue(ScreenVisibility.IsReachable(new PixelRect(9000, 9000, 800, 600), []), "모니터를 못 읽었으면 막지 않는다");
        Assert.IsFalse(ScreenVisibility.IsReachable(new PixelRect(100, -590, 800, 600), one), "위로 10px 만 보인다");
    }

    private static WindowConfiguration Config(int x, int y, int w, int h) =>
        new() { X = x, Y = y, Width = w, Height = h };

    private sealed class RecordingWindows : IWindowOperations
    {
        public List<string> Calls { get; } = new();
        public bool Exists { get; set; } = true;
        public bool Maximized { get; set; }
        public bool RestoreSucceeds { get; set; } = true;
        public IReadOnlyList<PixelRect> Monitors { get; set; } = [];
        public IReadOnlyList<PixelRect> GetMonitors() => Monitors;
        public bool Responding { get; set; } = true;
        public bool IsResponding(nint window) => Responding;

        public bool IsWindow(nint window) => Exists;
        public bool IsMaximized(nint window) => Maximized;
        public bool IsMinimized(nint window) => false;
        public PixelRect? GetRect(nint window) => null;
        public WindowPlacement? GetPlacement(nint window) => null;

        public bool Restore(nint window) { Calls.Add("restore"); return RestoreSucceeds; }
        public bool Maximize(nint window) { Calls.Add("maximize"); return true; }
        public bool Minimize(nint window) { Calls.Add("minimize"); return true; }
        public bool Move(nint window, PixelRect r) { Calls.Add($"move {r.X},{r.Y} {r.Width}x{r.Height}"); return true; }
        public bool SetTopmost(nint window, bool topmost) { Calls.Add($"topmost {topmost}"); return true; }
    }
}
