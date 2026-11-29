using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TextScope.App.Converters;

/// <summary>Converts <see cref="bool"/> to <see cref="Visibility"/> ("Invert" parameter negates).</summary>
public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value is Visibility.Visible;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            visible = !visible;
        }

        return visible;
    }
}

/// <summary>True when the value is not null, false otherwise.</summary>
public sealed class NotNullToBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Inverts a boolean value.</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

/// <summary>Formats a double with the given number of decimals (parameter, default 4).</summary>
public sealed class NumberFormatConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var decimals = 4;
        if (parameter is string text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out var parsed))
        {
            decimals = parsed;
        }

        return value switch
        {
            double number => number.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), culture),
            long number => number.ToString("N0", culture),
            int number => number.ToString("N0", culture),
            _ => value?.ToString() ?? string.Empty
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
