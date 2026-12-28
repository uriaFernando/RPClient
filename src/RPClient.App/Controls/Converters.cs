using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace RPClient.App.Controls;

/// <summary>Compara un enum con el parámetro. Sirve para grupos de opciones y para mostrar solo un panel.</summary>
public sealed class IsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        var matches = value?.ToString() == (string)parameter;
        if (targetType != typeof(Visibility)) return matches;
        return matches ? Visibility.Visible : Visibility.Collapsed;
    }

    // Solo cuenta la opción que se marca; la que se desmarca no cambia nada.
    public object ConvertBack(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Enum.Parse(targetType, (string)parameter) : Binding.DoNothing;
}

/// <summary>Visible si el valor es verdadero o tiene texto. Con el parámetro «not», al revés.</summary>
public sealed class ShowConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var show = value switch { bool b => b, string s => s.Trim().Length > 0, _ => value is not null };
        return show != (parameter is "not") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
