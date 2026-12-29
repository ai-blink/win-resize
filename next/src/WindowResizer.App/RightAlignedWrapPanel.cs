using System.Windows;
using System.Windows.Controls;

namespace WindowResizer.App;

/// <summary>오른쪽에 맞춘 단추 줄. 폭이 모자라면 다음 줄로 넘기고 모든 줄을 오른쪽에 맞춘다(<see cref="WrapPanel"/> 은 넘긴 줄이 왼쪽에 붙는다).</summary>
public sealed class RightAlignedWrapPanel : Panel
{
    /// <summary>단추 사이와 줄 사이의 간격.</summary>
    public double Gap { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren) child.Measure(availableSize);
        var rows = Rows(availableSize.Width);
        return rows.Count == 0
            ? new Size()
            : new Size(rows.Max(RowWidth), rows.Sum(RowHeight) + Gap * (rows.Count - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (var row in Rows(finalSize.Width))
        {
            var x = finalSize.Width - RowWidth(row);
            var height = RowHeight(row);
            foreach (var child in row)
            {
                child.Arrange(new Rect(x, y, child.DesiredSize.Width, height));
                x += child.DesiredSize.Width + Gap;
            }
            y += height + Gap;
        }
        return finalSize;
    }

    private List<List<UIElement>> Rows(double width)
    {
        var rows = new List<List<UIElement>>();
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            // 0.01: 배치 폭이 반올림으로 아주 조금 모자라도 측정 때와 같은 줄로 나눈다.
            if (rows.Count > 0 && RowWidth(rows[^1]) + Gap + child.DesiredSize.Width <= width + 0.01) rows[^1].Add(child);
            else rows.Add([child]);
        }
        return rows;
    }

    private double RowWidth(List<UIElement> row) => row.Sum(c => c.DesiredSize.Width) + Gap * (row.Count - 1);

    private static double RowHeight(List<UIElement> row) => row.Max(c => c.DesiredSize.Height);
}
