namespace CastDeck.Models;

public enum DiscoveryKind
{
    AdbConnect,
    AdbPairing,
    AdbLegacy,
    AndroidTvRemote,
}

/// <summary>A device or debugging endpoint found on the local network.</summary>
public sealed record DiscoveredEndpoint(
    string Host,
    int Port,
    DiscoveryKind Kind,
    string DisplayName,
    string ServiceType)
{
    public string Endpoint => Port > 0 ? $"{Host}:{Port}" : Host;

    public string KindLabel => Kind switch
    {
        DiscoveryKind.AdbConnect => "Wireless debugging",
        DiscoveryKind.AdbPairing => "Pairing mode",
        DiscoveryKind.AdbLegacy => "Network debugging",
        DiscoveryKind.AndroidTvRemote => "Android TV",
        _ => "Device",
    };

    public string ActionLabel => Kind switch
    {
        DiscoveryKind.AdbPairing => "Pair",
        DiscoveryKind.AdbConnect => "Connect",
        DiscoveryKind.AdbLegacy => "Connect",
        DiscoveryKind.AndroidTvRemote => "Use IP",
        _ => "Use",
    };

    public string Hint => Kind switch
    {
        DiscoveryKind.AdbPairing => "Enter the pairing code shown on your TV.",
        DiscoveryKind.AdbConnect => "ADB debugging is already paired on this TV.",
        DiscoveryKind.AdbLegacy => "Network debugging is listening on port 5555.",
        DiscoveryKind.AndroidTvRemote => "Turn on wireless debugging on this TV to connect.",
        _ => string.Empty,
    };

    public string PortText => Port > 0 ? Port.ToString() : "—";
}
