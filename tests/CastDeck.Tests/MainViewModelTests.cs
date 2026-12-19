using CastDeck.Models;
using CastDeck.Services;
using CastDeck.ViewModels;
using Xunit;

namespace CastDeck.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _root;
    private readonly AppPaths _paths;
    private readonly LogService _log;
    private readonly LocalStore _store;
    private readonly DiscoveryService _discovery;
    private readonly MainViewModel _vm;

    public MainViewModelTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CastDeckTests", Guid.NewGuid().ToString("N"));
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _log = new LogService(_paths.LogFile);
        _store = new LocalStore(_paths, _log);
        _discovery = new DiscoveryService(_log);
        _vm = new MainViewModel(null, _store, _log, _discovery, _paths);
        _vm.LoadDemoData();
    }

    public void Dispose()
    {
        _vm.Cancel();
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

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 4000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(40);
        }

        Assert.True(condition(), "Condition was not met before the timeout.");
    }

    private static GroupViewModel Group(MainViewModel vm, string name) => vm.Groups.First(g => g.Name == name);

    [Fact]
    public void DemoData_PopulatesDevicesGroupsCustomAppsAndActivity()
    {
        Assert.True(_vm.IsDemoMode);
        Assert.Equal("Preview mode", _vm.AdbStatusText);
        Assert.True(_vm.IsAdbReady);

        Assert.Equal(3, _vm.Devices.Count);
        Assert.Equal(new[] { "Living Room TV", "Bedroom TV", "Kitchen Display" }, _vm.Devices.Select(d => d.Name));
        Assert.Equal(new[] { DeviceConnectionState.Online, DeviceConnectionState.Online, DeviceConnectionState.Offline }, _vm.Devices.Select(d => d.State));
        Assert.True(_vm.HasDevices);
        Assert.False(_vm.HasNoDevices);
        Assert.Equal("3 TVs saved", _vm.DeviceCountLabel);

        Assert.Equal(new[] { "All TVs", "Movie Night", "Whole Home" }, _vm.Groups.Select(g => g.Name));
        Assert.True(_vm.SelectedGroup!.IsAll);
        Assert.True(_vm.SelectedGroup.IsSelected);
        Assert.Equal("All TVs", _vm.SelectedGroupName);
        Assert.False(_vm.CanEditSelectedGroup);
        Assert.Equal(3, _vm.GroupDevices.Count);
        Assert.Equal("2 of 3 TVs online", _vm.GroupSummaryText);
        Assert.Contains("2 connected TVs", _vm.GroupRemoteHint);
        Assert.True(_vm.HasOnlineGroupDevices);

        Assert.Equal(StreamingCatalog.Builtins.Count + 1, _vm.Services.Count);
        var custom = Assert.Single(_vm.CustomServices);
        Assert.Equal("Curiosity Stream", custom.Name);
        Assert.True(custom.IsCustom);
        Assert.True(custom.HasIcon);
        Assert.All(_vm.Services.Where(s => !s.IsCustom), s => Assert.True(s.HasIcon, $"{s.Name} should have an icon."));
        Assert.True(_vm.HasCustomServices);
        Assert.False(_vm.HasNoCustomServices);

        Assert.Equal("2/2 checked", _vm.Services.First(s => s.Id == "youtube").InstalledSummary);
        Assert.Equal("1/2 checked", _vm.Services.First(s => s.Id == "netflix").InstalledSummary);
        Assert.Equal("0/2 checked", custom.InstalledSummary);

        Assert.True(_vm.HasBanner);
        Assert.Contains("Preview mode", _vm.BannerMessage);
        Assert.Equal(4, _vm.Activity.Count);
        Assert.True(_vm.HasActivity);
        Assert.False(_vm.HasNoActivity);
        Assert.Equal(new[] { "INFO", "OK", "INFO", "WARN" }, _vm.Activity.Select(a => a.LevelLabel));
    }

    [Fact]
    public void DemoData_LivingRoomAndBedroomHaveExpectedStatuses()
    {
        var living = _vm.Devices[0];
        Assert.Equal("Netflix", living.CurrentApp);
        Assert.Equal("Playing", living.PlaybackLabel);
        Assert.True(living.PlayPauseCommand.CanExecute(null));
        Assert.False(living.CanReconnect);

        var kitchen = _vm.Devices[2];
        Assert.Equal("Not connected", kitchen.CurrentApp);
        Assert.False(kitchen.IsOnline);
        Assert.True(kitchen.IsNotOnline);
        Assert.True(kitchen.CanReconnect);
        Assert.True(kitchen.HasHint);
        Assert.Contains("Offline", kitchen.HintText);
        Assert.False(kitchen.PlayPauseCommand.CanExecute(null));
        Assert.False(kitchen.StopCommand.CanExecute(null));
        Assert.True(kitchen.ReconnectCommand.CanExecute(null));

        Assert.Equal(3, _vm.Devices.Select(d => d.Serial).Distinct().Count());
        Assert.Contains("192.168.1.42:5555", living.Serial);
    }

    [Fact]
    public void SelectingGroup_FiltersDevicesAndUpdatesSummaries()
    {
        _vm.SelectGroupCommand.Execute(Group(_vm, "Movie Night"));

        Assert.Equal("Movie Night", _vm.SelectedGroupName);
        Assert.True(_vm.CanEditSelectedGroup);
        Assert.Equal(new[] { "Living Room TV", "Bedroom TV" }, _vm.GroupDevices.Select(d => d.Name));
        Assert.Equal("2 of 2 TVs online", _vm.GroupSummaryText);
        Assert.Contains("2 connected TVs", _vm.GroupRemoteHint);
        Assert.Equal("1/2 TVs", _vm.Services.First(s => s.Id == "netflix").InstalledSummary);
        Assert.Equal("2/2 TVs", _vm.Services.First(s => s.Id == "disneyplus").InstalledSummary);
        Assert.Equal("1/2 TVs", _vm.Services.First(s => s.Id == "peacock").InstalledSummary);
        Assert.Equal("Not installed", _vm.Services.First(s => s.Id == "appletv").InstalledSummary);
        Assert.True(Group(_vm, "Movie Night").IsSelected);
        Assert.False(Group(_vm, "All TVs").IsSelected);
        Assert.False(Group(_vm, "Whole Home").IsSelected);

        _vm.SelectGroupCommand.Execute(Group(_vm, "Whole Home"));
        Assert.Equal(3, _vm.GroupDevices.Count);
        Assert.Equal("2 of 3 TVs online", _vm.GroupSummaryText);
        Assert.Equal("1/2 checked", _vm.Services.First(s => s.Id == "netflix").InstalledSummary);

        _vm.SelectGroupCommand.Execute(Group(_vm, "All TVs"));
        Assert.False(_vm.CanEditSelectedGroup);
        Assert.True(Group(_vm, "All TVs").IsSelected);
        Assert.Equal(3, _vm.GroupDevices.Count);
    }

    [Fact]
    public async Task GroupCrud_ValidatesInputAndPersistsChanges()
    {
        var living = _vm.Devices[0];
        var kitchen = _vm.Devices[2];

        var emptyName = await _vm.SaveGroupAsync(null, "   ", new[] { living.Serial });
        Assert.False(emptyName.Success);
        Assert.Contains("Enter a name", emptyName.Message);

        var longName = await _vm.SaveGroupAsync(null, new string('G', 33), new[] { living.Serial });
        Assert.False(longName.Success);
        Assert.Contains("32 characters", longName.Message);

        var duplicate = await _vm.SaveGroupAsync(null, "movie night", new[] { living.Serial });
        Assert.False(duplicate.Success);
        Assert.Contains("already exists", duplicate.Message);

        var noTvs = await _vm.SaveGroupAsync(null, "Weekend", Array.Empty<string>());
        Assert.False(noTvs.Success);
        Assert.Contains("at least one TV", noTvs.Message);

        var unknownTv = await _vm.SaveGroupAsync(null, "Weekend", new[] { "10.9.9.9:5555" });
        Assert.False(unknownTv.Success);
        Assert.Contains("at least one TV", unknownTv.Message);

        var created = await _vm.SaveGroupAsync(null, "  Weekend  ", new[] { living.Serial, living.Serial, "bogus" });
        Assert.True(created.Success);
        Assert.Equal("Weekend", created.Message);
        Assert.Equal(4, _vm.Groups.Count);
        Assert.True(_vm.CanEditSelectedGroup);
        Assert.Equal("Weekend", _vm.SelectedGroupName);
        Assert.Equal(new[] { "Living Room TV" }, _vm.GroupDevices.Select(d => d.Name));
        Assert.Equal("1 of 1 TV online", _vm.GroupSummaryText);
        Assert.Equal("Installed", _vm.Services.First(s => s.Id == "netflix").InstalledSummary);
        Assert.Equal("Installed", _vm.Services.First(s => s.Id == "disneyplus").InstalledSummary);
        Assert.Equal("Not installed", _vm.Services.First(s => s.Id == "peacock").InstalledSummary);
        Assert.Contains("Created group “Weekend”", _vm.BannerMessage);
        Assert.Contains(_vm.Activity, a => a.Message.Contains("Created group “Weekend” with 1 TV."));

        var stored = new LocalStore(_paths, _log).LoadGroups();
        Assert.Equal(3, stored.Count);
        Assert.Contains(stored, g => g.Name == "Weekend" && g.DeviceSerials.SequenceEqual(new[] { living.Serial }));

        var weekend = Group(_vm, "Weekend");
        var updated = await _vm.SaveGroupAsync(weekend, "Weekend Crew", new[] { living.Serial, kitchen.Serial });
        Assert.True(updated.Success);
        Assert.Equal("Weekend Crew", _vm.SelectedGroupName);
        Assert.Equal(4, _vm.Groups.Count);
        Assert.Equal(new[] { "Living Room TV", "Kitchen Display" }, _vm.GroupDevices.Select(d => d.Name));
        Assert.Equal("1 of 2 TVs online", _vm.GroupSummaryText);
        Assert.Equal(weekend.Id, _vm.SelectedGroup!.Id);

        var renameToExisting = await _vm.SaveGroupAsync(Group(_vm, "Weekend Crew"), "Whole Home", new[] { living.Serial });
        Assert.False(renameToExisting.Success);
        Assert.Contains("already exists", renameToExisting.Message);

        var deleteAll = await _vm.DeleteGroupAsync(Group(_vm, "All TVs"));
        Assert.False(deleteAll.Success);

        var deleted = await _vm.DeleteGroupAsync(Group(_vm, "Weekend Crew"));
        Assert.True(deleted.Success);
        Assert.Equal(3, _vm.Groups.Count);
        Assert.DoesNotContain(_vm.Groups, g => g.Name == "Weekend Crew");
        Assert.True(_vm.SelectedGroup!.IsAll);
        Assert.Equal(3, _vm.GroupDevices.Count);

        var storedAfterDelete = new LocalStore(_paths, _log).LoadGroups();
        Assert.Equal(2, storedAfterDelete.Count);
        Assert.DoesNotContain(storedAfterDelete, g => g.Name == "Weekend Crew");
    }

    [Fact]
    public async Task CustomApps_ValidateUpdateServicesAndPersist()
    {
        var tooLong = await _vm.AddCustomAppAsync(new string('N', 33), "com.example.longname");
        Assert.False(tooLong.Success);
        Assert.Contains("32 characters", tooLong.Message);

        var badPackage = await _vm.AddCustomAppAsync("Bad", "not a package");
        Assert.False(badPackage.Success);
        Assert.Contains("package", badPackage.Message, StringComparison.OrdinalIgnoreCase);

        var duplicateBuiltin = await _vm.AddCustomAppAsync("My Netflix", "com.netflix.ninja");
        Assert.False(duplicateBuiltin.Success);
        Assert.Contains("already in the catalog", duplicateBuiltin.Message);

        var duplicateCustom = await _vm.AddCustomAppAsync("Curiosity Two", "COM.CURIOSITYSTREAM.ANDROIDTV");
        Assert.False(duplicateCustom.Success);
        Assert.Contains("already in the catalog", duplicateCustom.Message);

        Assert.Single(_vm.CustomServices);
        Assert.Equal(StreamingCatalog.Builtins.Count + 1, _vm.Services.Count);

        var added = await _vm.AddCustomAppAsync("Test App", "com.test.tvapp");
        Assert.True(added.Success);
        Assert.Equal("Added Test App.", added.Message);
        Assert.Equal(2, _vm.CustomServices.Count);
        Assert.Equal(StreamingCatalog.Builtins.Count + 2, _vm.Services.Count);

        var testService = _vm.CustomServices.First(s => s.Name == "Test App");
        Assert.Equal("TA", testService.Monogram);
        Assert.Equal("0/2 checked", testService.InstalledSummary);
        Assert.Contains("Test App", testService.Tooltip);
        Assert.Contains("com.test.tvapp", testService.Tooltip);

        var stored = new LocalStore(_paths, _log).LoadCustomApps();
        Assert.Equal(2, stored.Count);
        Assert.Contains(stored, a => a.Name == "Test App" && a.Package == "com.test.tvapp");

        var builtin = _vm.Services.First(s => s.Id == "youtube");
        await _vm.RemoveCustomAppAsync(builtin);
        Assert.Equal(2, _vm.CustomServices.Count);

        await _vm.RemoveCustomAppAsync(testService);
        Assert.Single(_vm.CustomServices);
        Assert.Equal(StreamingCatalog.Builtins.Count + 1, _vm.Services.Count);
        Assert.DoesNotContain(_vm.Services, s => s.Name == "Test App");

        await _vm.RemoveCustomAppAsync(_vm.CustomServices[0]);
        Assert.Empty(_vm.CustomServices);
        Assert.Equal(StreamingCatalog.Builtins.Count, _vm.Services.Count);
        Assert.False(_vm.HasCustomServices);
        Assert.True(_vm.HasNoCustomServices);
        Assert.Empty(new LocalStore(_paths, _log).LoadCustomApps());
    }

    [Fact]
    public async Task CustomApps_StoreSelectedIconAndFallBackToMonogram()
    {
        var withIcon = await _vm.AddCustomAppAsync("Movie App", "com.test.movieapp", "movie");
        Assert.True(withIcon.Success);

        var movieService = _vm.CustomServices.First(s => s.Name == "Movie App");
        Assert.True(movieService.HasIcon);
        Assert.False(movieService.HasNoIcon);
        Assert.NotNull(movieService.IconGeometry);

        var plain = await _vm.AddCustomAppAsync("Plain App", "com.test.plainapp");
        Assert.True(plain.Success);

        var plainService = _vm.CustomServices.First(s => s.Name == "Plain App");
        Assert.False(plainService.HasIcon);
        Assert.True(plainService.HasNoIcon);
        Assert.Null(plainService.IconGeometry);

        var unknown = await _vm.AddCustomAppAsync("Unknown Icon App", "com.test.unknownicon", "not-a-real-icon");
        Assert.True(unknown.Success);
        var unknownService = _vm.CustomServices.First(s => s.Name == "Unknown Icon App");
        Assert.True(unknownService.HasNoIcon);

        var stored = new LocalStore(_paths, _log).LoadCustomApps();
        Assert.Equal("movie", stored.First(a => a.Package == "com.test.movieapp").IconKey);
        Assert.Null(stored.First(a => a.Package == "com.test.plainapp").IconKey);
        Assert.Null(stored.First(a => a.Package == "com.test.unknownicon").IconKey);
    }

    [Fact]
    public async Task RenameAndRemoveDevice_UpdateStateGroupsAndFiles()
    {
        var living = _vm.Devices[0];
        var bedroom = _vm.Devices[1];

        _vm.RenameDevice(living, "  Lounge TV  ");
        Assert.Equal("Lounge TV", living.Name);
        Assert.Equal("Lounge TV", living.Record.Name);
        Assert.Contains("Renamed TV to “Lounge TV”.", _vm.Activity.Last().Message);
        Assert.Equal("Lounge TV", new LocalStore(_paths, _log).LoadDevices().First(d => d.Serial == living.Serial).Name);

        _vm.RenameDevice(living, "   ");
        Assert.Null(living.Record.Name);
        Assert.Equal("Chromecast with Google TV", living.Name);

        _vm.RenameDevice(living, new string('N', 50));
        Assert.Equal(40, living.Record.Name!.Length);

        _vm.RenameDevice(living, "Lounge TV");

        await _vm.RemoveDeviceAsync(bedroom);
        Assert.Equal(2, _vm.Devices.Count);
        Assert.DoesNotContain(bedroom, _vm.Devices);
        Assert.Equal("Removed Bedroom TV.", _vm.BannerMessage);
        Assert.Equal(2, _vm.GroupDevices.Count);
        Assert.Equal("1 of 2 TVs online", _vm.GroupSummaryText);
        Assert.Equal("2 TVs saved", _vm.DeviceCountLabel);

        var movieNight = Group(_vm, "Movie Night");
        Assert.Equal(new[] { living.Serial }, movieNight.DeviceSerials);
        var wholeHome = Group(_vm, "Whole Home");
        Assert.Equal(new[] { living.Serial, _vm.Devices[1].Serial }, wholeHome.DeviceSerials);

        var storedDevices = new LocalStore(_paths, _log).LoadDevices();
        Assert.Equal(2, storedDevices.Count);
        Assert.DoesNotContain(storedDevices, d => d.Serial == bedroom.Serial);

        var storedGroups = new LocalStore(_paths, _log).LoadGroups();
        Assert.All(storedGroups, g => Assert.DoesNotContain(bedroom.Serial, g.DeviceSerials));
    }

    [Fact]
    public void YoutubeInput_ShowsInlineErrorAndClearsItWhenEdited()
    {
        _vm.YoutubeUrl = "not a youtube link";
        _vm.OpenYoutubeCommand.Execute(null);

        Assert.True(_vm.HasYoutubeError);
        Assert.Equal("Enter a valid YouTube link or 11-character video ID.", _vm.YoutubeError);
        Assert.DoesNotContain(_vm.Activity, a => a.Message.Contains("YouTube"));

        _vm.YoutubeUrl = "https://youtu.be/dQw4w9WgXcQ";
        Assert.False(_vm.HasYoutubeError);
        Assert.Equal(string.Empty, _vm.YoutubeError);

        _vm.OpenYoutubeCommand.Execute(null);
        Assert.False(_vm.HasYoutubeError);
        Assert.Equal("Preview: opened the YouTube video on 2 TVs.", _vm.BannerMessage);
        Assert.Contains(_vm.Activity, a => a.Message == "Preview: opened the YouTube video on 2 TVs." && a.LevelLabel == "OK");
    }

    [Fact]
    public void DemoGroupCommands_UpdateBannerAndActivity()
    {
        var netflix = _vm.Services.First(s => s.Id == "netflix");

        _vm.LaunchServiceCommand.Execute(netflix);
        Assert.Equal("Preview: opened Netflix on 2 TVs.", _vm.BannerMessage);
        Assert.Contains(_vm.Activity, a => a.Message == "Preview: opened Netflix on 2 TVs.");

        _vm.GroupPlayPauseCommand.Execute(null);
        Assert.Equal("Preview: sent play/pause to 2 TVs.", _vm.BannerMessage);

        _vm.GroupStopCommand.Execute(null);
        Assert.Equal("Preview: sent stop to 2 TVs.", _vm.BannerMessage);
        Assert.Contains(_vm.Activity, a => a.Message == "Preview: sent stop to 2 TVs." && a.LevelLabel == "INFO");

        _vm.SelectGroupCommand.Execute(Group(_vm, "Movie Night"));
        _vm.LaunchServiceCommand.Execute(netflix);
        Assert.Equal("Preview: opened Netflix on 2 TVs.", _vm.BannerMessage);
    }

    [Fact]
    public void DemoPerDeviceCommands_OnlyRunForOnlineTvs()
    {
        var living = _vm.Devices[0];
        var kitchen = _vm.Devices[2];

        living.PlayPauseCommand.Execute(null);
        Assert.Equal("Preview: sent play/pause to Living Room TV.", _vm.BannerMessage);

        living.StopCommand.Execute(null);
        Assert.Equal("Preview: sent stop to Living Room TV.", _vm.BannerMessage);

        var before = _vm.BannerMessage;
        kitchen.PlayPauseCommand.Execute(null);
        kitchen.StopCommand.Execute(null);
        Assert.Equal(before, _vm.BannerMessage);
    }

    [Fact]
    public void GroupWithOnlyOfflineTv_DisablesGroupCommands()
    {
        // Demo "Movie Night" has two online TVs; create a fresh selection state via All minus online isn't possible,
        // so verify with a persisted VM that only contains the offline TV.
        var store = new LocalStore(_paths, _log);
        store.SaveDevices(new[] { new DeviceRecord { Serial = "10.0.0.9:5555", Name = "Spare TV", Model = "Mi Box S" } });
        store.SaveGroups(Array.Empty<TvGroupRecord>());
        store.SaveCustomApps(Array.Empty<CustomAppRecord>());

        var vm = new MainViewModel(null, _store, _log, _discovery, _paths);
        try
        {
            Assert.Single(vm.Devices);
            Assert.Equal("Spare TV", vm.Devices[0].Name);
            Assert.False(vm.Devices[0].IsOnline);
            Assert.Equal("0 of 1 TV online", vm.GroupSummaryText);
            Assert.Equal("Connect a TV in this group to use the group remote.", vm.GroupRemoteHint);
            Assert.False(vm.HasOnlineGroupDevices);
            Assert.False(vm.GroupPlayPauseCommand.CanExecute(null));
            Assert.False(vm.GroupStopCommand.CanExecute(null));
            Assert.False(vm.LaunchServiceCommand.CanExecute(null));
            Assert.False(vm.OpenYoutubeCommand.CanExecute(null));
            Assert.Equal("—", vm.Services.First(s => s.Id == "netflix").InstalledSummary);

            vm.GroupStopCommand.Execute(null);
            Assert.False(vm.HasBanner);
        }
        finally
        {
            vm.Cancel();
        }
    }

    [Fact]
    public void Constructor_LoadsPersistedDevicesGroupsAndCustomApps()
    {
        var store = new LocalStore(_paths, _log);
        store.SaveDevices(new[]
        {
            new DeviceRecord { Serial = "10.0.0.4:5555", Name = "Studio TV", Model = "Shield TV", Manufacturer = "NVIDIA", AndroidVersion = "11" },
        });
        var groupId = Guid.NewGuid().ToString("N");
        store.SaveGroups(new[] { new TvGroupRecord { Id = groupId, Name = "Studio", DeviceSerials = new List<string> { "10.0.0.4:5555" } } });
        store.SaveCustomApps(new[]
        {
            new CustomAppRecord { Id = "c1", Name = "Curiosity Stream", Monogram = "CS", ColorHex = "#5CE1C3", Package = "com.curiositystream.androidtv" },
        });

        var vm = new MainViewModel(null, _store, _log, _discovery, _paths);
        try
        {
            Assert.False(vm.IsDemoMode);
            var device = Assert.Single(vm.Devices);
            Assert.Equal("Studio TV", device.Name);
            Assert.Equal("NVIDIA · Shield TV · Android 11", device.IdentityDetails);
            Assert.False(device.IsOnline);

            Assert.Equal(2, vm.Groups.Count);
            Assert.Equal("Studio", vm.Groups[1].Name);
            Assert.Equal(groupId, vm.Groups[1].Id);
            Assert.True(vm.SelectedGroup!.IsAll);

            Assert.Equal(StreamingCatalog.Builtins.Count + 1, vm.Services.Count);
            Assert.Single(vm.CustomServices);
            Assert.Equal("Curiosity Stream", vm.CustomServices[0].Name);
            Assert.Equal("0 of 1 TV online", vm.GroupSummaryText);
            Assert.Empty(vm.Activity);
            Assert.True(vm.HasNoActivity);
        }
        finally
        {
            vm.Cancel();
        }
    }

    [Fact]
    public async Task ScanNetwork_InDemoMode_PublishesSampleEndpoints()
    {
        Assert.False(_vm.HasDiscovered);

        _vm.ScanNetworkCommand.Execute(null);
        Assert.True(_vm.IsScanning);
        Assert.Equal("Scanning…", _vm.ScanButtonText);
        Assert.False(_vm.ScanNetworkCommand.CanExecute(null));

        await WaitUntilAsync(() => !_vm.IsScanning);

        Assert.Equal("Scan network", _vm.ScanButtonText);
        Assert.True(_vm.HasDiscovered);
        Assert.Equal(4, _vm.Discovered.Count);
        Assert.Equal("4 found", _vm.DiscoveredCountText);
        Assert.Contains(_vm.Discovered, e => e.Kind == DiscoveryKind.AdbPairing && e.ActionLabel == "Pair" && e.Port > 0);
        Assert.Contains(_vm.Discovered, e => e.Kind == DiscoveryKind.AdbConnect && e.ActionLabel == "Connect");
        Assert.Contains(_vm.Discovered, e => e.Kind == DiscoveryKind.AdbLegacy && e.Port == 5555);
        var remote = Assert.Single(_vm.Discovered, e => e.Kind == DiscoveryKind.AndroidTvRemote);
        Assert.Equal("Use IP", remote.ActionLabel);
        Assert.Equal("—", remote.PortText);
        Assert.Equal("Preview: found 4 endpoints on your network.", _vm.BannerMessage);
        Assert.True(_vm.ScanNetworkCommand.CanExecute(null));
    }

    [Fact]
    public async Task ReconnectOfflineDevice_InDemoMode_BringsTvOnline()
    {
        var kitchen = _vm.Devices[2];
        Assert.False(kitchen.IsOnline);

        kitchen.ReconnectCommand.Execute(null);
        await WaitUntilAsync(() => kitchen.IsOnline);

        Assert.False(kitchen.CanReconnect);
        Assert.False(kitchen.HasHint);
        Assert.Equal("Home", kitchen.CurrentApp);
        Assert.Equal("Preview: reconnected Kitchen Display.", _vm.BannerMessage);
        Assert.Equal("3 of 3 TVs online", _vm.GroupSummaryText);
        Assert.Contains(_vm.Activity, a => a.Message == "Preview: reconnected Kitchen Display.");
    }

    [Fact]
    public async Task PairAndConnect_WithoutAdb_ReturnHelpfulFailure()
    {
        var pair = await _vm.PairTvAsync("192.168.1.42", "37123", "123456");
        Assert.False(pair.Result.Success);
        Assert.Contains("ADB", pair.Result.Message);
        Assert.Null(pair.SuggestedConnectPort);

        var connect = await _vm.ConnectAndAddTvAsync("192.168.1.42", "5555");
        Assert.False(connect.Success);
        Assert.Contains("ADB", connect.Message);

        var connectValidation = await _vm.ConnectAndAddTvAsync("bad", "5555");
        Assert.False(connectValidation.Success);
    }

    [Fact]
    public void RefreshAndDismissBanner_BehaveInDemoMode()
    {
        _vm.RefreshCommand.Execute(null);
        Assert.Equal("Preview mode: TV statuses are simulated.", _vm.BannerMessage);
        Assert.True(_vm.HasBanner);

        _vm.DismissBannerCommand.Execute(null);
        Assert.False(_vm.HasBanner);

        _vm.DismissBannerCommand.Execute(null);
        Assert.False(_vm.HasBanner);
    }

    [Fact]
    public void ClearActivity_ClearsEntriesAndLogFile()
    {
        Assert.NotEmpty(_vm.Activity);
        Assert.True(new FileInfo(_paths.LogFile).Length > 0);

        _vm.ClearActivityCommand.Execute(null);

        Assert.Empty(_vm.Activity);
        Assert.True(_vm.HasNoActivity);
        Assert.False(_vm.HasActivity);
        Assert.Equal(0, new FileInfo(_paths.LogFile).Length);

        _log.Success("Fresh start.");
        var entry = Assert.Single(_vm.Activity);
        Assert.Equal("Fresh start.", entry.Message);
        Assert.Equal("OK", entry.LevelLabel);
        Assert.True(_vm.HasActivity);
    }

    [Fact]
    public void ActivityList_IsCappedAtThreeHundredEntries()
    {
        for (var i = 0; i < 320; i++)
        {
            _log.Info($"Event {i}");
        }

        Assert.Equal(300, _vm.Activity.Count);
        Assert.Equal("Event 20", _vm.Activity[0].Message);
        Assert.Equal("Event 319", _vm.Activity[^1].Message);
    }

    [Fact]
    public void DebugLogEntries_DoNotAppearInActivity()
    {
        var before = _vm.Activity.Count;
        _log.Debug("only in file");

        Assert.Equal(before, _vm.Activity.Count);
        Assert.Contains("only in file", File.ReadAllText(_paths.LogFile));
    }

    [Fact]
    public void Navigation_SwitchesViewsAndNavSelection()
    {
        Assert.True(_vm.IsCastView);
        Assert.False(_vm.IsDevicesView);
        Assert.False(_vm.IsActivityView);
        Assert.Equal(new[] { "Cast", "TVs", "Activity" }, _vm.NavItems.Select(n => n.Title));
        Assert.Equal(new[] { true, false, false }, _vm.NavItems.Select(n => n.IsSelected));

        _vm.SetSection(AppSection.Devices);
        Assert.True(_vm.IsDevicesView);
        Assert.False(_vm.IsCastView);
        Assert.Equal(new[] { false, true, false }, _vm.NavItems.Select(n => n.IsSelected));

        _vm.SetSection(AppSection.Devices);
        Assert.True(_vm.IsDevicesView);

        _vm.SelectSectionCommand.Execute(AppSection.Activity);
        Assert.True(_vm.IsActivityView);
        Assert.Equal(new[] { false, false, true }, _vm.NavItems.Select(n => n.IsSelected));

        _vm.SelectSectionCommand.Execute("not a section");
        Assert.True(_vm.IsActivityView);
    }

    [Fact]
    public async Task StartAsync_InDemoMode_IsANoOp()
    {
        var ex = await Record.ExceptionAsync(() => _vm.StartAsync());

        Assert.Null(ex);
        Assert.True(_vm.IsDemoMode);
    }
}
