using CastDeck.Models;
using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

public sealed class LocalStoreTests : IDisposable
{
    private readonly string _root;
    private readonly AppPaths _paths;
    private readonly LogService _log;
    private readonly List<LogEntry> _entries = new();
    private readonly LocalStore _store;

    public LocalStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CastDeckTests", Guid.NewGuid().ToString("N"));
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _log = new LogService(_paths.LogFile);
        _log.EntryAdded += entry => _entries.Add(entry);
        _store = new LocalStore(_paths, _log);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of the temp test folder.
        }
    }

    [Fact]
    public void AppPaths_BuildsAllDataLocationsUnderRoot()
    {
        Assert.Equal(_root, _paths.DataRoot);
        Assert.Equal(Path.Combine(_root, "devices.json"), _paths.DevicesFile);
        Assert.Equal(Path.Combine(_root, "groups.json"), _paths.GroupsFile);
        Assert.Equal(Path.Combine(_root, "custom-apps.json"), _paths.CustomAppsFile);
        Assert.Equal(Path.Combine(_root, "tools"), _paths.ToolsDir);
        Assert.Equal(Path.Combine(_root, "logs"), _paths.LogsDir);
        Assert.Equal(Path.Combine(_root, "logs", "castdeck.log"), _paths.LogFile);
    }

    [Fact]
    public void Loads_ReturnEmptyListsWhenFilesAreMissing()
    {
        Assert.Empty(_store.LoadDevices());
        Assert.Empty(_store.LoadGroups());
        Assert.Empty(_store.LoadCustomApps());
    }

    [Fact]
    public void SaveDevices_RoundTripsAllFields()
    {
        var lastConnected = new DateTimeOffset(2026, 12, 18, 10, 30, 0, TimeSpan.Zero);
        var devices = new[]
        {
            new DeviceRecord
            {
                Serial = "192.168.1.42:5555",
                Name = "Living Room TV",
                Model = "Chromecast with Google TV",
                Manufacturer = "Google",
                AndroidVersion = "12",
                LastConnectedUtc = lastConnected,
            },
            new DeviceRecord { Serial = "192.168.1.57:5555" },
        };

        _store.SaveDevices(devices);
        var loaded = new LocalStore(_paths, _log).LoadDevices();

        Assert.Equal(2, loaded.Count);
        Assert.Equal("192.168.1.42:5555", loaded[0].Serial);
        Assert.Equal("Living Room TV", loaded[0].Name);
        Assert.Equal("Chromecast with Google TV", loaded[0].Model);
        Assert.Equal("Google", loaded[0].Manufacturer);
        Assert.Equal("12", loaded[0].AndroidVersion);
        Assert.Equal(lastConnected, loaded[0].LastConnectedUtc);
        Assert.Equal("192.168.1.57:5555", loaded[1].Serial);
        Assert.Null(loaded[1].Name);
        Assert.Null(loaded[1].LastConnectedUtc);
    }

    [Fact]
    public void SaveDevices_WritesCamelCaseIndentedJsonWithoutBom()
    {
        _store.SaveDevices(new[] { new DeviceRecord { Serial = "10.0.0.5:5555", Name = "Den" } });

        var bytes = File.ReadAllBytes(_paths.DevicesFile);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "File should not include a UTF-8 BOM.");

        var json = File.ReadAllText(_paths.DevicesFile);
        Assert.Contains("\"serial\": \"10.0.0.5:5555\"", json);
        Assert.Contains("\"name\": \"Den\"", json);
        Assert.DoesNotContain("\"Serial\"", json);
        Assert.Contains("\n", json);
        Assert.False(File.Exists(_paths.DevicesFile + ".tmp"), "Temp file should be moved into place.");
    }

    [Fact]
    public void SaveDevices_OverwritesPreviousContent()
    {
        _store.SaveDevices(new[] { new DeviceRecord { Serial = "10.0.0.1:5555" }, new DeviceRecord { Serial = "10.0.0.2:5555" } });
        _store.SaveDevices(new[] { new DeviceRecord { Serial = "10.0.0.3:5555" } });

        var loaded = _store.LoadDevices();
        var only = Assert.Single(loaded);
        Assert.Equal("10.0.0.3:5555", only.Serial);
    }

    [Fact]
    public void SaveGroups_RoundTripsGroupsAndSerials()
    {
        var groups = new[]
        {
            new TvGroupRecord { Id = "g1", Name = "Movie Night", DeviceSerials = new List<string> { "192.168.1.42:5555", "192.168.1.57:5555" } },
            new TvGroupRecord { Id = "g2", Name = "Whole Home", DeviceSerials = new List<string>() },
        };

        _store.SaveGroups(groups);
        var loaded = _store.LoadGroups();

        Assert.Equal(2, loaded.Count);
        Assert.Equal("g1", loaded[0].Id);
        Assert.Equal("Movie Night", loaded[0].Name);
        Assert.Equal(new[] { "192.168.1.42:5555", "192.168.1.57:5555" }, loaded[0].DeviceSerials);
        Assert.Equal("g2", loaded[1].Id);
        Assert.Empty(loaded[1].DeviceSerials);
    }

    [Fact]
    public void SaveCustomApps_RoundTripsCustomApps()
    {
        var apps = new[]
        {
            new CustomAppRecord { Id = "c1", Name = "Curiosity Stream", Monogram = "CS", ColorHex = "#5CE1C3", Package = "com.curiositystream.androidtv", IconKey = "movie" },
        };

        _store.SaveCustomApps(apps);
        var loaded = _store.LoadCustomApps();

        var app = Assert.Single(loaded);
        Assert.Equal("c1", app.Id);
        Assert.Equal("Curiosity Stream", app.Name);
        Assert.Equal("CS", app.Monogram);
        Assert.Equal("#5CE1C3", app.ColorHex);
        Assert.Equal("com.curiositystream.androidtv", app.Package);
        Assert.Equal("movie", app.IconKey);
    }

    [Fact]
    public void LoadDevices_LogsWarningAndReturnsEmptyForCorruptJson()
    {
        File.WriteAllText(_paths.DevicesFile, "{ this is not valid json ]");

        var loaded = _store.LoadDevices();

        Assert.Empty(loaded);
        var warning = Assert.Single(_entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("devices.json", warning.Message);
        Assert.Contains("empty list", warning.Message);
    }

    [Fact]
    public void LoadGroups_LogsWarningAndReturnsEmptyForWrongShape()
    {
        File.WriteAllText(_paths.GroupsFile, "{\"not\": \"an array\"}");

        Assert.Empty(_store.LoadGroups());
        Assert.Contains(_entries, e => e.Level == LogLevel.Warning && e.Message.Contains("groups.json"));
    }

    [Fact]
    public void LoadCustomApps_ReturnsEmptyForBlankOrNullJson()
    {
        File.WriteAllText(_paths.CustomAppsFile, "   ");

        Assert.Empty(_store.LoadCustomApps());
        Assert.Empty(_entries);

        File.WriteAllText(_paths.CustomAppsFile, "null");
        Assert.Empty(_store.LoadCustomApps());
        Assert.Empty(_entries);
    }

    [Fact]
    public void LoadDevices_AcceptsCaseInsensitivePropertyNames()
    {
        File.WriteAllText(_paths.DevicesFile, "[{\"Serial\":\"10.0.0.9:5555\",\"Name\":\"Office\"}]");

        var device = Assert.Single(_store.LoadDevices());

        Assert.Equal("10.0.0.9:5555", device.Serial);
        Assert.Equal("Office", device.Name);
    }
}
