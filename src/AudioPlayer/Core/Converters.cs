using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using AudioPlayer.Models;

namespace AudioPlayer.Core;

public sealed class SecondsConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        double s = v is double d ? d : 0;
        if (s <= 0) return "—";
        var ts = TimeSpan.FromSeconds(s);
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss");
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Formata double? com o formato do parâmetro; null → "—".</summary>
public sealed class NumberConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) =>
        v is double d ? d.ToString(p as string ?? "0.0", c) : "—";
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) =>
        double.TryParse(v as string, NumberStyles.Float, c, out var d) ? d : Binding.DoNothing;
}

public sealed class StateIconConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v switch
    {
        TrackState.Playing => "▶",
        TrackState.Played => "✓",
        TrackState.Missing => "⚠",
        _ => "",
    };
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class StateBrushConverter : IValueConverter
{
    private static readonly Brush Live = new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C));
    private static readonly Brush Done = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
    private static readonly Brush Miss = new SolidColorBrush(Color.FromRgb(0xF3, 0x9C, 0x12));
    private static readonly Brush Normal = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEC));
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v switch
    {
        TrackState.Playing => Live, TrackState.Played => Done, TrackState.Missing => Miss, _ => Normal,
    };
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class NotNullVisConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        bool has = v is string s ? s.Length > 0 : v != null;
        if (p as string == "invert") has = !has;
        return has ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class DbTextConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) =>
        v is double d ? (d <= -60 ? "-∞" : d.ToString("0.0", CultureInfo.InvariantCulture)) : "";
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class NotNullBoolConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v != null;
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>"#RRGGBB" → pincel, com opacidade opcional (parâmetro 0..1).</summary>
public sealed class ColorBrushConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        if (v is not string str || str.Length == 0) return Brushes.Transparent;
        try
        {
            var col = (Color)ColorConverter.ConvertFromString(str);
            if (p is string ps && double.TryParse(ps, NumberStyles.Float, CultureInfo.InvariantCulture, out var a)) col.A = (byte)(255 * Math.Clamp(a, 0, 1));
            var b = new SolidColorBrush(col); b.Freeze(); return b;
        }
        catch { return Brushes.SteelBlue; }
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Mostra "✕" no botão "sem cor" da paleta.</summary>
public sealed class NoColorMarkConverter : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v is string s && s.Length == 0 ? "✕" : "";
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}
