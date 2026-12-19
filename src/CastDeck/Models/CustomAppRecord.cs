namespace CastDeck.Models;

/// <summary>A user-defined Android TV app package persisted between launches.</summary>
public sealed class CustomAppRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Monogram { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#6EAEFF";
    public string Package { get; set; } = string.Empty;

    /// <summary>Optional key from <c>AppIcons.CustomOptions</c>; empty or null shows the monogram.</summary>
    public string? IconKey { get; set; }
}
