using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace WinOpt.App.Converters;

/// <summary>Delta % (positive=improved, negative=regressed) -> green / red / muted brush.</summary>
public sealed class DeltaToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Positive = Freeze("#3FB950");
    private static readonly SolidColorBrush Negative = Freeze("#F85149");
    private static readonly SolidColorBrush Neutral  = Freeze("#7D8590");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double d) return Neutral;
        if (d > 0.5) return Positive;
        if (d < -0.5) return Negative;
        return Neutral;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static SolidColorBrush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>Translucent variant for pill backgrounds.</summary>
public sealed class DeltaToSoftBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Positive = Freeze("#283A2C");
    private static readonly SolidColorBrush Negative = Freeze("#3D1F22");
    private static readonly SolidColorBrush Neutral  = Freeze("#22272E");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double d) return Neutral;
        if (d > 0.5) return Positive;
        if (d < -0.5) return Negative;
        return Neutral;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static SolidColorBrush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
