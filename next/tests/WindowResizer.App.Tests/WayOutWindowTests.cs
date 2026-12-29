using System.Windows;
using System.Windows.Controls;
using WindowResizer.App.Overlay;

namespace WindowResizer.App.Tests;

/// <summary>갇히지 않게 하는 단추들. 창을 화면에 띄우지 않고 만들어서 크기와 클릭 한 번의 결과만 본다.</summary>
[TestClass]
public sealed class WayOutWindowTests
{
    [TestMethod]
    public void The_mouse_limit_button_is_large_and_one_press_asks_for_release() => WpfTestHost.Run(() =>
    {
        var window = new MouseLimitWindow(k => k);
        var button = (Button)window.FindName("ReleaseButton")!;
        var asked = 0;
        window.ReleaseRequested += () => asked++;

        AssertLargeEnough(button);
        Assert.AreEqual(ClickMode.Press, button.ClickMode);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.AreEqual(1, asked);
    });

    [TestMethod]
    public void The_screen_picker_has_a_large_cancel_button_that_takes_left_clicks() => WpfTestHost.Run(() =>
    {
        var picker = new WindowScreenPicker([], k => k);
        var button = (Button)picker.FindName("CancelButton")!;

        AssertLargeEnough(button);
        Assert.AreEqual("Common.Cancel", button.Content);
        for (DependencyObject? at = button; at is not null; at = LogicalTreeHelper.GetParent(at))
            Assert.IsTrue(at is not UIElement { IsHitTestVisible: false }, "클릭을 받지 못하는 층 안에 있다");
    });

    private static void AssertLargeEnough(Button button)
    {
        button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.IsTrue(button.DesiredSize.Width >= 44 && button.DesiredSize.Height >= 44, "클릭 영역 " + button.DesiredSize);
    }
}
