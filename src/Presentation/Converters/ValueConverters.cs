using System.Globalization;
using System.Windows;
using System.Windows.Data;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Presentation.Converters;

/// <summary>
/// Converts a boolean to Visibility (true = Visible, false = Collapsed).
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is Visibility.Visible;
    }
}

/// <summary>
/// Converts a non-empty string to Visible, empty/null to Collapsed.
/// </summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts an IconKey to a resolved path/URI with caching to prevent blocking DI lookups during UI rendering.
/// </summary>
public sealed class IconKeyToPathConverter : IValueConverter
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> _pathCache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string iconKey)
        {
            return null;
        }

        if (_pathCache.TryGetValue(iconKey, out var cachedPath))
        {
            return cachedPath;
        }

        // Accessing the service from DI via App
        var app = (App?)System.Windows.Application.Current;
        var iconService = (IIconService?)app?.ServiceProvider?.GetService(typeof(IIconService));

        if (iconService == null)
        {
            return null;
        }

        try
        {
            var path = iconService.GetIconPathAsync(iconKey).GetAwaiter().GetResult();
            _pathCache[iconKey] = path;
            return path;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
/// <summary>
/// Converts a ProtocolType to Visibility. 
/// parameter="Home" : Visible if None. 
/// parameter="Session" : Visible if not None.
/// </summary>
public sealed class ProtocolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is NexusTerm.Domain.Enums.ProtocolType protocol)
        {
            string? mode = parameter as string;
            if (mode == "Home")
            {
                return protocol == NexusTerm.Domain.Enums.ProtocolType.None ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                return protocol != NexusTerm.Domain.Enums.ProtocolType.None ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts a non-null value to Visible, null to Collapsed.
/// </summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value != null ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Inverts a boolean value (true → false, false → true).
/// </summary>
public sealed class InvertBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? false : true;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? false : true;
    }
}

/// <summary>
/// Converts a null value to Visible, non-null to Collapsed.
/// </summary>
public sealed class InverseNullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value == null ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts a boolean to Visibility (false = Visible, true = Collapsed).
/// </summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is Visibility.Collapsed;
    }
}

/// <summary>
/// <summary>
/// Converts ToastType to a specific Color for the UI with cached frozen brushes.
/// </summary>
public sealed class ToastTypeToColorConverter : IValueConverter
{
    private static readonly System.Windows.Media.Color SuccessColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#4CAF50");
    private static readonly System.Windows.Media.Color ErrorColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F44336");
    private static readonly System.Windows.Media.Color WarningColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFC107");
    private static readonly System.Windows.Media.Color InfoColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2196F3");

    private static readonly System.Windows.Media.SolidColorBrush SuccessBrush = CreateFrozenBrush(SuccessColor);
    private static readonly System.Windows.Media.SolidColorBrush ErrorBrush = CreateFrozenBrush(ErrorColor);
    private static readonly System.Windows.Media.SolidColorBrush WarningBrush = CreateFrozenBrush(WarningColor);
    private static readonly System.Windows.Media.SolidColorBrush InfoBrush = CreateFrozenBrush(InfoColor);

    private static System.Windows.Media.SolidColorBrush CreateFrozenBrush(System.Windows.Media.Color color)
    {
        var brush = new System.Windows.Media.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ToastType type)
        {
            if (targetType == typeof(System.Windows.Media.Color))
            {
                return type switch
                {
                    ToastType.Success => SuccessColor,
                    ToastType.Error => ErrorColor,
                    ToastType.Warning => WarningColor,
                    _ => InfoColor
                };
            }

            return type switch
            {
                ToastType.Success => SuccessBrush,
                ToastType.Error => ErrorBrush,
                ToastType.Warning => WarningBrush,
                _ => InfoBrush
            };
        }
        return System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Converts an integer Depth to a Thickness Margin for list indentation with cached Thickness values.
/// </summary>
public sealed class DepthToMarginConverter : IValueConverter
{
    private static readonly Thickness[] CachedMargins = Enumerable.Range(0, 32)
        .Select(d => new Thickness(d * 16, 0, 0, 0))
        .ToArray();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int depth && depth >= 0)
        {
            if (depth < CachedMargins.Length)
            {
                return CachedMargins[depth];
            }
            return new Thickness(depth * 16, 0, 0, 0);
        }
        return CachedMargins[0];
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts an integer Depth to an array of integers representing indentation levels.
/// </summary>
public sealed class DepthToIndentsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int depth && depth > 0)
        {
            return System.Linq.Enumerable.Range(0, depth).ToArray();
        }
        return Array.Empty<int>();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts an IconKey to a resolved WPF ImageSource (vector DrawingImage or BitmapImage).
/// </summary>
public sealed class IconKeyToImageSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string iconKey)
        {
            return null;
        }

        return ViewModels.SessionTreeNodeViewModel.ResolveIconImage(iconKey);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts a hex color string (e.g. #FF0000 or #FFFF0000) to a SolidColorBrush with thread-safe cached frozen brushes.
/// </summary>
public sealed class StringToBrushConverter : IValueConverter
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.SolidColorBrush> _brushCache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && !string.IsNullOrWhiteSpace(hex))
        {
            if (_brushCache.TryGetValue(hex, out var cachedBrush))
            {
                return cachedBrush;
            }

            try
            {
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var brush = new System.Windows.Media.SolidColorBrush(color);
                brush.Freeze();
                _brushCache[hex] = brush;
                return brush;
            }
            catch
            {
                // Fallback
            }
        }
        return System.Windows.Media.Brushes.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is System.Windows.Media.SolidColorBrush brush)
        {
            return brush.Color.ToString();
        }
        return "#00000000";
    }
}

/// <summary>
/// Converts a percentage value (0-100) to a width.
/// </summary>
public sealed class PercentageToWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double percent = 0;
        if (value is double d)
        {
            percent = d;
        }
        else if (value is int i)
        {
            percent = i;
        }
        else if (value is float f)
        {
            percent = f;
        }

        double maxWidth = 40;
        if (parameter != null && double.TryParse(parameter.ToString(), out double parsedMax))
        {
            maxWidth = parsedMax;
        }

        double width = (percent / 100.0) * maxWidth;
        return Math.Max(2, Math.Min(maxWidth, width));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}


