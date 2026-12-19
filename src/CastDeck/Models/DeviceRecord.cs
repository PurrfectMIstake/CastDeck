namespace CastDeck.Models;

/// <summary>Persisted information about a TV the user has added.</summary>
public sealed class DeviceRecord
{
    public string Serial { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Model { get; set; }
    public string? Manufacturer { get; set; }
    public string? AndroidVersion { get; set; }
    public DateTimeOffset? LastConnectedUtc { get; set; }
}
