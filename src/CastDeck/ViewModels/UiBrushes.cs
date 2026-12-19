using System.Globalization;
using System.Windows.Media;

namespace CastDeck.ViewModels;

/// <summary>Shared frozen brushes for view-model state colors and service tiles.</summary>
public static class UiBrushes
{
    public static readonly SolidColorBrush Green = Hex("#5AD98C");
    public static readonly SolidColorBrush GreenSoft = Hex("#123325");
    public static readonly SolidColorBrush Amber = Hex("#FFBE5C");
    public static readonly SolidColorBrush AmberSoft = Hex("#3B2B12");
    public static readonly SolidColorBrush Red = Hex("#FF7382");
    public static readonly SolidColorBrush RedSoft = Hex("#3D1A20");
    public static readonly SolidColorBrush Blue = Hex("#6EAEFF");
    public static readonly SolidColorBrush BlueSoft = Hex("#142A47");
    public static readonly SolidColorBrush Muted = Hex("#93A2B6");
    public static readonly SolidColorBrush MutedSoft = Hex("#1A2330");
    public static readonly SolidColorBrush Accent = Hex("#5CE1C3");
    public static readonly SolidColorBrush AccentSoft = Hex("#123B35");
    public static readonly SolidColorBrush Dim = Hex("#66758A");
    public static readonly SolidColorBrush White = Hex("#FFFFFF");
    public static readonly SolidColorBrush Ink = Hex("#061A16");

    public static SolidColorBrush Hex(string hex, byte alpha = 255)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex)!;
            if (alpha != 255)
            {
                color = Color.FromArgb(alpha, color.R, color.G, color.B);
            }

            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch (Exception)
        {
            var fallback = new SolidColorBrush(Color.FromRgb(110, 174, 255));
            fallback.Freeze();
            return fallback;
        }
    }

    /// <summary>Picks a readable foreground color for a tile with the given background.</summary>
    public static SolidColorBrush ContrastForeground(string backgroundHex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(backgroundHex)!;
            var luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
            return luminance > 0.62 ? Hex("#08131F") : Hex("#FFFFFF");
        }
        catch (Exception)
        {
            return White;
        }
    }

    public static string NormalizeHex(string? hex, string fallback = "#6EAEFF")
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        var trimmed = hex.Trim();
        if (!trimmed.StartsWith('#'))
        {
            trimmed = "#" + trimmed;
        }

        return int.TryParse(trimmed[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _) &&
               trimmed.Length is 7 or 9
            ? trimmed
            : fallback;
    }
}
