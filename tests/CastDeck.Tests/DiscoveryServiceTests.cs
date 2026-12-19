using System.Diagnostics;
using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public sealed class DiscoveryServiceTests : IDisposable
{
    private readonly string _root;
    private readonly LogService _log;
    private readonly List<LogEntry> _entries = new();
    private readonly DiscoveryService _discovery;

    public DiscoveryServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CastDeckTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _log = new LogService(Path.Combine(_root, "castdeck.log"));
        _log.EntryAdded += _entries.Add;
        _discovery = new DiscoveryService(_log);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public async Task DiscoverMdnsAsync_UsesValidZeroconfArgumentsAndCompletes()
    {
        // Regression: Zeroconf throws ArgumentOutOfRangeException for retries <= 0, which the
        // service used to swallow and report as a failed lookup on every scan.
        var stopwatch = Stopwatch.StartNew();

        var results = await _discovery.DiscoverMdnsAsync();

        stopwatch.Stop();
        Assert.NotNull(results);
        Assert.All(results, e =>
        {
            Assert.True(EndpointUtil.IsValidIPv4(e.Host));
            Assert.InRange(e.Port, 1, 65535);
            Assert.False(string.IsNullOrWhiteSpace(e.ServiceType));
        });
        Assert.DoesNotContain(_entries, e => e.Message.Contains("Parameter 'retries'", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(_entries, e => e.Message.Contains("Parameter 'retryDelayMilliseconds'", StringComparison.OrdinalIgnoreCase));
        // All four service types are resolved by a single 2-second multicast query, not four serialized lookups.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"mDNS discovery took too long: {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task DiscoverMdnsAsync_RespectsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var results = await _discovery.DiscoverMdnsAsync(cts.Token);

        Assert.NotNull(results);
    }

    [Fact]
    public async Task FindConnectPortAsync_ReturnsNullForInvalidHost()
    {
        Assert.Null(await _discovery.FindConnectPortAsync("not-an-ip"));
        Assert.Null(await _discovery.FindConnectPortAsync(string.Empty));
    }

    [Fact]
    public void GetLocalIPv4Addresses_ReturnsOnlyDottedQuads()
    {
        var addresses = DiscoveryService.GetLocalIPv4Addresses();

        Assert.NotNull(addresses);
        Assert.All(addresses, a => Assert.True(EndpointUtil.IsValidIPv4(a), $"Unexpected address '{a}'"));
        Assert.Equal(addresses.Count, addresses.Distinct().Count());
    }
}
