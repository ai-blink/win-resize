using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using WindowResizer.App.ViewModels;
using WindowResizer.Core.Overlay;
using WindowResizer.Core.Profiles;
using WindowResizer.Core.Windowing;

namespace WindowResizer.App.Tests;

/// <summary>창을 화면에 띄우지 않고 내용만 배치해서, 고르기 단추의 결과와 좁은 창에서 잘리는 단추를 본다.</summary>
[TestClass]
public sealed class MainWindowLayoutTests
{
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
