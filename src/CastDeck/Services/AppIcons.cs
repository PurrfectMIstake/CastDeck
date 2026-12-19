using System.Windows.Media;

namespace CastDeck.Services;

/// <summary>A selectable icon shown on custom app tiles.</summary>
public sealed class AppIconOption
{
    public AppIconOption(string key, string name, string? pathData)
    {
        Key = key;
        Name = name;
        PathData = pathData;
        Geometry = AppIcons.TryParse(pathData);
    }

    /// <summary>Stable key stored in custom-apps.json. Empty for the default monogram.</summary>
    public string Key { get; }

    /// <summary>Friendly name shown in tooltips and accessibility labels.</summary>
    public string Name { get; }

    public string? PathData { get; }

    public Geometry? Geometry { get; }

    public bool HasGeometry => Geometry is not null;

    public bool HasNoGeometry => Geometry is null;
}

/// <summary>Bundled brand marks for the built-in catalog and generic icons for custom apps.</summary>
public static class AppIcons
{
    /// <summary>Picker choices for custom apps; the first entry ("") falls back to the monogram.</summary>
    public static IReadOnlyList<AppIconOption> CustomOptions { get; } =
        new[] { new AppIconOption(string.Empty, "Monogram", null) }
            .Concat(AppIconData.Custom.Select(item => new AppIconOption(item.Key, item.Name, item.Path)))
            .ToArray();

    public static string? ForBuiltin(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return AppIconData.Builtins.TryGetValue(id, out var path) ? path : null;
    }

    public static string? ForCustom(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var trimmed = key.Trim();
        var option = CustomOptions.FirstOrDefault(o =>
            o.Key.Length > 0 && o.Key.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        return option?.PathData;
    }

    /// <summary>Returns the canonical option key, or an empty string when the key is unknown.</summary>
    public static string NormalizeCustomKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        var trimmed = key.Trim();
        var option = CustomOptions.FirstOrDefault(o =>
            o.Key.Length > 0 && o.Key.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        return option?.Key ?? string.Empty;
    }

    /// <summary>Parses SVG path data into a frozen WPF geometry, or returns null when invalid.</summary>
    public static Geometry? TryParse(string? pathData)
    {
        if (string.IsNullOrWhiteSpace(pathData))
        {
            return null;
        }

        try
        {
            // F1 selects the nonzero fill rule, matching SVG's default. WPF's default is even-odd.
            var geometry = Geometry.Parse("F1 " + pathData);
            geometry.Freeze();
            return geometry;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
