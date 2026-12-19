namespace CastDeck.Services;

// Extension seam for a future watch-party backend (for example Stream.io / GetStream Chat, Feeds, or Video).
// CastDeck ships with a no-op implementation so device control never depends on a backend.

public sealed record WatchPartyRequest(string GroupId, string GroupName, string? ServiceId, string? MediaReference);

public sealed record WatchPartySession(string SessionId, string JoinCode, Uri? JoinUrl);

public sealed record WatchPartyEvent(string Type, DateTimeOffset TimestampUtc, string? DeviceSerial, string? Detail);

/// <summary>Optional backend for shared rooms, chat, or activity around a multi-TV session.</summary>
public interface IWatchPartyBackend
{
    string Id { get; }

    bool IsConfigured { get; }

    Task<WatchPartySession?> CreateSessionAsync(WatchPartyRequest request, CancellationToken ct = default);

    Task PublishEventAsync(WatchPartySession session, WatchPartyEvent evt, CancellationToken ct = default);
}

/// <summary>Default backend used until a future integration (such as Stream.io) is explicitly added.</summary>
public sealed class NullWatchPartyBackend : IWatchPartyBackend
{
    public string Id => "none";

    public bool IsConfigured => false;

    public Task<WatchPartySession?> CreateSessionAsync(WatchPartyRequest request, CancellationToken ct = default)
    {
        return Task.FromResult<WatchPartySession?>(null);
    }

    public Task PublishEventAsync(WatchPartySession session, WatchPartyEvent evt, CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }
}
