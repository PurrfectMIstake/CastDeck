namespace CastDeck.Models;

/// <summary>A named set of TVs that receive commands together.</summary>
public sealed class TvGroupRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public List<string> DeviceSerials { get; set; } = new();
}
