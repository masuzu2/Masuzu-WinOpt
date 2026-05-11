using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WinOpt.Core.Models;

namespace WinOpt.App.Converters;

/// <summary><c>true</c> -> <see cref="Visibility.Visible"/>, otherwise collapsed.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => (value is bool b && b) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

/// <summary>Inverts a bool. Useful for binding <c>IsEnabled</c> against an <c>IsBusy</c> flag.</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}

/// <summary><c>true</c> -> "✓", <c>false</c> -> "".</summary>
public sealed class BoolToCheckConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => (value is bool b && b) ? "✓" : string.Empty;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string s && s == "✓";
}

/// <summary>Non-null reference / non-empty string -> Visible. Use it to hide preview panes until data lands.</summary>
public sealed class NotNullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null) return Visibility.Collapsed;
        if (value is string s && string.IsNullOrWhiteSpace(s)) return Visibility.Collapsed;
        return Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>
/// Maps a <see cref="SafetyLevel"/> to an accent brush. The colors come from <c>DynamicResource</c>s if available
/// (so they follow the system accent), otherwise fall back to fixed sRGB values.
/// </summary>
public sealed class SafetyLevelToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush SafeBrush     = MakeBrush("#3FB950");  // greenish
    private static readonly SolidColorBrush ModerateBrush = MakeBrush("#D29922");  // amber
    private static readonly SolidColorBrush AdvancedBrush = MakeBrush("#F85149");  // red

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            SafetyLevel.Safe => SafeBrush,
            SafetyLevel.Moderate => ModerateBrush,
            SafetyLevel.Advanced => AdvancedBrush,
            _ => SafeBrush,
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static SolidColorBrush MakeBrush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>Translucent version of <see cref="SafetyLevelToBrushConverter"/> for pill backgrounds.</summary>
public sealed class SafetyLevelToSoftBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush SafeBrush     = MakeBrush("#283A2C");
    private static readonly SolidColorBrush ModerateBrush = MakeBrush("#3A2E1B");
    private static readonly SolidColorBrush AdvancedBrush = MakeBrush("#3D1F22");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            SafetyLevel.Safe => SafeBrush,
            SafetyLevel.Moderate => ModerateBrush,
            SafetyLevel.Advanced => AdvancedBrush,
            _ => SafeBrush,
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static SolidColorBrush MakeBrush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary><see cref="SafetyLevel"/> -> short label like "Safe", "Moderate", "Expert".</summary>
public sealed class SafetyLevelToLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            SafetyLevel.Safe => "SAFE",
            SafetyLevel.Moderate => "MODERATE",
            SafetyLevel.Advanced => "EXPERT",
            _ => "",
        };
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>Active=accent brush, else transparent. For highlighting the active power plan row.</summary>
public sealed class ActiveToAccentBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b && b)
        {
            if (Application.Current?.TryFindResource("SystemAccentColorPrimaryBrush") is Brush accent)
                return accent;
            return new SolidColorBrush(Color.FromArgb(255, 0x40, 0x90, 0xFF));
        }
        return Brushes.Transparent;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>Bytes -> "12.3 GB" or "920 MB", auto-scaled.</summary>
public sealed class BytesToHumanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null) return "—";
        double b;
        try { b = System.Convert.ToDouble(value); } catch { return "—"; }
        if (b <= 0) return "—";
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        int u = 0;
        while (b >= 1024 && u < units.Length - 1) { b /= 1024; u++; }
        return b >= 100 ? $"{b:0} {units[u]}" : $"{b:0.0} {units[u]}";
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>Numeric (0..100) -> formatted percentage string for chips.</summary>
public sealed class RatioToPercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null) return "";
        double v;
        try { v = System.Convert.ToDouble(value); } catch { return ""; }
        if (v <= 1.0) v *= 100;
        return $"{v:0}%";
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>
/// Maps (fraction 0..1, container actual-width) -> pixel width for a manual progress bar fill.
/// We use this instead of a stock ProgressBar so the fill can use a custom gradient brush.
/// </summary>
public sealed class ProgressToWidthMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is null || values.Length < 2) return 0.0;
        double frac = 0, w = 0;
        try { frac = System.Convert.ToDouble(values[0]); } catch { }
        try { w    = System.Convert.ToDouble(values[1]); } catch { }
        if (double.IsNaN(frac) || double.IsInfinity(frac)) frac = 0;
        if (double.IsNaN(w)    || double.IsInfinity(w))    w = 0;
        if (frac < 0) frac = 0;
        if (frac > 1) frac = 1;
        return Math.Max(0, w * frac);
    }
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
