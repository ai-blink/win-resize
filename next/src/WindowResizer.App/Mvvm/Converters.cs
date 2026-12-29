using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WindowResizer.App.Mvvm;

/// <summary>
/// 값이 매개변수와 같으면 true. 사이드바 RadioButton 의 IsChecked 에 양방향으로 쓴다. 클릭 명령에 걸면 화면 읽기 프로그램이나
/// 자동화가 고를 때(<c>SelectionItemPattern.Select</c>, 클릭이 생기지 않는다) 표시만 바뀐다. 꺼지는 쪽은 아무 값도 돌려주지 않는다.
/// </summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter! : Binding.DoNothing;
}

/// <summary>값이 매개변수와 같으면 Visible, 아니면 Collapsed. 사이드바 페이지 전환에 쓴다.</summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals(value, parameter) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>bool 을 리소스 문자열 "예"/"아니오"로. 표시 언어를 따른다.</summary>
public sealed class YesNoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current?.TryFindResource(value is true ? "Common.Yes" : "Common.No") as string
        ?? (value is true ? "Yes" : "No");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// 값을 리소스 문자열로. 키는 매개변수 접두 + 값 이름이다: <c>Strategy.</c> + <c>ExecutablePath</c>.
/// 콤보 상자가 enum 값을 들고 있으면서 표시 언어를 따르게 한다.
/// </summary>
public sealed class ResourceTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = (parameter as string ?? "") + value;
        return Application.Current?.TryFindResource(key) as string ?? value?.ToString() ?? "";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>빈 대상 문자열을 리소스 "모든 창"으로.</summary>
public sealed class TargetTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s && s.Length > 0
            ? s
            : Application.Current?.TryFindResource("Profiles.AllWindows") as string ?? "*";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
