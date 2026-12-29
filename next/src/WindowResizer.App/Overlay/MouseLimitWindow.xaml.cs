using System.Windows;
using System.Windows.Interop;
using WindowResizer.Infrastructure.Windowing;

namespace WindowResizer.App.Overlay;

/// <summary>마우스를 가둔 창 안에 뜨는 "마우스 제한 풀기" 단추. 대상 창의 활성 상태를 뺏지 않는다.</summary>
public partial class MouseLimitWindow : Window
{
    public MouseLimitWindow(Func<string, string> text)
    {
        InitializeComponent();
        Title = text("App.Title") + " - " + text("MouseLimit.Release");
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Win32Windows.MakeOverlayWindow(Handle);
            HwndSource.FromHwnd(Handle)?.AddHook(Win32Windows.NoActivateHook);
        };
        ReleaseButton.Click += (_, _) => ReleaseRequested?.Invoke();
    }

    public nint Handle { get; private set; }

    public event Action? ReleaseRequested;
}
