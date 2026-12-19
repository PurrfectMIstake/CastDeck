using System.Text.RegularExpressions;
using CastDeck.Models;

namespace CastDeck.Services;

/// <summary>Built-in streaming app catalog plus helpers for custom Android TV packages.</summary>
public static class StreamingCatalog
{
    public const string YouTubeId = "youtube";
    public const int MaxNameLength = 32;

    private static readonly Regex PackageRegex = new(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$", RegexOptions.Compiled);

    private static readonly string[] CustomPalette =
    {
        "#6EAEFF", "#F59E6C", "#B58CFF", "#5CE1C3", "#FF8FA3", "#FFD166", "#7CD992", "#F78BD8",
    };

    private static readonly Dictionary<string, string> SystemAppNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["com.android.systemui"] = "System UI",
        ["com.android.tv.settings"] = "Settings",
        ["com.android.vending"] = "Play Store",
        ["com.google.android.katniss"] = "Google Assistant",
        ["com.google.android.play.games"] = "Play Games",
        ["com.google.android.inputmethod.latin"] = "Keyboard",
    };

    public static IReadOnlyList<ServiceDefinition> Builtins { get; } = new List<ServiceDefinition>
    {
        new("youtube", "YouTube", "YT", "#FF3B30", new[] { "com.google.android.youtube.tv", "com.google.android.youtube.tvunplugged", "com.google.android.youtube" }, IconPath: AppIcons.ForBuiltin("youtube")),
        new("netflix", "Netflix", "N", "#E50914", new[] { "com.netflix.ninja" }, IconPath: AppIcons.ForBuiltin("netflix")),
        new("disneyplus", "Disney+", "D+", "#2F63FF", new[] { "com.disney.disneyplus" }, IconPath: AppIcons.ForBuiltin("disneyplus")),
        new("primevideo", "Prime Video", "PV", "#00A8E1", new[] { "com.amazon.amazonvideo.livingroom" }, IconPath: AppIcons.ForBuiltin("primevideo")),
        new("max", "Max", "M", "#7B5CFF", new[] { "com.wbd.stream", "com.hbo.hbonow" }, IconPath: AppIcons.ForBuiltin("max")),
        new("hulu", "Hulu", "h", "#1CE783", new[] { "com.hulu.livingroomplus" }, IconPath: AppIcons.ForBuiltin("hulu")),
        new("appletv", "Apple TV", "tv", "#F5F6F8", new[] { "com.apple.atve.androidtv.appletv" }, IconPath: AppIcons.ForBuiltin("appletv")),
        new("peacock", "Peacock", "P", "#F5C518", new[] { "com.peacocktv.peacockandroid" }, IconPath: AppIcons.ForBuiltin("peacock")),
        new("paramountplus", "Paramount+", "P+", "#2D7DFF", new[] { "com.cbs.ott" }, IconPath: AppIcons.ForBuiltin("paramountplus")),
        new("crunchyroll", "Crunchyroll", "CR", "#F47521", new[] { "com.crunchyroll.crunchyroid" }, IconPath: AppIcons.ForBuiltin("crunchyroll")),
        new("tubi", "Tubi", "Tb", "#FA4B32", new[] { "com.tubitv" }, IconPath: AppIcons.ForBuiltin("tubi")),
        new("plutotv", "Pluto TV", "PL", "#FFE04B", new[] { "tv.pluto.android" }, IconPath: AppIcons.ForBuiltin("plutotv")),
        new("plex", "Plex", "Px", "#E5A00D", new[] { "com.plexapp.android" }, IconPath: AppIcons.ForBuiltin("plex")),
        new("jellyfin", "Jellyfin", "JF", "#00A4DC", new[] { "org.jellyfin.androidtv" }, IconPath: AppIcons.ForBuiltin("jellyfin")),
        new("spotify", "Spotify", "S", "#1DB954", new[] { "com.spotify.tv.android" }, IconPath: AppIcons.ForBuiltin("spotify")),
        new("twitch", "Twitch", "Tw", "#9146FF", new[] { "tv.twitch.android.app" }, IconPath: AppIcons.ForBuiltin("twitch")),
    };

    public static IReadOnlyList<ServiceDefinition> Combine(IEnumerable<CustomAppRecord> customApps)
    {
        var list = new List<ServiceDefinition>(Builtins);
        list.AddRange(customApps
            .Where(c => !string.IsNullOrWhiteSpace(c.Package))
            .Select(c => new ServiceDefinition(
                "custom:" + c.Id,
                c.Name,
                c.Monogram,
                c.ColorHex,
                new[] { c.Package },
                IsCustom: true,
                IconPath: AppIcons.ForCustom(c.IconKey))));
        return list;
    }

    public static bool IsValidPackage(string? package)
    {
        return !string.IsNullOrWhiteSpace(package) && PackageRegex.IsMatch(package.Trim());
    }

    public static bool IsYouTubePackage(string? package)
    {
        if (string.IsNullOrWhiteSpace(package))
        {
            return false;
        }

        return Builtins.First(b => b.Id == YouTubeId).Packages.Contains(package, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Returns the first package candidate that appears in the installed package list.</summary>
    public static string? FindInstalledPackage(ServiceDefinition service, IReadOnlyCollection<string>? installedPackages)
    {
        if (installedPackages is null || installedPackages.Count == 0)
        {
            return null;
        }

        foreach (var package in service.Packages)
        {
            if (installedPackages.Contains(package))
            {
                return package;
            }
        }

        return null;
    }

    /// <summary>Returns the package to attempt launching. Falls back to the primary package.</summary>
    public static string ResolveLaunchPackage(ServiceDefinition service, IReadOnlyCollection<string>? installedPackages)
    {
        return FindInstalledPackage(service, installedPackages) ?? service.PrimaryPackage;
    }

    public static string DescribeForegroundPackage(string? package)
    {
        if (string.IsNullOrWhiteSpace(package))
        {
            return "Unknown";
        }

        foreach (var builtin in Builtins)
        {
            if (builtin.Packages.Contains(package, StringComparer.OrdinalIgnoreCase))
            {
                return builtin.Name;
            }
        }

        if (IsLauncherPackage(package))
        {
            return "Home";
        }

        return SystemAppNames.TryGetValue(package, out var friendly) ? friendly : package;
    }

    public static bool IsLauncherPackage(string? package)
    {
        if (string.IsNullOrWhiteSpace(package))
        {
            return false;
        }

        var lower = package.ToLowerInvariant();
        return lower.Contains("launcher") || lower == "com.google.android.apps.tv.launcherx" || lower == "com.google.android.katniss";
    }

    public static CustomAppRecord CreateCustomRecord(
        string? name,
        string? package,
        IEnumerable<CustomAppRecord> existing,
        string? iconKey = null)
    {
        var cleanName = (name ?? string.Empty).Trim();
        var cleanPackage = (package ?? string.Empty).Trim();

        if (cleanName.Length == 0)
        {
            throw new ArgumentException("Enter a name for the app.");
        }

        if (cleanName.Length > MaxNameLength)
        {
            throw new ArgumentException($"Keep the name to {MaxNameLength} characters or fewer.");
        }

        if (!IsValidPackage(cleanPackage))
        {
            throw new ArgumentException("Enter a valid Android package name, for example com.example.tvapp.");
        }

        if (Builtins.Any(b => b.Packages.Contains(cleanPackage, StringComparer.OrdinalIgnoreCase)) ||
            existing.Any(c => c.Package.Equals(cleanPackage, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("That app package is already in the catalog.");
        }

        var normalizedIcon = AppIcons.NormalizeCustomKey(iconKey);
        return new CustomAppRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = cleanName,
            Monogram = MakeMonogram(cleanName),
            ColorHex = PickColor(cleanPackage),
            Package = cleanPackage,
            IconKey = normalizedIcon.Length == 0 ? null : normalizedIcon,
        };
    }

    public static string MakeMonogram(string name)
    {
        var words = name.Split(new[] { ' ', '-', '_', '+' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2)
        {
            return string.Concat(words[0][0], words[1][0]).ToUpperInvariant();
        }

        var word = words.FirstOrDefault() ?? "TV";
        return word.Length >= 2 ? word[..2].ToUpperInvariant() : word.ToUpperInvariant();
    }

    public static string PickColor(string seed)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var c in seed)
            {
                hash ^= c;
                hash *= 16777619u;
            }

            return CustomPalette[(int)(hash % (uint)CustomPalette.Length)];
        }
    }
}
