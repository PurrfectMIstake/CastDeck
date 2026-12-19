namespace CastDeck.Models;

/// <summary>Describes a streaming app that CastDeck can launch on Android TV.</summary>
public sealed record ServiceDefinition(
    string Id,
    string Name,
    string Monogram,
    string ColorHex,
    IReadOnlyList<string> Packages,
    bool IsCustom = false,
    string? IconPath = null)
{
    /// <summary>The package used when no installed-package list is available.</summary>
    public string PrimaryPackage => Packages.Count > 0 ? Packages[0] : string.Empty;

    /// <summary>Package ids joined for display in tooltips.</summary>
    public string PackageLabel => string.Join(", ", Packages);
}
