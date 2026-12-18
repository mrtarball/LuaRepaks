using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuaToolsGui;

/// <summary>
/// Loads an image path/URL into a cached, downscaled <see cref="BitmapImage"/>.
/// Local files load with <see cref="BitmapCacheOption.OnLoad"/> and are frozen immediately so disk handles
/// are never locked; remote URLs reuse the cached <see cref="BitmapImage"/> instance across tab switches
/// and honor optional <c>ConverterParameter</c> <c>DecodePixelWidth</c> to avoid full-res UI-thread decodes.
/// </summary>
public class ImagePathToSourceConverter : IValueConverter
{
    private const int MaxCacheEntries = 320;
    private static readonly ConcurrentDictionary<string, BitmapImage> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void ClearCache() => Cache.Clear();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s)) return null;

        int decodeWidth = 0;
        if (parameter is int iw && iw > 0) decodeWidth = iw;
        else if (parameter is string ps && int.TryParse(ps, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
            decodeWidth = parsed;

        string key = decodeWidth > 0 ? $"{decodeWidth}|{s}" : s;
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        try
        {
            var uri = new Uri(s, UriKind.Absolute);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            if (uri.IsFile)
            {
                // Local files: decode eagerly and release the OS file handle so cache clearing works.
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            }
            else
            {
                // Remote URLs: let WPF's async HTTP loader + WinINet disk cache handle streaming off-UI.
                bmp.CacheOption = BitmapCacheOption.Default;
            }

            if (decodeWidth > 0)
                bmp.DecodePixelWidth = decodeWidth;

            bmp.UriSource = uri;
            bmp.EndInit();

            if (!uri.IsFile)
            {
                // Evict transiently failed remote loads so revisiting a tab can retry cleanly.
                bmp.DownloadFailed += (_, _) => Cache.TryRemove(key, out _);
                bmp.DecodeFailed += (_, _) => Cache.TryRemove(key, out _);
            }
            else if (bmp.CanFreeze)
            {
                bmp.Freeze();
            }

            if (Cache.Count >= MaxCacheEntries)
                Cache.Clear();

            Cache[key] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class NullToCollapsedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class MinHeightToVisibilityConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        bool hasContent = values.Length > 0 && values[0] is true;
        double available = values.Length > 1 && values[1] is double h ? h : 0;
        double min = double.TryParse(parameter?.ToString(), NumberStyles.Any,
                                     CultureInfo.InvariantCulture, out double m) ? m : 0;

        return hasContent && available >= min ? Visibility.Visible : Visibility.Collapsed;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class EqualityMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is null || values.Length < 2 || values.Any(v => v is null)) return false;
        var first = System.Convert.ToInt64(values[0]);
        return values.Skip(1).All(v => System.Convert.ToInt64(v) == first);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class FilterOptionDisplayConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s ? s switch
        {
            "Any" => Resources.Strings.Manage_Opt_Any,
            "Free" => Resources.Strings.Manage_Opt_Free,
            "Paid" => Resources.Strings.Manage_Opt_Paid,
            "Hide adult" => Resources.Strings.Manage_Content_HideAdult,
            "Adult only" => Resources.Strings.Manage_Content_AdultOnly,
            "Recently added" => Resources.Strings.Manage_Sort_RecentlyAdded,
            "Name (A–Z)" => Resources.Strings.Manage_Sort_NameAZ,
            "Release date (newest)" => Resources.Strings.Manage_Sort_ReleaseNewest,
            "Metacritic" => Resources.Strings.Manage_Sort_Metacritic,
            "Most reviewed" => Resources.Strings.Manage_Sort_MostReviewed,
            "All" => Resources.Strings.Manage_PageSize_All,
            _ => s,
        } : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public class StatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Available = CreateFrozen("#22c55e");
    private static readonly SolidColorBrush Unavailable = CreateFrozen("#6b7280");
    private static readonly SolidColorBrush Other = CreateFrozen("#f97316");

    private static SolidColorBrush CreateFrozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        "available" => Available,
        "unavailable" => Unavailable,
        _ => Other,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Converts a hex color string ("#10B981") into a cached frozen SolidColorBrush for theme swatches.</summary>
public class HexToBrushConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex)) return Brushes.Transparent;
        string trimmed = hex.Trim();
        if (Cache.TryGetValue(trimmed, out var cached)) return cached;
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(trimmed));
            b.Freeze();
            if (Cache.Count < 256) Cache[trimmed] = b;
            return b;
        }
        catch { return Brushes.Transparent; }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>True when string value equals ConverterParameter (case-insensitive). Supports two-way RadioButton binding.</summary>
public class StringEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter?.ToString() ?? Binding.DoNothing : Binding.DoNothing;
}

/// <summary>Visible when string value equals ConverterParameter (case-insensitive), Collapsed otherwise.</summary>
public class StringEqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when integer count > 0, Collapsed otherwise.</summary>
public class PositiveCountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int i && i > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
