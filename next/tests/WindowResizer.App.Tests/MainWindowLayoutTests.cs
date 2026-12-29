using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using WindowResizer.App.Theming;
using WindowResizer.App.ViewModels;
using WindowResizer.Core.Overlay;
using WindowResizer.Core.Profiles;
using WindowResizer.Core.Windowing;

namespace WindowResizer.App.Tests;

/// <summary>창을 화면에 띄우지 않고 내용만 배치해서, 고르기 단추의 결과와 좁은 창에서 잘리는 단추를 본다.</summary>
[TestClass]
public sealed class MainWindowLayoutTests
{
    /// <summary>창 테두리(양옆 8px)와 제목 줄을 뺀 안쪽 크기.</summary>
    private const double FrameWidth = 16;
    private const double FrameHeight = 39;

    [TestMethod]
    public void Selecting_a_sidebar_item_without_a_click_changes_the_page_once() => WpfTestHost.Run(() =>
    {
        var main = NewMain();
        AssertSelectingChangesThePage(new MainWindow { DataContext = main }, main, nameof(main.Page), () => main.Page, Enum.GetValues<AppPage>());
    });

    [TestMethod]
    public void Selecting_a_profile_editor_item_without_a_click_changes_the_page_once() => WpfTestHost.Run(() =>
    {
        var profile = Profile.FromWindow(new WindowInfo("t", "a.exe", "", @"C:\a.exe"), new WindowConfiguration { Width = 300, Height = 200 }, "A");
        var editor = new ProfileEditorViewModel(profile, EditorPage.General, _ => false, () => [], new NoWindows(), null!, k => k);
        AssertSelectingChangesThePage(new ProfileEditorWindow { DataContext = editor }, editor, nameof(editor.Page), () => editor.Page, Enum.GetValues<EditorPage>());
    });

    [TestMethod]
    public void Selecting_a_button_editor_item_without_a_click_changes_the_page_once() => WpfTestHost.Run(() =>
    {
        var editor = new ButtonEditorViewModel(new OverlayButton { Id = "b", Name = "B", Width = 300, Height = 200 }, () => null, k => k);
        AssertSelectingChangesThePage(new ButtonEditorWindow { DataContext = editor }, editor, nameof(editor.Page), () => editor.Page, Enum.GetValues<ButtonPage>());
    });

    [TestMethod]
    public void Selecting_an_activation_or_theme_card_without_a_click_changes_the_setting() => WpfTestHost.Run(() =>
    {
        var main = NewMain();
        var window = new MainWindow { DataContext = main };
        try
        {
            Pump();
            Select(Radio(window, "Overlay.IsDwell"));
            Assert.IsTrue(main.Overlay.IsDwell);
            Select(Radio(window, "Overlay.IsClick"));
            Assert.IsTrue(main.Overlay.IsClick);
            Select(Radio(window, "IsThemeDark"));
            Assert.IsTrue(main.Settings.IsThemeDark);
            Select(Radio(window, "IsThemeSystem"));
            Assert.IsTrue(main.Settings.IsThemeSystem);
        }
        finally { window.Close(); }
    });

    [TestMethod]
    [DataRow("ko", 1024)]
    [DataRow("en", 1024)]
    [DataRow("ko", 0)]
    [DataRow("en", 0)]
    public void No_button_on_the_profiles_page_is_cut_off_in_a_narrow_window(string language, int windowWidth) => WpfTestHost.Run(() =>
    {
        var strings = new ResourceDictionary { Source = new Uri($"pack://application:,,,/WindowResizer.App;component/Resources/Strings.{language}.xaml") };
        var window = new MainWindow { DataContext = NewMain() };
        window.Resources.MergedDictionaries.Add(strings);
        try
        {
            Pump();
            var root = Lay(window, windowWidth == 0 ? window.MinWidth : windowWidth, 720);
            var buttons = Descendants<Button>(root).Where(b => IsShown(b, root)).ToList();
            Assert.IsGreaterThanOrEqualTo(6, buttons.Count, "이 페이지의 단추를 찾지 못했다");
            var cut = buttons.Where(b => IsCut(b, root)).Select(b => $"{b.Content} {BoundsIn(b, root)}").ToList();
            Assert.IsEmpty(cut, string.Join("; ", cut));
        }
        finally { window.Close(); }
    });

    [TestMethod]
    public void The_app_scale_grows_the_window_but_never_past_the_work_area() => WpfTestHost.Run(() =>
    {
        var work = SystemParameters.WorkArea;
        var small = new Window { Width = work.Width / 2, Height = work.Height / 2, MinWidth = 100 };
        var large = new Window { Width = work.Width - 10, Height = work.Height - 10 };
        UiScale.Attach(small);
        UiScale.Attach(large);
        try
        {
            UiScale.Set(1.25);
            Assert.AreEqual(work.Width / 2 * 1.25, small.Width, 0.01);
            Assert.AreEqual(work.Height / 2 * 1.25, small.Height, 0.01);
            Assert.AreEqual(125, small.MinWidth, 0.01);
            Assert.AreEqual(work.Width, large.Width, 0.01);
            Assert.AreEqual(work.Height, large.Height, 0.01);
        }
        finally
        {
            UiScale.Set(1.0);
            small.Close();
            large.Close();
        }
    });

    [TestMethod]
    public void The_minimum_size_never_passes_the_work_area_at_any_scale() => WpfTestHost.Run(() =>
    {
        var work = SystemParameters.WorkArea;
        var window = new Window { Width = work.Width - 10, Height = work.Height - 10, MinWidth = work.Width - 20, MinHeight = work.Height - 20 };
        UiScale.Attach(window);
        try
        {
            foreach (var factor in new[] { 1.25, 2.5 })
            {
                UiScale.Set(factor);
                Assert.IsLessThanOrEqualTo(work.Width, window.MinWidth, $"{factor}: 최소 너비");
                Assert.IsLessThanOrEqualTo(work.Height, window.MinHeight, $"{factor}: 최소 높이");
                Assert.IsLessThanOrEqualTo(work.Width, window.Width);
                Assert.IsLessThanOrEqualTo(work.Height, window.Height);
            }
        }
        finally
        {
            UiScale.Set(1.0);
            window.Close();
        }
    });

    [TestMethod]
    [DataRow("ko", 0.75)]
    [DataRow("ko", 1.0)]
    [DataRow("ko", 1.25)]
    [DataRow("ko", 1.75)]
    [DataRow("ko", 2.5)]
    [DataRow("en", 1.25)]
    [DataRow("en", 2.5)]
    public void Every_control_can_be_reached_at_any_scale_on_a_small_screen(string language, double factor) => WpfTestHost.Run(() =>
    {
        // 창은 배율만큼 커지되 작업 영역 1024 x 720 에서 멈춘다. 배율 100% 이하는 창의 최소 크기로 본다.
        UiScale.Set(factor);
        var hidden = new List<string>();
        try
        {
            foreach (var (window, pages) in ScaledWindows())
            {
                window.Resources.MergedDictionaries.Add(new ResourceDictionary
                    { Source = new Uri($"pack://application:,,,/WindowResizer.App;component/Resources/Strings.{language}.xaml") });
                try
                {
                    foreach (var page in pages)
                    {
                        page();
                        Pump();
                        var root = Lay(window, Math.Min(BaseMin(window).Width * factor, 1024), Math.Min(BaseMin(window).Height * factor, 720));
                        var controls = Descendants<Control>(root).Where(c =>
                            c is (ButtonBase and not RepeatButton and not GridViewColumnHeader) or TextBox or ComboBox or Slider).ToList();
                        Assert.IsNotEmpty(controls);
                        hidden.AddRange(controls.Where(c => IsShown(c, root) && !CanReach(c, root))
                            .Select(c => $"{window.GetType().Name} {(window.DataContext as MainViewModel)?.Page} {c.GetType().Name} '{System.Windows.Automation.AutomationProperties.GetName(c)}' {BoundsIn(c, root)}"));
                    }
                }
                finally { window.Close(); }
            }
        }
        finally { UiScale.Set(1.0); }
        Assert.IsEmpty(hidden, string.Join(Environment.NewLine, hidden));
    });

    [TestMethod]
    [DataRow(1.25)]
    [DataRow(1.75)]
    [DataRow(2.5)]
    public void The_scale_reset_button_is_scrolled_into_view(double factor) => WpfTestHost.Run(() =>
    {
        UiScale.Set(factor);
        var main = NewMain();
        var window = new MainWindow { DataContext = main };
        try
        {
            main.Page = AppPage.Settings;
            Pump();
            var root = Lay(window, 1024, 720);
            var reset = (Button)window.FindName("ResetScaleButton")!;
            reset.BringIntoView();
            root.UpdateLayout();
            var viewport = Descendants<ScrollContentPresenter>(root).First();
            var visible = new Rect(viewport.RenderSize);
            visible.Inflate(0.5, 0.5);
            Assert.IsTrue(visible.Contains(BoundsIn(reset, viewport)), $"{BoundsIn(reset, viewport)} / {visible}");
        }
        finally
        {
            UiScale.Set(1.0);
            window.Close();
        }
    });

    [TestMethod]
    [DataRow(1320, 780)]
    [DataRow(980, 560)]
    public void Nothing_scrolls_and_the_content_fills_the_window_when_it_fits(int width, int height) => WpfTestHost.Run(() =>
    {
        var window = new MainWindow { DataContext = NewMain() };
        try
        {
            Pump();
            var host = (ScaleHost)Lay(window, width, height);
            Assert.AreEqual(ScrollBarVisibility.Disabled, host.HorizontalScrollBarVisibility);
            Assert.AreEqual(ScrollBarVisibility.Disabled, host.VerticalScrollBarVisibility);
            Assert.AreEqual(new Size(width - FrameWidth, height - FrameHeight), ((FrameworkElement)host.Content).RenderSize);
        }
        finally { window.Close(); }
    });

    [TestMethod]
    [DataRow(1000, 600, false, false)]
    [DataRow(900, 600, true, false)]
    [DataRow(1000, 400, false, true)]
    [DataRow(900, 520, true, true)]   // 가로 막대가 높이를 먹는다
    [DataRow(980, 400, true, true)]   // 세로 막대가 너비를 먹는다
    public void Scroll_bars_appear_only_where_the_content_does_not_fit(int width, int height, bool horizontal, bool vertical) =>
        Assert.AreEqual((horizontal, vertical), ScaleHost.BarsNeeded(new Size(width, height), new Size(960, 500), 40));

    [TestMethod]
    [DataRow(300, 100, 0, 0)]      // 오른쪽으로 나간 창은 왼쪽으로 민다
    [DataRow(-50, 200, 0, 20)]     // 왼쪽과 아래로 나간 창
    [DataRow(0, 10, 0, 10)]        // 들어와 있으면 그대로
    public void A_window_that_sticks_out_is_pushed_back_into_the_work_area(int x, int y, int left, int top) =>
        Assert.AreEqual(new Point(left, top == 0 ? 20 : top), UiScale.Inside(new Rect(x, y, 1024, 700), new Rect(0, 0, 1024, 720)));

    private static Size BaseMin(Window window) => window switch
    {
        MainWindow => new Size(980, 560),
        ProfileEditorWindow => new Size(680, 480),
        ButtonEditorWindow => new Size(640, 460),
        _ => new Size(480, 300),
    };

    private static IEnumerable<(Window Window, IEnumerable<Action> Pages)> ScaledWindows()
    {
        var main = NewMain();
        yield return (new MainWindow { DataContext = main }, Enum.GetValues<AppPage>().Select(p => (Action)(() => main.Page = p)));

        var profile = Profile.FromWindow(new WindowInfo("t", "a.exe", "", @"C:\a.exe"), new WindowConfiguration { Width = 300, Height = 200 }, "A");
        var editor = new ProfileEditorViewModel(profile, EditorPage.General, _ => false, () => [], new NoWindows(), null!, k => k);
        yield return (new ProfileEditorWindow { DataContext = editor }, Enum.GetValues<EditorPage>().Select(p => (Action)(() => editor.Page = p)));

        var button = new ButtonEditorViewModel(new OverlayButton { Id = "b", Name = "B", Width = 300, Height = 200 }, () => null, k => k);
        yield return (new ButtonEditorWindow { DataContext = button }, Enum.GetValues<ButtonPage>().Select(p => (Action)(() => button.Page = p)));

        var row = new WindowRow(1, new WindowInfo("Scene"), 10, new PixelRect(0, 0, 10, 10), false, false);
        yield return (new WindowPickerWindow([row]), [() => { }]);
    }

    /// <summary>스크롤을 끝까지 쓰면 전부 보일 수 있는가. 스크롤되지 않는 쪽으로 잘린 것은 닿을 수 없다.</summary>
    private static bool CanReach(FrameworkElement element, FrameworkElement root)
    {
        FrameworkElement from = element;
        for (FrameworkElement? at = element; at is not null; at = VisualTreeHelper.GetParent(at) as FrameworkElement)
        {
            var bounds = at == from ? new Rect(from.RenderSize) : BoundsIn(from, at);
            if (at is ScrollContentPresenter { TemplatedParent: ScrollViewer scroll })
            {
                const double slack = 0.5;
                if (scroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled
                    ? bounds.Left < -slack || bounds.Right > at.RenderSize.Width + slack
                    : bounds.Left + scroll.HorizontalOffset < -slack || bounds.Right + scroll.HorizontalOffset > scroll.ExtentWidth + slack) return false;
                if (scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled
                    ? bounds.Top < -slack || bounds.Bottom > at.RenderSize.Height + slack
                    : bounds.Top + scroll.VerticalOffset < -slack || bounds.Bottom + scroll.VerticalOffset > scroll.ExtentHeight + slack) return false;
                from = at;
            }
            else if (LayoutInformation.GetLayoutClip(at)?.Bounds is { } clip)
            {
                clip.Inflate(0.5, 0.5);
                if (!clip.Contains(bounds)) return false;
            }
            if (at == root)
            {
                var all = new Rect(root.RenderSize);
                all.Inflate(0.5, 0.5);
                return all.Contains(at == from ? new Rect(from.RenderSize) : BoundsIn(from, root));
            }
        }
        return false;
    }

    /// <summary>화면 읽기 프로그램이나 자동화가 고르는 길(<c>SelectionItemPattern.Select</c>). 클릭 이벤트가 생기지 않는다.</summary>
    private static void Select(RadioButton radio) =>
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(radio).GetPattern(PatternInterface.SelectionItem)!).Select();

    private static void AssertSelectingChangesThePage<T>(Window window, System.ComponentModel.INotifyPropertyChanged model, string property,
        Func<T> page, T[] pages) where T : struct, Enum
    {
        try
        {
            Pump();
            var changes = 0;
            model.PropertyChanged += (_, e) => { if (e.PropertyName == property) changes++; };
            foreach (var target in pages.Skip(1).Append(pages[0]))
            {
                changes = 0;
                Select(PageRadio(window, target));
                Assert.AreEqual(target, page());
                Assert.AreEqual(1, changes, $"{target}: 한 번 고르면 한 번만 바뀌어야 한다");
                CollectionAssert.AreEqual(new[] { target }, pages.Where(p => PageRadio(window, p).IsChecked == true).ToArray());

                Select(PageRadio(window, target));
                Assert.AreEqual(1, changes, "이미 고른 항목을 다시 골라도 바뀌는 것이 없다");
            }

            // 마우스와 스페이스 키가 가는 길.
            changes = 0;
            typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(PageRadio(window, pages[1]), null);
            Assert.AreEqual(pages[1], page());
            Assert.AreEqual(1, changes);
        }
        finally { window.Close(); }
    }

    private static RadioButton PageRadio(Window window, object page) =>
        Radios(window).Single(r => Equals(IsCheckedBinding(r)?.ConverterParameter, page));

    private static RadioButton Radio(Window window, string path) => Radios(window).Single(r => IsCheckedBinding(r)?.Path.Path == path);

    private static Binding? IsCheckedBinding(RadioButton radio) => BindingOperations.GetBinding(radio, ToggleButton.IsCheckedProperty);

    private static IEnumerable<RadioButton> Radios(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()
            .SelectMany(child => (child is RadioButton radio ? [radio] : Array.Empty<RadioButton>()).Concat(Radios(child)));

    private static FrameworkElement Lay(Window window, double width, double height)
    {
        var root = (FrameworkElement)window.Content;
        var size = new Size(width - FrameWidth, height - FrameHeight);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        return root;
    }

    private static Rect BoundsIn(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));

    private static bool IsShown(FrameworkElement element, DependencyObject root)
    {
        for (DependencyObject? at = element; at is not null && at != root; at = VisualTreeHelper.GetParent(at))
            if (at is UIElement { Visibility: not Visibility.Visible }) return false;
        return element.RenderSize.Width > 0;
    }

    private static bool IsCut(FrameworkElement element, FrameworkElement root)
    {
        for (FrameworkElement? at = element; at is not null; at = VisualTreeHelper.GetParent(at) as FrameworkElement)
        {
            var limit = LayoutInformation.GetLayoutClip(at)?.Bounds ?? (at == root ? new Rect(root.RenderSize) : Rect.Empty);
            if (!limit.IsEmpty)
            {
                limit.Inflate(0.5, 0.5);
                if (!limit.Contains(at == element ? new Rect(element.RenderSize) : BoundsIn(element, at))) return true;
            }
            if (at == root) return false;
        }
        return false;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>바인딩이 예약한 일을 마저 돌린다.</summary>
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static MainViewModel NewMain() => new(() => [], new NoWindows(), new ProfileDocument(), _ => null, null!, k => k);

    private sealed class NoWindows : IWindowOperations
    {
        public bool IsWindow(nint window) => false;
        public bool IsMaximized(nint window) => false;
        public bool IsMinimized(nint window) => false;
        public PixelRect? GetRect(nint window) => null;
        public WindowPlacement? GetPlacement(nint window) => null;
        public bool Restore(nint window) => false;
        public bool Maximize(nint window) => false;
        public bool Minimize(nint window) => false;
        public bool Move(nint window, PixelRect rect) => false;
        public bool SetTopmost(nint window, bool topmost) => false;
    }
}
