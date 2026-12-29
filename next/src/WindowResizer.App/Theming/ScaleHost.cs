using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace WindowResizer.App.Theming;

/// <summary>
/// 배율이 걸린 창 내용을 담는 칸(<see cref="UiScale"/> 이 창마다 하나 씌우고, 혼자 더 높은 자리가 필요한 로그 페이지는 따로 쓴다). 자리가 넉넉하면 내용을 그대로 보여 주고 아무것도
/// 하지 않는다. 배율을 키워 내용의 최소 크기가 창에 안 들어갈 때만 내용을 최소 크기로 두고 스크롤 막대를 띄운다. 최소 크기는
/// XAML 에서 담긴 칸에 <c>MinWidth</c>, <c>MinHeight</c> 로 적는다(그보다 작으면 단추가 잘리는 크기).
/// 막대는 화면에서 44 이상 굵기다 - 끌거나 휠을 돌리지 못해도 막대를 한 번씩 눌러 끝까지 갈 수 있어야 한다.
/// </summary>
public sealed class ScaleHost : ScrollViewer
{
    private const double BarOnScreen = 44;

    private double _bar;

    public ScaleHost()
    {
        Focusable = false;
        HorizontalScrollBarVisibility = VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        SetScale(1.0);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        // 굵은 막대는 이 칸의 것만이다. 안쪽 목록과 페이지의 막대는 원래 모양으로 둔다.
        if (newContent is FrameworkElement content) content.Resources[typeof(ScrollBar)] = new Style(typeof(ScrollBar));
    }

    public void SetScale(double factor)
    {
        LayoutTransform = factor == 1.0 ? System.Windows.Media.Transform.Identity : new System.Windows.Media.ScaleTransform(factor, factor);
        _bar = Math.Max(SystemParameters.VerticalScrollBarWidth, BarOnScreen / factor);
        var style = new Style(typeof(ScrollBar));
        foreach (var (orientation, size) in new[] { (Orientation.Vertical, WidthProperty), (Orientation.Horizontal, HeightProperty) })
            style.Triggers.Add(new Trigger { Property = ScrollBar.OrientationProperty, Value = orientation, Setters = { new Setter(size, _bar) } });
        Resources[typeof(ScrollBar)] = style;
        InvalidateMeasure();
    }

    /// <summary>어느 쪽에 막대가 필요한가(순수). 한쪽 막대가 자리를 먹어 다른 쪽도 모자라게 되는 경우까지 본다.</summary>
    public static (bool Horizontal, bool Vertical) BarsNeeded(Size available, Size minContent, double bar)
    {
        var horizontal = available.Width < minContent.Width;
        var vertical = available.Height - (horizontal ? bar : 0) < minContent.Height;
        if (vertical && !horizontal) horizontal = available.Width - bar < minContent.Width;
        return (horizontal, vertical);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Content is not FrameworkElement content) return base.MeasureOverride(constraint);

        var margin = content.Margin;
        var (horizontal, vertical) = BarsNeeded(constraint,
            new Size(content.MinWidth + margin.Left + margin.Right, content.MinHeight + margin.Top + margin.Bottom), _bar);
        content.Width = horizontal ? content.MinWidth : double.NaN;
        content.Height = vertical ? content.MinHeight : double.NaN;
        HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
        VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
        return base.MeasureOverride(constraint);
    }

    /// <summary>
    /// 화살표와 Home, End 를 가로채지 않는다 - 이 칸이 없을 때와 똑같이 초점이 움직인다. 초점을 받은 것은 저절로 보이게 스크롤된다.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e) { }
}
