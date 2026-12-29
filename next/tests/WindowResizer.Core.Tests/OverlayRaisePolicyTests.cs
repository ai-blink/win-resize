using WindowResizer.Core.Overlay;
using WindowResizer.Core.Windowing;

namespace WindowResizer.Core.Tests;

[TestClass]
public sealed class OverlayRaisePolicyTests
{
    private static readonly PixelRect Button = new(1000, 800, 150, 46);
    private static readonly CoveringWindow Video = new(new PixelRect(0, 0, 1920, 1080), Yields: false);
    private static readonly CoveringWindow Keyboard = new(new PixelRect(900, 700, 800, 300), Yields: true);

    [TestMethod]
    public void A_button_is_raised_only_while_something_really_covers_it()
    {
        var policy = new OverlayRaisePolicy();

        Assert.IsFalse(policy.ShouldRaise(1, Button, []));
        Assert.IsFalse(policy.ShouldRaise(1, Button, [new CoveringWindow(new PixelRect(0, 0, 500, 500), false)]), "다른 자리의 창");
        Assert.IsFalse(policy.ShouldRaise(1, Button, [new CoveringWindow(new PixelRect(1140, 0, 500, 1000), false)]), "테두리만 스친 창");
        Assert.IsTrue(policy.ShouldRaise(1, Button, [Video]));
    }

    [TestMethod]
    public void On_screen_keyboards_and_menus_stay_on_top()
    {
        Assert.IsTrue(OverlayRaisePolicy.YieldsTo(noActivate: true, "AnyKeyboard"));
        Assert.IsTrue(OverlayRaisePolicy.YieldsTo(noActivate: false, "OSKMainClass"));
        Assert.IsTrue(OverlayRaisePolicy.YieldsTo(noActivate: false, "#32768"));
        Assert.IsFalse(OverlayRaisePolicy.YieldsTo(noActivate: false, "Chrome_WidgetWin_1"));

        var policy = new OverlayRaisePolicy();
        Assert.IsFalse(policy.ShouldRaise(1, Button, [Video, Keyboard]), "키보드가 함께 덮고 있으면 양보한다");
    }

    [TestMethod]
    public void It_gives_way_to_a_program_that_keeps_raising_itself_and_tries_again_once_uncovered()
    {
        var policy = new OverlayRaisePolicy();

        var raised = Enumerable.Range(0, 20).Count(_ => policy.ShouldRaise(1, Button, [Video]));
        Assert.AreEqual(OverlayRaisePolicy.MaxRaisesInARow, raised, "번갈아 올리면 깜박인다");
        Assert.IsTrue(policy.ShouldRaise(2, Button, [Video]), "다른 버튼은 따로 센다");

        policy.ShouldRaise(1, Button, []);
        Assert.IsTrue(policy.ShouldRaise(1, Button, [Video]));
    }
}
