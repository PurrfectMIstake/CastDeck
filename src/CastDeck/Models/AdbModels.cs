namespace CastDeck.Models;

/// <summary>One entry from <c>adb devices -l</c>.</summary>
public sealed record AdbDevice(
    string Serial,
    string State,
    string? Model,
    string? Product,
    string? Device,
    string? TransportId);

/// <summary>The currently resumed app on a TV.</summary>
public sealed record ForegroundApp(string Package, string Activity);

/// <summary>A media session reported by <c>dumpsys media_session</c>.</summary>
public sealed record MediaSessionInfo(string Package, bool IsActive, int PlaybackState);

/// <summary>Normalized playback state used by the UI.</summary>
public enum PlaybackStatus
{
    Unknown,
    Idle,
    Playing,
    Paused,
    Buffering,
    Stopped,
}

/// <summary>Connection state of a saved TV.</summary>
public enum DeviceConnectionState
{
    Offline,
    Connecting,
    Online,
    Unauthorized,
    Error,
}

public enum BannerKind
{
    Info,
    Success,
    Warning,
    Error,
}
