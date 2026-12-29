using WindowResizer.Core.Hotkeys;
using WindowResizer.Core.Profiles;
using WindowResizer.Core.Windowing;

namespace WindowResizer.Core.Tests;

[TestClass]
public sealed class WindowGuardTests
{
    private sealed class FakeWindows : IWindowOperations
    {
        public Dictionary<nint, PixelRect> Rects { get; } = new();
        public HashSet<nint> Maximized { get; } = new();
        public HashSet<nint> Minimized { get; } = new();
        public HashSet<nint> Refusing { get; } = new();   // Move does nothing (admin window)
        public int Moves { get; private set; }
        public IReadOnlyList<PixelRect> Monitors { get; set; } = [];
        public IReadOnlyList<PixelRect> GetMonitors() => Monitors;
        public HashSet<nint> Hung { get; } = new();
        public bool IsResponding(nint window) => !Hung.Contains(window);
        public Action? DuringMove { get; set; }

        public bool IsWindow(nint window) => Rects.ContainsKey(window);
        public bool IsMaximized(nint window) => Maximized.Contains(window);
        public bool IsMinimized(nint window) => Minimized.Contains(window);
        public PixelRect? GetRect(nint window) => Rects.TryGetValue(window, out var r) ? r : null;
        public WindowPlacement? GetPlacement(nint window) => null;
        public bool Restore(nint window) => true;
        public bool Maximize(nint window) => true;
        public bool Minimize(nint window) => true;
        public bool SetTopmost(nint window, bool topmost) => true;

        public bool Move(nint window, PixelRect rect)
        {
            Moves++;
            DuringMove?.Invoke();
            if (Refusing.Contains(window)) return false;
            Rects[window] = rect;
            return true;
        }
    }

    private sealed class FakeCursor : ICursorConfiner
    {
        public PixelRect? Clip { get; private set; }
        public int Confines { get; private set; }
        public int Releases { get; private set; }

        /// <summary>제한은 걸렸는데 실패했다고 답하는 경우.</summary>
        public bool ReportsFailure { get; set; }
        private static readonly PixelRect Screen = new(0, 0, 3840, 2160);
        public PixelRect? Current() => Clip ?? Screen;

        /// <summary>Windows 와 같이 화면 밖으로 나간 부분은 잘라서 건다.</summary>
        public bool Confine(PixelRect rect) { Clip = ScreenVisibility.Intersect(rect, Screen); Confines++; return !ReportsFailure; }
        public bool Release() { Clip = null; Releases++; return true; }
    }

    private sealed class Harness
    {
        public FakeWindows Windows { get; } = new();
        public FakeCursor Cursor { get; } = new();
        public nint Foreground { get; set; }
        public HashSet<int> KeysDown { get; } = new();
        public List<GuardNotice> Notices { get; } = new();
        public WindowGuard Guard { get; }

        /// <summary>지금 지켜보라고 한 탈출 키. 없으면 null.</summary>
        public HotkeyCombination? Watched { get; private set; }

        public Harness(bool requireReleaseButton = false)
        {
            Guard = new WindowGuard(Windows, Cursor, () => Foreground, KeysDown.Contains, requireReleaseButton, k => Watched = k);
            Guard.Notice += Notices.Add;
        }
    }

    private static readonly PixelRect Target = new(100, 100, 800, 600);

    private static Profile Locked(Action<Profile>? tweak = null)
    {
        var p = new Profile { Name = "Locked", LockPosition = true };
        tweak?.Invoke(p);
        return p;
    }

    [TestMethod]
    public void A_locked_window_dragged_beyond_the_tolerance_is_put_back_and_small_drifts_are_left()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", Locked(), Target);

        h.Windows.Rects[1] = Target with { X = 103 };      // 오차 5px 안
        h.Guard.Tick();
        Assert.AreEqual(0, h.Windows.Moves);

        h.Windows.Rects[1] = Target with { X = 400, Y = 300 };
        h.Guard.Tick();
        Assert.AreEqual(Target, h.Windows.Rects[1]);
        Assert.AreEqual(1, h.Windows.Moves);
    }

    [TestMethod]
    public void A_resize_puts_back_the_whole_place_and_the_restore_switches_are_honoured()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", Locked(), Target);
        h.Windows.Rects[1] = Target with { Width = 1200 };
        h.Guard.Tick();
        Assert.AreEqual(Target, h.Windows.Rects[1]);

        var off = new Harness();
        off.Windows.Rects[1] = Target;
        off.Guard.Engage(1, "p", Locked(p => p.AutoRestore = new AutoRestore { RestoreOnMove = false }), Target);
        off.Windows.Rects[1] = Target with { X = 900 };
        off.Guard.Tick();
        Assert.AreEqual(0, off.Windows.Moves, "restore_on_move 가 꺼져 있으면 옮겨도 그대로 둔다");
    }

    [TestMethod]
    public void Maximized_and_minimized_windows_are_left_alone()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", Locked(), Target);

        h.Windows.Rects[1] = new PixelRect(0, 0, 3840, 2160);
        h.Windows.Maximized.Add(1);
        h.Guard.Tick();
        h.Windows.Maximized.Clear();
        h.Windows.Minimized.Add(1);
        h.Windows.Rects[1] = new PixelRect(-32000, -32000, 160, 28);
        h.Guard.Tick();

        Assert.AreEqual(0, h.Windows.Moves);
    }

    [TestMethod]
    public void A_window_that_cannot_be_moved_is_given_up_after_the_max_attempts_and_reported_once()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Windows.Refusing.Add(1);
        h.Guard.Engage(1, "p", Locked(p => p.AutoRestore = new AutoRestore { MaxAttempts = 3 }), Target);
        h.Windows.Rects[1] = Target with { X = 900 };

        for (var i = 0; i < 10; i++) h.Guard.Tick();

        Assert.AreEqual(3, h.Windows.Moves, "세 번 시도하고 그만둔다");
        Assert.HasCount(1, h.Notices);
        Assert.AreEqual(GuardNoticeKind.LockGaveUp, h.Notices[0].Kind);
        Assert.AreEqual(0, h.Guard.Count, "가둠도 없으니 이 창은 더 지키지 않는다");
    }

    [TestMethod]
    public void A_locked_window_is_not_sent_back_to_a_monitor_that_was_unplugged()
    {
        var h = new Harness();
        var place = new PixelRect(2000, 100, 800, 600);
        PixelRect first = new(0, 0, 1920, 1080), second = new(1920, 0, 1920, 1080);
        h.Windows.Monitors = [first, second];
        h.Windows.Rects[1] = place;
        h.Guard.Engage(1, "p", Locked(), place);

        // 둘째 모니터를 뽑자 Windows 가 창을 첫 모니터로 옮겼다.
        h.Windows.Monitors = [first];
        h.Windows.Rects[1] = place with { X = 100 };
        for (var i = 0; i < 5; i++) h.Guard.Tick();
        Assert.AreEqual(0, h.Windows.Moves, "화면 밖으로 되돌리면 창이 사라진다");
        Assert.AreEqual(GuardNoticeKind.LockOffScreen, h.Notices.Single().Kind, "한 번만 알린다");

        h.Windows.Monitors = [first, second];
        h.Guard.Tick();
        Assert.AreEqual(place, h.Windows.Rects[1], "모니터가 돌아오면 잠금이 이어진다");
    }

    [TestMethod]
    public void A_window_that_stops_responding_is_not_moved_and_does_not_use_up_the_attempts()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", Locked(p => p.AutoRestore = new AutoRestore { MaxAttempts = 3 }), Target);
        h.Windows.Rects[1] = Target with { X = 900 };
        h.Windows.Hung.Add(1);

        for (var i = 0; i < 40; i++) h.Guard.Tick();
        Assert.AreEqual(0, h.Windows.Moves);
        Assert.IsEmpty(h.Notices);

        h.Windows.Hung.Clear();
        for (var i = 0; i < 10; i++) h.Guard.Tick();
        Assert.AreEqual(Target, h.Windows.Rects[1], "다시 응답하면 되돌린다");
    }

    [TestMethod]
    public void A_move_that_hangs_blocks_neither_releasing_nor_the_mouse_limit()
    {
        var h = new Harness();
        using var moving = new ManualResetEventSlim();
        using var unblock = new ManualResetEventSlim();
        h.Windows.Rects[1] = Target;
        h.Windows.Rects[2] = Target;
        h.Guard.Engage(1, "locked", Locked(), Target);
        h.Guard.Engage(2, "confined", new Profile { Name = "c", MouseConstraint = true }, Target);
        h.Foreground = 2;
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip);

        h.Windows.Rects[1] = Target with { X = 900 };
        h.Windows.DuringMove = () => { moving.Set(); unblock.Wait(TimeSpan.FromSeconds(10)); };
        var stuck = new Thread(h.Guard.Tick) { IsBackground = true };
        stuck.Start();
        Assert.IsTrue(moving.Wait(TimeSpan.FromSeconds(5)));
        try
        {
            var others = new Thread(() =>
            {
                h.KeysDown.Add(0x1B);
                h.Guard.Tick();
                h.Guard.Release("locked");
            }) { IsBackground = true };
            others.Start();
            Assert.IsTrue(others.Join(TimeSpan.FromSeconds(2)), "멈춘 창 하나가 감시 전체를 세웠다");
            Assert.IsNull(h.Cursor.Clip, "창 하나가 멈춰도 탈출 키는 듣는다");
            Assert.AreEqual(1, h.Windows.Moves, "멈춘 창에 호출을 더 쌓지 않는다");
        }
        finally
        {
            unblock.Set();
            stuck.Join(TimeSpan.FromSeconds(5));
        }
    }

    [TestMethod]
    public void Unlimited_attempts_back_off_instead_of_hammering_a_window_that_refuses()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target with { X = 900 };
        h.Windows.Refusing.Add(1);
        h.Guard.Engage(1, "p", Locked(p => p.AutoRestore = new AutoRestore { MaxAttempts = -1 }), Target);

        for (var i = 0; i < 40; i++) h.Guard.Tick();

        Assert.IsLessThan(20, h.Windows.Moves, "실패가 이어지면 검사 간격이 늘어난다");
        Assert.IsEmpty(h.Notices, "무제한이면 포기하지 않는다");
    }

    [TestMethod]
    public void Engaging_a_profile_without_locks_releases_the_old_ones_and_release_by_profile_counts_windows()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Windows.Rects[2] = Target;
        h.Guard.Engage(1, "p", Locked(), Target);
        h.Guard.Engage(2, "p", Locked(), Target);
        Assert.AreEqual(2, h.Guard.Count);

        h.Guard.Engage(1, "other", new Profile { Name = "plain" }, Target);
        Assert.AreEqual(1, h.Guard.Count);

        Assert.AreEqual(1, h.Guard.Release("p"));
        Assert.AreEqual(0, h.Guard.Count);
        h.Windows.Rects[2] = Target with { X = 900 };
        h.Guard.Tick();
        Assert.AreEqual(0, h.Windows.Moves, "풀린 창은 더 되돌리지 않는다");
    }

    [TestMethod]
    public void The_cursor_is_confined_only_while_the_window_is_in_front_and_confined_again_when_it_returns()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "" }, Target);

        h.Foreground = 99;
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip, "다른 창이 앞이면 가두지 않는다");

        h.Foreground = 1;
        h.Guard.Tick();
        Assert.AreEqual(Target, h.Cursor.Clip);

        h.Guard.Tick();
        Assert.AreEqual(1, h.Cursor.Confines, "같은 사각형이면 다시 걸지 않는다");

        h.Windows.Rects[1] = Target with { X = 300 };
        h.Guard.Tick();
        Assert.AreEqual(Target with { X = 300 }, h.Cursor.Clip, "창이 옮겨지면 새 사각형으로 가둔다");

        h.Foreground = 99;
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip, "전경을 잃으면 푼다");

        h.Foreground = 1;
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip, "돌아오면 다시 가둔다");
    }

    [TestMethod]
    public void The_escape_key_frees_the_cursor_until_the_profile_is_applied_again()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        var profile = new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "Escape" };
        h.Guard.Engage(1, "p", profile, Target);
        h.Foreground = 1;
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip);

        h.KeysDown.Add(0x1B);
        h.Guard.Tick();
        h.KeysDown.Clear();
        Assert.IsNull(h.Cursor.Clip);
        Assert.AreEqual(GuardNoticeKind.ConstraintEscaped, h.Notices.Single().Kind);

        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip, "탈출한 뒤에는 다시 가두지 않는다");

        h.Guard.Engage(1, "p", profile, Target);
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip, "다시 적용하면 가둔다");
    }

    [TestMethod]
    public void A_window_that_reaches_past_the_screen_edge_is_confined_once_and_can_be_escaped()
    {
        var h = new Harness();
        h.Windows.Rects[1] = new PixelRect(-8, -8, 3856, 2176);   // 최대화한 창은 테두리가 화면 밖으로 8px 나간다
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true }, Target);
        h.Foreground = 1;
        for (var i = 0; i < 4; i++) h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip);
        Assert.AreEqual(1, h.Cursor.Confines, "잘린 사각형을 실패로 보고 매번 다시 걸면 안 된다");

        h.KeysDown.Add(0x1B);
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip);
    }

    [TestMethod]
    [DataRow("escape")]
    [DataRow("shortcut")]
    [DataRow("all")]
    public void Every_way_out_really_releases_even_when_the_limit_was_recorded_as_failed(string way)
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Cursor.ReportsFailure = true;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true }, Target);
        h.Foreground = 1;
        h.Guard.Tick();
        h.Cursor.Confine(Target);   // 기록에는 없지만 실제로는 갇혀 있다

        switch (way)
        {
            case "escape": h.KeysDown.Add(0x1B); h.Guard.Tick(); break;
            case "shortcut": h.Guard.Release("p"); break;
            default: h.Guard.ReleaseAll(); break;
        }

        Assert.IsNull(h.Cursor.Clip);
    }

    [TestMethod]
    public void The_release_button_frees_the_mouse_with_one_click_until_the_next_apply()
    {
        var h = new Harness(requireReleaseButton: true);
        h.Windows.Monitors = [new PixelRect(0, 0, 1920, 1080)];
        h.Windows.Rects[1] = new PixelRect(-8, -8, 1936, 1096);
        var profile = new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "" };   // 탈출 키가 없는 프로필
        h.Guard.Engage(1, "p", profile, Target);
        h.Foreground = 1;
        h.Guard.Tick();
        Assert.AreEqual(new PixelRect(0, 0, 1920, 1080), h.Guard.ConfinedArea, "단추는 화면에 보이는 부분 안에 둔다");

        h.Guard.ReleaseMouse(GuardNoticeKind.ConstraintReleased);

        Assert.IsNull(h.Cursor.Clip);
        Assert.IsNull(h.Guard.ConfinedArea);
        Assert.AreEqual(GuardNoticeKind.ConstraintReleased, h.Notices.Single().Kind);
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip, "다음 적용까지 다시 가두지 않는다");
        h.Foreground = 9;
        h.Guard.Tick();
        h.Foreground = 1;
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip, "다른 창에 갔다 와도 마찬가지다");

        h.Guard.Engage(1, "p", profile, Target);
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip);
    }

    [TestMethod]
    public void The_limit_does_not_outlive_a_release_button_that_cannot_be_clicked()
    {
        var h = new Harness(requireReleaseButton: true);
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true }, Target);
        h.Foreground = 1;

        for (var i = 0; i < 40; i++) { h.Guard.Tick(); h.Guard.ConfirmReleaseButton(); }
        Assert.IsNotNull(h.Cursor.Clip, "단추가 떠 있는 동안은 유지한다");

        for (var i = 0; i < 13; i++)
        {
            h.Windows.Rects[1] = Target with { X = 100 + i };   // 계속 움직이는 창이라고 봐주지 않는다
            h.Guard.Tick();
        }
        Assert.IsNull(h.Cursor.Clip, "단추가 없으면 3초 뒤 스스로 푼다");
        Assert.AreEqual(GuardNoticeKind.ConstraintAutoReleased, h.Notices.Single().Kind);
    }

    [TestMethod]
    public void The_escape_key_is_watched_only_while_the_mouse_is_confined()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "Ctrl+Q" }, Target);
        h.Foreground = 9;
        h.Guard.Tick();
        Assert.IsNull(h.Watched, "가두지 않을 때는 그 키를 다른 프로그램에서 뺏지 않는다");

        h.Foreground = 1;
        h.Guard.Tick();
        Assert.AreEqual(HotkeyCombination.Parse("Ctrl+Q"), h.Watched);

        h.Guard.ReleaseMouse(GuardNoticeKind.ConstraintEscaped);
        Assert.IsNull(h.Watched);
        Assert.IsNull(h.Cursor.Clip);
    }

    [TestMethod]
    public void A_window_too_small_for_the_release_button_is_never_confined()
    {
        var h = new Harness();
        h.Windows.Monitors = [new PixelRect(0, 0, 1920, 1080)];
        h.Windows.Rects[1] = new PixelRect(1880, 100, 800, 600);   // 40px 만 화면에 걸쳐 있다
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true }, Target);
        h.Foreground = 1;

        h.Guard.Tick();

        Assert.IsNull(h.Cursor.Clip);
    }

    [TestMethod]
    public void The_release_button_always_starts_inside_the_confined_area()
    {
        foreach (var area in new[] { new PixelRect(0, 0, 1920, 1080), new PixelRect(-1920, 40, 700, 90), new PixelRect(500, 500, 60, 60) })
        {
            var p = MouseLimitButton.Place(area, 260, 56);
            var seen = ScreenVisibility.Intersect(new PixelRect(p.X, p.Y, 260, 56), area)!.Value;
            Assert.IsTrue(seen.Width >= 44 && seen.Height >= 44, $"{area}: 누를 수 있는 부분 {seen.Width}x{seen.Height}");
        }
    }

    [TestMethod]
    public void A_closed_window_frees_the_cursor_and_release_all_frees_everything()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "" }, Target);
        h.Foreground = 1;
        h.Guard.Tick();
        Assert.IsNotNull(h.Cursor.Clip);

        h.Windows.Rects.Remove(1);
        h.Guard.Tick();
        Assert.IsNull(h.Cursor.Clip);
        Assert.AreEqual(0, h.Guard.Count);

        h.Windows.Rects[2] = Target;
        h.Guard.Engage(2, "p", new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "" }, Target);
        h.Foreground = 2;
        h.Guard.Tick();
        h.Guard.ReleaseAll();
        Assert.IsNull(h.Cursor.Clip);
    }

    [TestMethod]
    public void An_unreadable_escape_key_means_no_escape_key_rather_than_a_crash()
    {
        var h = new Harness();
        h.Windows.Rects[1] = Target;
        h.Guard.Engage(1, "p", new Profile { Name = "c", MouseConstraint = true, ConstraintEscapeKey = "not a key" }, Target);
        h.Foreground = 1;
        h.KeysDown.Add(0x1B);

        h.Guard.Tick();

        Assert.IsNotNull(h.Cursor.Clip);
        Assert.IsEmpty(h.Notices);
    }
}
