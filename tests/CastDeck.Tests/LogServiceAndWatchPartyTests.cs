using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public sealed class LogServiceTests : IDisposable
{
    private readonly string _root;
    private readonly string _logFile;

    public LogServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CastDeckTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _logFile = Path.Combine(_root, "logs", "castdeck.log");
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
    public void WritesEntriesToFileAndNotifiesSubscribers()
    {
        var log = new LogService(_logFile);
        var received = new List<LogEntry>();
        log.EntryAdded += received.Add;

        log.Info("Started.");
        log.Success("Connected.");
        log.Warning("Careful.");
        log.Error("Broke.");

        Assert.Equal(4, received.Count);
        Assert.Equal(LogLevel.Info, received[0].Level);
        Assert.Equal("Started.", received[0].Message);
        Assert.Equal(LogLevel.Warning, received[2].Level);

        var text = File.ReadAllText(_logFile);
        Assert.Contains("[INFO] Started.", text);
        Assert.Contains("[SUCCESS] Connected.", text);
        Assert.Contains("[WARNING] Careful.", text);
        Assert.Contains("[ERROR] Broke.", text);
    }

    [Fact]
    public void Debug_WritesToFileButDoesNotNotifyUi()
    {
        var log = new LogService(_logFile);
        var received = new List<LogEntry>();
        log.EntryAdded += received.Add;

        log.Debug("adb -P 15037 devices -l");

        Assert.Empty(received);
        Assert.Contains("[DEBUG] adb -P 15037 devices -l", File.ReadAllText(_logFile));
    }

    [Fact]
    public void ClearFile_EmptiesLogFile()
    {
        var log = new LogService(_logFile);
        log.Info("First.");
        Assert.True(new FileInfo(_logFile).Length > 0);

        log.ClearFile();

        Assert.Equal(0, new FileInfo(_logFile).Length);
    }

    [Fact]
    public void SubscriberExceptions_DoNotEscapeOrPreventWriting()
    {
        var log = new LogService(_logFile);
        log.EntryAdded += _ => throw new InvalidOperationException("bad subscriber");

        var ex = Record.Exception(() => log.Info("Still logged."));

        Assert.Null(ex);
        Assert.Contains("Still logged.", File.ReadAllText(_logFile));
    }

    [Fact]
    public void RotatesOversizedLogFileOnStartup()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_logFile)!);
        File.WriteAllBytes(_logFile, new byte[(2 * 1024 * 1024) + 16]);

        _ = new LogService(_logFile);

        Assert.False(File.Exists(_logFile));
        Assert.True(File.Exists(_logFile + ".old"));
    }

    [Fact]
    public void SmallLogFileIsNotRotated()
    {
        var first = new LogService(_logFile);
        first.Info("Keep me.");

        _ = new LogService(_logFile);

        Assert.True(File.Exists(_logFile));
        Assert.False(File.Exists(_logFile + ".old"));
        Assert.Contains("Keep me.", File.ReadAllText(_logFile));
    }
}

public class WatchPartyTests
{
    [Fact]
    public async Task NullWatchPartyBackend_IsANoOpExtensionSeam()
    {
        IWatchPartyBackend backend = new NullWatchPartyBackend();

        Assert.Equal("none", backend.Id);
        Assert.False(backend.IsConfigured);

        var session = await backend.CreateSessionAsync(new WatchPartyRequest("g1", "Movie Night", "youtube", null));
        Assert.Null(session);

        var ex = await Record.ExceptionAsync(() => backend.PublishEventAsync(
            new WatchPartySession("s1", "ABC123", null),
            new WatchPartyEvent("heartbeat", DateTimeOffset.UtcNow, "192.168.1.42:5555", "detail")));
        Assert.Null(ex);
    }
}
