using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using CastDeck.Models;
using CastDeck.Services;

namespace CastDeck.ViewModels;

/// <summary>Application state and orchestration for discovery, groups, launching, and remote control.</summary>
public sealed class MainViewModel : ObservableObject
{
    private const int PlayPauseKeyCode = 85; // KEYCODE_MEDIA_PLAY_PAUSE
    private const int StopKeyCode = 86;      // KEYCODE_MEDIA_STOP

    private readonly AdbClient? _adb;
    private readonly LocalStore _store;
    private readonly LogService _log;
    private readonly DiscoveryService _discovery;
    private readonly AppPaths _paths;
    private readonly IWatchPartyBackend _watchPartyBackend;
    private readonly List<DeviceRecord> _deviceRecords;
    private readonly List<TvGroupRecord> _groupRecords;
    private List<CustomAppRecord> _customApps;

    private readonly Dictionary<string, DateTimeOffset> _lastAutoConnectAttempt = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _autoConnectInFlight = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<DiscoveredEndpoint> _mdnsEndpoints = new();
    private readonly List<DiscoveredEndpoint> _legacyEndpoints = new();

    private CancellationTokenSource? _cts;
    private Task? _monitorTask;
    private Task? _discoveryTask;
    private bool _started;
    private bool _isAdbReady;
    private bool _isScanning;
    private AppSection _selectedSection = AppSection.Cast;
    private GroupViewModel? _selectedGroup;
    private int _onlineGroupCount;
    private int _totalGroupCount;

    private string _youtubeUrl = string.Empty;
    private string _youtubeError = string.Empty;
    private bool _hasYoutubeError;

    private string _bannerMessage = string.Empty;
    private BannerKind _bannerKind = BannerKind.Info;
    private bool _hasBanner;

    public MainViewModel(
        AdbClient? adb,
        LocalStore store,
        LogService log,
        DiscoveryService discovery,
        AppPaths paths,
        IWatchPartyBackend? watchPartyBackend = null)
    {
        _adb = adb;
        _store = store;
        _log = log;
        _discovery = discovery;
        _paths = paths;
        _watchPartyBackend = watchPartyBackend ?? new NullWatchPartyBackend();

        _deviceRecords = _store.LoadDevices();
        _groupRecords = _store.LoadGroups();
        _customApps = _store.LoadCustomApps();

        SelectGroupCommand = new RelayCommand(p => SelectGroup(p as GroupViewModel));
        LaunchServiceCommand = new AsyncRelayCommand(ExecuteLaunchServiceAsync, _ => HasOnlineGroupDevices);
        OpenYoutubeCommand = new AsyncRelayCommand(_ => OpenYoutubeAsync(), _ => HasOnlineGroupDevices);
        GroupPlayPauseCommand = new AsyncRelayCommand(_ => BroadcastKeyAsync(PlayPauseKeyCode, "play/pause"), _ => HasOnlineGroupDevices);
        GroupStopCommand = new AsyncRelayCommand(_ => BroadcastKeyAsync(StopKeyCode, "stop"), _ => HasOnlineGroupDevices);
        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync());
        ScanNetworkCommand = new AsyncRelayCommand(_ => ScanNetworkAsync());
        DismissBannerCommand = new RelayCommand(_ => DismissBanner());
        ClearActivityCommand = new RelayCommand(_ => ClearActivity());
        OpenDataFolderCommand = new RelayCommand(_ => OpenDataFolder());

        SelectSectionCommand = new RelayCommand(p =>
        {
            if (p is AppSection section)
            {
                SetSection(section);
            }
        });

        NavItems.Add(new NavItemViewModel(AppSection.Cast, "Cast", "\uE7F4", new RelayCommand(_ => SetSection(AppSection.Cast))));
        NavItems.Add(new NavItemViewModel(AppSection.Devices, "TVs", "\uE772", new RelayCommand(_ => SetSection(AppSection.Devices))));
        NavItems.Add(new NavItemViewModel(AppSection.Activity, "Activity", "\uE81C", new RelayCommand(_ => SetSection(AppSection.Activity))));
        NavItems[0].IsSelected = true;

        var localIps = DiscoveryService.GetLocalIPv4Addresses();
        LocalNetworkText = localIps.Count > 0 ? $"This PC · {localIps[0]}" : "This PC · No LAN address";
        var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
        VersionText = $"v{version.Major}.{version.Minor}.{version.Build}";

        Devices.CollectionChanged += OnDevicesCollectionChanged;
        _log.EntryAdded += OnLogEntryAdded;

        foreach (var record in _deviceRecords.Where(r => !string.IsNullOrWhiteSpace(r.Serial)))
        {
            Devices.Add(CreateDeviceViewModel(record));
        }

        ReloadServices();

        Groups.Add(GroupViewModel.CreateAll());
        foreach (var group in _groupRecords)
        {
            Groups.Add(GroupViewModel.FromRecord(group));
        }

        _selectedGroup = Groups[0];
        _selectedGroup.IsSelected = true;
        RebuildGroupDevices();
    }

    public bool IsDemoMode { get; private set; }

    public IWatchPartyBackend WatchPartyBackend => _watchPartyBackend;

    public AppPaths Paths => _paths;

    public ObservableCollection<NavItemViewModel> NavItems { get; } = new();

    public ObservableCollection<DeviceViewModel> Devices { get; } = new();

    public ObservableCollection<DeviceViewModel> GroupDevices { get; } = new();

    public ObservableCollection<GroupViewModel> Groups { get; } = new();

    public ObservableCollection<ServiceViewModel> Services { get; } = new();

    public ObservableCollection<ServiceViewModel> CustomServices { get; } = new();

    public ObservableCollection<ActivityEntryViewModel> Activity { get; } = new();

    public ObservableCollection<DiscoveredEndpoint> Discovered { get; } = new();

    public RelayCommand SelectSectionCommand { get; }

    public RelayCommand SelectGroupCommand { get; }

    public AsyncRelayCommand LaunchServiceCommand { get; }

    public AsyncRelayCommand OpenYoutubeCommand { get; }

    public AsyncRelayCommand GroupPlayPauseCommand { get; }

    public AsyncRelayCommand GroupStopCommand { get; }

    public AsyncRelayCommand RefreshCommand { get; }

    public AsyncRelayCommand ScanNetworkCommand { get; }

    public RelayCommand DismissBannerCommand { get; }

    public RelayCommand ClearActivityCommand { get; }

    public RelayCommand OpenDataFolderCommand { get; }

    // ----- Navigation -----

    public AppSection SelectedSection => _selectedSection;

    public bool IsCastView => _selectedSection == AppSection.Cast;

    public bool IsDevicesView => _selectedSection == AppSection.Devices;

    public bool IsActivityView => _selectedSection == AppSection.Activity;

    public void SetSection(AppSection section)
    {
        if (_selectedSection == section)
        {
            return;
        }

        _selectedSection = section;
        foreach (var item in NavItems)
        {
            item.IsSelected = item.Section == section;
        }

        OnPropertiesChanged(nameof(SelectedSection), nameof(IsCastView), nameof(IsDevicesView), nameof(IsActivityView));

        if (section == AppSection.Activity)
        {
            OnActivityChanged();
        }
    }

    // ----- Sidebar / status -----

    public bool IsAdbReady => _isAdbReady;

    public string AdbStatusText => IsDemoMode ? "Preview mode" : (_isAdbReady ? "ADB ready" : "ADB unavailable");

    public Brush AdbStatusBrush => IsDemoMode ? UiBrushes.Accent : (_isAdbReady ? UiBrushes.Green : UiBrushes.Red);

    public Brush AdbStatusSoftBrush => IsDemoMode ? UiBrushes.AccentSoft : (_isAdbReady ? UiBrushes.GreenSoft : UiBrushes.RedSoft);

    public string LocalNetworkText { get; }

    public string VersionText { get; }

    // ----- Operation banner -----

    public bool HasBanner => _hasBanner;

    public string BannerMessage => _bannerMessage;

    public BannerKind BannerKind => _bannerKind;

    public Brush BannerBrush => _bannerKind switch
    {
        BannerKind.Success => UiBrushes.Green,
        BannerKind.Warning => UiBrushes.Amber,
        BannerKind.Error => UiBrushes.Red,
        _ => UiBrushes.Blue,
    };

    public Brush BannerBackground => _bannerKind switch
    {
        BannerKind.Success => UiBrushes.GreenSoft,
        BannerKind.Warning => UiBrushes.AmberSoft,
        BannerKind.Error => UiBrushes.RedSoft,
        _ => UiBrushes.BlueSoft,
    };

    public string BannerGlyph => _bannerKind switch
    {
        BannerKind.Success => "\uE73E",
        BannerKind.Warning => "\uE7BA",
        BannerKind.Error => "\uE783",
        _ => "\uE946",
    };

    // ----- Devices -----

    public bool HasDevices => Devices.Count > 0;

    public bool HasNoDevices => Devices.Count == 0;

    public string DeviceCountLabel => Devices.Count switch
    {
        0 => "No TVs saved",
        1 => "1 TV saved",
        _ => $"{Devices.Count} TVs saved",
    };

    // ----- Groups / casting -----

    public GroupViewModel? SelectedGroup => _selectedGroup;

    public string SelectedGroupName => _selectedGroup?.Name ?? "All TVs";

    public bool CanEditSelectedGroup => _selectedGroup is { IsAll: false };

    public bool HasGroupDevices => _totalGroupCount > 0;

    public bool HasNoGroupDevices => _totalGroupCount == 0;

    public bool HasOnlineGroupDevices => _onlineGroupCount > 0;

    public string GroupSummaryText => _totalGroupCount == 0
        ? "No TVs in this group"
        : $"{_onlineGroupCount} of {_totalGroupCount} {(_totalGroupCount == 1 ? "TV" : "TVs")} online";

    public Brush GroupOnlineBrush => _onlineGroupCount > 0 ? UiBrushes.Green : UiBrushes.Dim;

    public string GroupRemoteHint => _onlineGroupCount == 0
        ? "Connect a TV in this group to use the group remote."
        : $"Sends play/pause and stop to {_onlineGroupCount} connected {(_onlineGroupCount == 1 ? "TV" : "TVs")}. Native apps may take a moment to respond.";

    public string YoutubeUrl
    {
        get => _youtubeUrl;
        set
        {
            if (SetProperty(ref _youtubeUrl, value) && _hasYoutubeError)
            {
                SetYoutubeError(null);
            }
        }
    }

    public string YoutubeError => _youtubeError;

    public bool HasYoutubeError => _hasYoutubeError;

    // ----- Discovery -----

    public bool HasDiscovered => Discovered.Count > 0;

    public string DiscoveredCountText => $"{Discovered.Count} found";

    public bool IsScanning => _isScanning;

    public string ScanButtonText => _isScanning ? "Scanning…" : "Scan network";

    // ----- Activity -----

    public bool HasActivity => Activity.Count > 0;

    public bool HasNoActivity => Activity.Count == 0;

    // ----- Startup / shutdown -----

    public async Task StartAsync()
    {
        if (_started || IsDemoMode)
        {
            return;
        }

        _started = true;
        if (_adb is null)
        {
            SetAdbReady(false);
            _log.Error("ADB helper isn't available. Reinstall CastDeck to restore it.");
            ShowBanner("ADB helper isn't available. Reinstall CastDeck to restore it.", BannerKind.Error);
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var server = await _adb.EnsureServerAsync(ct);
            if (!server.Success)
            {
                SetAdbReady(false);
                _log.Error($"ADB could not start: {server.Message}");
                ShowBanner($"ADB could not start. {server.Message}", BannerKind.Error);
                return;
            }

            SetAdbReady(true);
            _log.Info("CastDeck is ready. Devices are controlled with Android debugging (ADB).");
            _monitorTask = MonitorLoopAsync(ct);
            _discoveryTask = DiscoveryLoopAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Closing.
        }
        catch (Exception ex)
        {
            SetAdbReady(false);
            _log.Error($"Startup failed: {ex.Message}");
            ShowBanner($"CastDeck couldn't start ADB. {ex.Message}", BannerKind.Error);
        }
    }

    /// <summary>Populates sample TVs and groups for UI previews (CASTDECK_DEMO=1). No commands are sent.</summary>
    public void LoadDemoData()
    {
        IsDemoMode = true;

        foreach (var existing in Devices.ToList())
        {
            existing.PropertyChanged -= OnDevicePropertyChanged;
        }

        Devices.Clear();
        _deviceRecords.Clear();
        _groupRecords.Clear();
        _customApps.Clear();

        var youtubePkgs = new[]
        {
            "com.google.android.youtube.tv", "com.netflix.ninja", "com.disney.disneyplus",
            "com.amazon.amazonvideo.livingroom", "com.wbd.stream", "com.hulu.livingroomplus",
            "com.spotify.tv.android", "com.plexapp.android",
        };
        var bedroomPkgs = new[]
        {
            "com.google.android.youtube.tv", "com.disney.disneyplus", "com.amazon.amazonvideo.livingroom",
            "com.peacocktv.peacockandroid", "com.crunchyroll.crunchyroid", "com.plexapp.android", "com.spotify.tv.android",
        };

        var living = new DeviceRecord
        {
            Serial = "192.168.1.42:5555",
            Name = "Living Room TV",
            Model = "Chromecast with Google TV",
            Manufacturer = "Google",
            AndroidVersion = "12",
            LastConnectedUtc = DateTimeOffset.UtcNow,
        };
        var bedroom = new DeviceRecord
        {
            Serial = "192.168.1.57:5555",
            Name = "Bedroom TV",
            Model = "BRAVIA 4K VH2",
            Manufacturer = "Sony",
            AndroidVersion = "11",
            LastConnectedUtc = DateTimeOffset.UtcNow,
        };
        var kitchen = new DeviceRecord
        {
            Serial = "192.168.1.63:5555",
            Name = "Kitchen Display",
            Model = "Mi Box S",
            Manufacturer = "Xiaomi",
            AndroidVersion = "9",
            LastConnectedUtc = DateTimeOffset.UtcNow.AddDays(-2),
        };

        _deviceRecords.AddRange(new[] { living, bedroom, kitchen });

        var livingVm = CreateDeviceViewModel(living);
        livingVm.ProfileLoaded = true;
        livingVm.SetInstalledPackages(youtubePkgs);
        livingVm.SetState(DeviceConnectionState.Online);
        livingVm.ApplyStatus(new ForegroundApp("com.netflix.ninja", ".MainActivity"), PlaybackStatus.Playing);

        var bedroomVm = CreateDeviceViewModel(bedroom);
        bedroomVm.ProfileLoaded = true;
        bedroomVm.SetInstalledPackages(bedroomPkgs);
        bedroomVm.SetState(DeviceConnectionState.Online);
        bedroomVm.ApplyStatus(new ForegroundApp("com.google.android.youtube.tv", ".MainActivity"), PlaybackStatus.Paused);

        var kitchenVm = CreateDeviceViewModel(kitchen);
        kitchenVm.SetState(DeviceConnectionState.Offline, "Offline. Wake the TV and make sure wireless debugging is still on.");

        Devices.Add(livingVm);
        Devices.Add(bedroomVm);
        Devices.Add(kitchenVm);

        _customApps.Add(StreamingCatalog.CreateCustomRecord("Curiosity Stream", "com.curiositystream.androidtv", _customApps, "movie"));

        _groupRecords.Add(new TvGroupRecord
        {
            Name = "Movie Night",
            DeviceSerials = new List<string> { living.Serial, bedroom.Serial },
        });
        _groupRecords.Add(new TvGroupRecord
        {
            Name = "Whole Home",
            DeviceSerials = new List<string> { living.Serial, bedroom.Serial, kitchen.Serial },
        });

        OnDevicesCollectionChanged(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        ReloadServices();
        ReloadGroups(GroupViewModel.AllId);

        _log.Info("CastDeck preview mode started with sample TVs. No ADB commands are sent.");
        _log.Success("Found Chromecast with Google TV at 192.168.1.42.");
        _log.Info("Launched Netflix on Living Room TV and Bedroom TV.");
        _log.Warning("Kitchen Display is offline. Wake the TV and make sure wireless debugging is still on.");
        ShowBanner("Preview mode: sample TVs are shown and no commands are sent.", BannerKind.Info);
        SetAdbReady(true);
    }

    public void Cancel()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // Ignore cancellation failures.
        }

        _log.EntryAdded -= OnLogEntryAdded;
    }

    // ----- Group selection -----

    private void SelectGroup(GroupViewModel? group)
    {
        if (group is null || !Groups.Contains(group))
        {
            return;
        }

        foreach (var candidate in Groups)
        {
            candidate.IsSelected = ReferenceEquals(candidate, group);
        }

        _selectedGroup = group;
        OnPropertiesChanged(nameof(SelectedGroup), nameof(CanEditSelectedGroup), nameof(SelectedGroupName));
        RebuildGroupDevices();
    }

    private void RebuildGroupDevices()
    {
        GroupDevices.Clear();
        if (_selectedGroup is not null)
        {
            foreach (var device in Devices)
            {
                if (_selectedGroup.Includes(device))
                {
                    GroupDevices.Add(device);
                }
            }
        }

        RefreshGroupSummary();
    }

    private void RefreshGroupSummary()
    {
        _totalGroupCount = GroupDevices.Count;
        _onlineGroupCount = GroupDevices.Count(d => d.IsOnline);

        OnPropertiesChanged(
            nameof(HasGroupDevices), nameof(HasNoGroupDevices), nameof(HasOnlineGroupDevices),
            nameof(GroupSummaryText), nameof(GroupRemoteHint), nameof(GroupOnlineBrush));

        LaunchServiceCommand.RaiseCanExecuteChanged();
        OpenYoutubeCommand.RaiseCanExecuteChanged();
        GroupPlayPauseCommand.RaiseCanExecuteChanged();
        GroupStopCommand.RaiseCanExecuteChanged();
        RefreshServiceSummaries();
    }

    private void RefreshServiceSummaries()
    {
        var devices = GroupDevices;
        var total = devices.Count;
        var known = devices.Count(d => d.InstalledPackagesKnown);

        foreach (var service in Services)
        {
            var installed = devices.Count(d => d.InstalledPackagesKnown && d.HasService(service.Definition));
            string summary;
            if (total == 0 || known == 0)
            {
                summary = "—";
            }
            else if (known < total)
            {
                summary = $"{installed}/{known} checked";
            }
            else if (total == 1)
            {
                summary = installed == 1 ? "Installed" : "Not installed";
            }
            else
            {
                summary = installed == 0 ? "Not installed" : $"{installed}/{total} TVs";
            }

            service.InstalledSummary = summary;
        }
    }

    private void ReloadGroups(string? selectId = null)
    {
        var targetId = selectId ?? _selectedGroup?.Id ?? GroupViewModel.AllId;
        Groups.Clear();
        Groups.Add(GroupViewModel.CreateAll());
        foreach (var record in _groupRecords)
        {
            Groups.Add(GroupViewModel.FromRecord(record));
        }

        var target = Groups.FirstOrDefault(g => g.Id == targetId) ?? Groups[0];
        SelectGroup(target);
    }

    // ----- Services catalog -----

    private void ReloadServices()
    {
        Services.Clear();
        CustomServices.Clear();
        foreach (var definition in StreamingCatalog.Combine(_customApps))
        {
            var vm = new ServiceViewModel(definition);
            Services.Add(vm);
            if (vm.IsCustom)
            {
                CustomServices.Add(vm);
            }
        }

        OnPropertiesChanged(nameof(HasCustomServices), nameof(HasNoCustomServices));
        RefreshServiceSummaries();
    }

    public bool HasCustomServices => CustomServices.Count > 0;

    public bool HasNoCustomServices => CustomServices.Count == 0;

    public async Task<(bool Success, string Message)> AddCustomAppAsync(string? name, string? package, string? iconKey = null)
    {
        await Task.CompletedTask;
        try
        {
            var record = StreamingCatalog.CreateCustomRecord(name, package, _customApps, iconKey);
            _customApps.Add(record);
            _store.SaveCustomApps(_customApps);
            ReloadServices();
            _log.Success($"Added custom app “{record.Name}” ({record.Package}).");
            return (true, $"Added {record.Name}.");
        }
        catch (ArgumentException ex)
        {
            return (false, ex.Message);
        }
        catch (Exception ex)
        {
            _log.Error($"Couldn't add the custom app: {ex.Message}");
            return (false, "Couldn't save that custom app.");
        }
    }

    public async Task RemoveCustomAppAsync(ServiceViewModel service)
    {
        await Task.CompletedTask;
        if (!service.IsCustom)
        {
            return;
        }

        var id = service.Id.StartsWith("custom:", StringComparison.Ordinal) ? service.Id["custom:".Length..] : service.Id;
        var record = _customApps.FirstOrDefault(a => a.Id == id);
        if (record is null)
        {
            return;
        }

        _customApps.Remove(record);
        _store.SaveCustomApps(_customApps);
        ReloadServices();
        _log.Info($"Removed custom app “{service.Name}”.");
    }

    // ----- Adding TVs -----

    public async Task<(CommandResult Result, int? SuggestedConnectPort)> PairTvAsync(string? host, string? pairingPortText, string? code)
    {
        if (_adb is null)
        {
            return (CommandResult.Fail("ADB helper isn't available. Reinstall CastDeck."), null);
        }

        if (!EndpointUtil.TryBuildHostPort(host, pairingPortText, out var hostPort, out var normalizedHost, out _, out var error))
        {
            return (CommandResult.Fail(error), null);
        }

        var cleanCode = (code ?? string.Empty).Trim().Replace(" ", string.Empty);
        if (!Regex.IsMatch(cleanCode, @"^\d{6}$"))
        {
            return (CommandResult.Fail("Enter the 6-digit pairing code shown on your TV."), null);
        }

        try
        {
            _log.Info($"Pairing with TV at {normalizedHost}…");
            var result = await _adb.PairAsync(hostPort, cleanCode);
            if (!result.Success)
            {
                _log.Warning($"Pairing with {normalizedHost} failed: {result.Message}");
                return (result, null);
            }

            _log.Success($"Paired with TV at {normalizedHost}.");
            int? suggestedPort = null;
            try
            {
                suggestedPort = await _discovery.FindConnectPortAsync(normalizedHost);
            }
            catch (Exception ex)
            {
                _log.Debug($"Connect-port discovery after pairing failed: {ex.Message}");
            }

            return (CommandResult.Ok("Paired successfully."), suggestedPort);
        }
        catch (Exception ex)
        {
            _log.Error($"Pairing failed: {ex.Message}");
            return (CommandResult.Fail($"Pairing failed: {ex.Message}"), null);
        }
    }

    public async Task<int?> FindConnectPortAsync(string? host, CancellationToken ct = default)
    {
        if (!EndpointUtil.TryNormalizeIPv4(host, out var normalizedHost))
        {
            return null;
        }

        try
        {
            return await _discovery.FindConnectPortAsync(normalizedHost, ct);
        }
        catch (Exception ex)
        {
            _log.Debug($"Couldn't auto-detect connect port: {ex.Message}");
            return null;
        }
    }

    public async Task<CommandResult> ConnectAndAddTvAsync(string? host, string? portText, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (_adb is null)
        {
            return CommandResult.Fail("ADB helper isn't available. Reinstall CastDeck.");
        }

        if (!EndpointUtil.TryBuildHostPort(host, portText, out var endpoint, out _, out _, out var error))
        {
            return CommandResult.Fail(error);
        }

        try
        {
            progress?.Report("Connecting to TV…");
            var connect = await _adb.ConnectAsync(endpoint, TimeSpan.FromSeconds(12), ct);
            if (!connect.Success)
            {
                _log.Warning($"Couldn't connect to {endpoint}: {connect.Message}");
                return CommandResult.Fail(connect.Message, connect.Message);
            }

            var serial = connect.Serial;
            var lastState = connect.DeviceState;
            var online = false;
            var deadline = DateTimeOffset.UtcNow.AddSeconds(10);

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                IReadOnlyList<AdbDevice> entries;
                try
                {
                    entries = await _adb.GetDevicesAsync(ct);
                }
                catch (Exception ex)
                {
                    _log.Debug($"ADB list check failed while adding TV: {ex.Message}");
                    entries = Array.Empty<AdbDevice>();
                }

                var entry = entries.FirstOrDefault(e =>
                    e.Serial.Equals(serial, StringComparison.OrdinalIgnoreCase) ||
                    e.Serial.Equals(endpoint, StringComparison.OrdinalIgnoreCase));
                if (entry is not null)
                {
                    lastState = entry.State;
                    serial = entry.Serial;
                    if (entry.State == "device")
                    {
                        online = true;
                        break;
                    }

                    if (entry.State == "unauthorized")
                    {
                        progress?.Report("Accept the “Allow debugging” prompt on your TV…");
                    }
                }

                if (DateTimeOffset.UtcNow >= deadline)
                {
                    break;
                }

                await Task.Delay(700, ct);
            }

            if (!online)
            {
                string message;
                if (lastState == "unauthorized")
                {
                    message = "The TV is waiting for you to allow debugging. Accept the prompt on your TV, then click Connect & add TV again.";
                }
                else
                {
                    message = "Connected, but the TV didn't become ready in time. Make sure it is awake and wireless debugging is on, then try again.";
                }

                _log.Warning($"TV at {endpoint} did not become ready: {lastState}.");
                return CommandResult.Fail(message);
            }

            progress?.Report("Reading TV details…");

            var existingRecord = _deviceRecords.FirstOrDefault(r => r.Serial.Equals(serial, StringComparison.OrdinalIgnoreCase));
            DeviceViewModel? device;
            if (existingRecord is null)
            {
                existingRecord = new DeviceRecord { Serial = serial, LastConnectedUtc = DateTimeOffset.UtcNow };
                _deviceRecords.Add(existingRecord);
                device = CreateDeviceViewModel(existingRecord);
                Devices.Add(device);
            }
            else
            {
                existingRecord.LastConnectedUtc = DateTimeOffset.UtcNow;
                device = Devices.FirstOrDefault(d => d.Serial.Equals(serial, StringComparison.OrdinalIgnoreCase));
                if (device is null)
                {
                    device = CreateDeviceViewModel(existingRecord);
                    Devices.Add(device);
                }
            }

            PersistDevices();
            device.SetState(DeviceConnectionState.Online);

            // Make sure the newly added TV is visible on the Cast page.
            var allGroup = Groups.FirstOrDefault(g => g.IsAll);
            if (allGroup is not null)
            {
                SelectGroup(allGroup);
            }
            else
            {
                RebuildGroupDevices();
            }

            await RefreshDeviceStatusAsync(device);
            var displayName = device.Name;
            _log.Success($"Added {displayName} ({serial}).");
            ShowBanner($"Added {displayName}.", BannerKind.Success);
            return CommandResult.Ok(displayName);
        }
        catch (OperationCanceledException)
        {
            return CommandResult.Fail("Connecting was cancelled.");
        }
        catch (Exception ex)
        {
            _log.Error($"Couldn't add the TV: {ex.Message}");
            return CommandResult.Fail($"Couldn't add the TV: {ex.Message}");
        }
    }

    private DeviceViewModel CreateDeviceViewModel(DeviceRecord record)
    {
        var device = new DeviceViewModel(
            record,
            d => SendKeyToDeviceAsync(d, PlayPauseKeyCode, "play/pause"),
            d => SendKeyToDeviceAsync(d, StopKeyCode, "stop"),
            d => ReconnectDeviceCommandAsync(d));
        device.PropertyChanged += OnDevicePropertyChanged;
        return device;
    }

    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceViewModel.State) or nameof(DeviceViewModel.InstalledPackagesKnown))
        {
            RefreshGroupSummary();
        }
    }

    // ----- Device management -----

    public void RenameDevice(DeviceViewModel device, string? newName)
    {
        var trimmed = (newName ?? string.Empty).Trim();
        if (trimmed.Length > 40)
        {
            trimmed = trimmed[..40];
        }

        device.Record.Name = trimmed.Length == 0 ? null : trimmed;
        device.RefreshIdentity();
        PersistDevices();
        _log.Info($"Renamed TV to “{device.Name}”.");
    }

    public async Task RemoveDeviceAsync(DeviceViewModel device)
    {
        var name = device.Name;
        try
        {
            if (_adb is not null)
            {
                await _adb.DisconnectAsync(device.Serial);
            }
        }
        catch (Exception ex)
        {
            _log.Debug($"ADB disconnect during removal failed: {ex.Message}");
        }

        Devices.Remove(device);
        _deviceRecords.Remove(device.Record);
        PersistDevices();

        var groupsChanged = false;
        foreach (var group in _groupRecords)
        {
            if (group.DeviceSerials.RemoveAll(s => s.Equals(device.Serial, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                groupsChanged = true;
            }
        }

        if (groupsChanged)
        {
            _store.SaveGroups(_groupRecords);
        }

        _autoConnectInFlight.Remove(device.Serial);
        _lastAutoConnectAttempt.Remove(device.Serial);
        ReloadGroups();
        _log.Info($"Removed {name}.");
        ShowBanner($"Removed {name}.", BannerKind.Info);
    }

    // ----- Group management -----

    public async Task<CommandResult> SaveGroupAsync(GroupViewModel? existing, string? name, IEnumerable<string>? serials)
    {
        await Task.CompletedTask;
        var cleanName = (name ?? string.Empty).Trim();
        if (cleanName.Length == 0)
        {
            return CommandResult.Fail("Enter a name for this group.");
        }

        if (cleanName.Length > 32)
        {
            return CommandResult.Fail("Keep the group name to 32 characters or fewer.");
        }

        if (existing is null || existing.IsAll)
        {
            existing = null;
        }

        if (_groupRecords.Any(g => g.Id != existing?.Id && g.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase)))
        {
            return CommandResult.Fail("A group with that name already exists.");
        }

        var selectedSerials = (serials ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(s => Devices.Any(d => d.Serial.Equals(s, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (selectedSerials.Count == 0)
        {
            return CommandResult.Fail("Select at least one TV for this group.");
        }

        TvGroupRecord record;
        var isNew = existing is null;
        if (existing is not null)
        {
            record = _groupRecords.FirstOrDefault(g => g.Id == existing.Id) ?? new TvGroupRecord { Id = existing.Id };
            if (!_groupRecords.Contains(record))
            {
                _groupRecords.Add(record);
            }

            record.Name = cleanName;
            record.DeviceSerials = selectedSerials;
        }
        else
        {
            record = new TvGroupRecord { Name = cleanName, DeviceSerials = selectedSerials };
            _groupRecords.Add(record);
        }

        _store.SaveGroups(_groupRecords);
        ReloadGroups(record.Id);
        _log.Success($"{(isNew ? "Created" : "Saved")} group “{cleanName}” with {selectedSerials.Count} {(selectedSerials.Count == 1 ? "TV" : "TVs")}.");
        ShowBanner($"{(isNew ? "Created" : "Saved")} group “{cleanName}”.", BannerKind.Success);
        return CommandResult.Ok(cleanName);
    }

    public async Task<CommandResult> DeleteGroupAsync(GroupViewModel? group)
    {
        await Task.CompletedTask;
        if (group is null || group.IsAll)
        {
            return CommandResult.Fail("This group can't be deleted.");
        }

        var record = _groupRecords.FirstOrDefault(g => g.Id == group.Id);
        if (record is null)
        {
            return CommandResult.Fail("That group no longer exists.");
        }

        _groupRecords.Remove(record);
        _store.SaveGroups(_groupRecords);
        ReloadGroups();
        _log.Info($"Deleted group “{record.Name}”.");
        ShowBanner($"Deleted group “{record.Name}”.", BannerKind.Info);
        return CommandResult.Ok();
    }

    // ----- Refresh / discovery loops -----

    private async Task RefreshAsync()
    {
        if (IsDemoMode)
        {
            ShowBanner("Preview mode: TV statuses are simulated.", BannerKind.Info);
            return;
        }

        if (_adb is null)
        {
            ShowBanner("ADB helper isn't available.", BannerKind.Error);
            return;
        }

        try
        {
            var entries = await _adb.GetDevicesAsync();
            ApplyAdbSnapshot(entries);
            await AutoReconnectOfflineAsync(force: true);
            await RefreshOnlineStatusesAsync();
            _log.Debug("Manual refresh completed.");
        }
        catch (Exception ex)
        {
            _log.Warning($"Couldn't refresh TVs: {ex.Message}");
            ShowBanner($"Couldn't refresh TVs. {ex.Message}", BannerKind.Warning);
        }
    }

    private async Task ScanNetworkAsync()
    {
        if (_isScanning)
        {
            return;
        }

        _isScanning = true;
        OnPropertiesChanged(nameof(IsScanning), nameof(ScanButtonText));
        ScanNetworkCommand.RaiseCanExecuteChanged();
        try
        {
            if (IsDemoMode)
            {
                await Task.Delay(900);
                _mdnsEndpoints.Clear();
                _mdnsEndpoints.AddRange(new[]
                {
                    new DiscoveredEndpoint("192.168.1.42", 37123, DiscoveryKind.AdbPairing, "Chromecast with Google TV", "_adb-tls-pairing._tcp.local."),
                    new DiscoveredEndpoint("192.168.1.57", 41235, DiscoveryKind.AdbConnect, "BRAVIA 4K VH2", "_adb-tls-connect._tcp.local."),
                    new DiscoveredEndpoint("192.168.1.72", 0, DiscoveryKind.AndroidTvRemote, "SHIELD Android TV", "_androidtvremote2._tcp.local."),
                });
                _legacyEndpoints.Clear();
                _legacyEndpoints.Add(new DiscoveredEndpoint("192.168.1.63", 5555, DiscoveryKind.AdbLegacy, "Mi Box S", "_adb._tcp.local."));
                PublishDiscovered();
                _log.Info("Preview: network scan found 4 endpoints.");
                ShowBanner("Preview: found 4 endpoints on your network.", BannerKind.Info);
                return;
            }

            var mdns = await _discovery.DiscoverMdnsAsync();
            var legacy = await _discovery.ScanLegacyAsync();
            _mdnsEndpoints.Clear();
            _mdnsEndpoints.AddRange(mdns);
            _legacyEndpoints.Clear();
            _legacyEndpoints.AddRange(legacy);
            PublishDiscovered();

            var count = _mdnsEndpoints.Count + _legacyEndpoints.Count(e => !_mdnsEndpoints.Any(m => m.Host == e.Host && m.Port == e.Port));
            if (count > 0)
            {
                _log.Success($"Network scan found {count} {(count == 1 ? "endpoint" : "endpoints")}.");
                ShowBanner($"Found {count} {(count == 1 ? "endpoint" : "endpoints")} on your network.", BannerKind.Info);
            }
            else
            {
                _log.Info("Network scan finished with no ADB endpoints found.");
                ShowBanner("No ADB endpoints found. Make sure wireless debugging is enabled on your TV, or add it manually.", BannerKind.Info);
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Network scan failed: {ex.Message}");
            ShowBanner($"Network scan failed. {ex.Message}", BannerKind.Warning);
        }
        finally
        {
            _isScanning = false;
            OnPropertiesChanged(nameof(IsScanning), nameof(ScanButtonText));
            ScanNetworkCommand.RaiseCanExecuteChanged();
        }
    }

    private void PublishDiscovered()
    {
        var combined = _mdnsEndpoints
            .Concat(_legacyEndpoints)
            .GroupBy(e => $"{e.Kind}|{e.Host}|{e.Port}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.Kind)
            .ThenBy(e => e.Host, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Port)
            .ToList();

        static string Key(DiscoveredEndpoint e) => $"{e.Kind}|{e.Host}|{e.Port}";
        if (combined.Count == Discovered.Count && combined.Select(Key).SequenceEqual(Discovered.Select(Key)))
        {
            return;
        }

        Discovered.Clear();
        foreach (var endpoint in combined)
        {
            Discovered.Add(endpoint);
        }

        OnPropertiesChanged(nameof(HasDiscovered), nameof(DiscoveredCountText));
    }

    private async Task DiscoveryLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var found = await _discovery.DiscoverMdnsAsync(ct);
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                _mdnsEndpoints.Clear();
                _mdnsEndpoints.AddRange(found);
                PublishDiscovered();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Debug($"mDNS discovery loop error: {ex.Message}");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task MonitorLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (_adb is not null)
            {
                try
                {
                    var entries = await _adb.GetDevicesAsync(ct);
                    ApplyAdbSnapshot(entries);
                    await AutoReconnectOfflineAsync(force: false);
                    await RefreshOnlineStatusesAsync();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _log.Debug($"Monitor loop error: {ex.Message}");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // ----- Online state and status -----

    private void ApplyAdbSnapshot(IReadOnlyList<AdbDevice> entries)
    {
        foreach (var device in Devices.ToList())
        {
            var entry = entries.FirstOrDefault(e => e.Serial.Equals(device.Serial, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                if (device.State != DeviceConnectionState.Connecting)
                {
                    device.SetState(DeviceConnectionState.Offline);
                }

                continue;
            }

            switch (entry.State)
            {
                case "device":
                    device.SetState(DeviceConnectionState.Online);
                    break;
                case "unauthorized":
                    device.SetState(DeviceConnectionState.Unauthorized, "Accept the debugging prompt on your TV.");
                    break;
                case "authorizing":
                case "connecting":
                    if (device.State != DeviceConnectionState.Connecting)
                    {
                        device.SetState(DeviceConnectionState.Connecting);
                    }

                    break;
                case "offline":
                    if (device.State != DeviceConnectionState.Connecting)
                    {
                        device.SetState(DeviceConnectionState.Offline);
                    }

                    break;
                default:
                    if (device.State != DeviceConnectionState.Connecting)
                    {
                        device.SetState(DeviceConnectionState.Error, $"ADB reports this TV as “{entry.State}”.");
                    }

                    break;
            }
        }
    }

    private async Task RefreshOnlineStatusesAsync()
    {
        var online = Devices.Where(d => d.IsOnline).ToList();
        await Task.WhenAll(online.Select(RefreshDeviceStatusAsync));
    }

    private async Task RefreshDeviceStatusAsync(DeviceViewModel device)
    {
        if (_adb is null || !device.IsOnline)
        {
            return;
        }

        if (!await device.CommandLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (!device.IsOnline)
            {
                return;
            }

            if (!device.ProfileLoaded)
            {
                await LoadProfileAsync(device);
            }

            var foregroundTask = _adb.GetForegroundAppAsync(device.Serial);
            var sessionsTask = _adb.GetMediaSessionsAsync(device.Serial);
            await Task.WhenAll(foregroundTask, sessionsTask);

            var foreground = await foregroundTask;
            var sessions = await sessionsTask;
            if (!device.IsOnline)
            {
                return;
            }

            var playback = AdbParsers.ResolvePlaybackStatus(foreground?.Package, sessions);
            device.ApplyStatus(foreground, playback);
        }
        catch (Exception ex)
        {
            _log.Debug($"Status refresh failed for {device.Serial}: {ex.Message}");
        }
        finally
        {
            device.CommandLock.Release();
        }
    }

    private async Task LoadProfileAsync(DeviceViewModel device)
    {
        if (_adb is null)
        {
            return;
        }

        try
        {
            var props = await _adb.GetDevicePropertiesAsync(device.Serial);
            var record = device.Record;
            var changed = false;

            if (!string.IsNullOrWhiteSpace(props.Model) && !string.Equals(record.Model, props.Model, StringComparison.Ordinal))
            {
                record.Model = props.Model;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(props.Manufacturer) && !string.Equals(record.Manufacturer, props.Manufacturer, StringComparison.Ordinal))
            {
                record.Manufacturer = props.Manufacturer;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(props.AndroidVersion) && !string.Equals(record.AndroidVersion, props.AndroidVersion, StringComparison.Ordinal))
            {
                record.AndroidVersion = props.AndroidVersion;
                changed = true;
            }

            record.LastConnectedUtc = DateTimeOffset.UtcNow;
            device.ProfileLoaded = true;
            device.RefreshIdentity();
            if (changed)
            {
                PersistDevices();
            }
        }
        catch (Exception ex)
        {
            _log.Debug($"Couldn't read device properties for {device.Serial}: {ex.Message}");
            device.ProfileLoaded = true;
        }

        try
        {
            var packages = await _adb.GetInstalledPackagesAsync(device.Serial);
            device.SetInstalledPackages(packages);
        }
        catch (Exception ex)
        {
            _log.Debug($"Couldn't read installed apps for {device.Serial}: {ex.Message}");
        }
    }

    // ----- Auto reconnect -----

    private Task AutoReconnectOfflineAsync(bool force)
    {
        if (_adb is null)
        {
            return Task.CompletedTask;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var device in Devices.Where(d => d.State is DeviceConnectionState.Offline or DeviceConnectionState.Error).ToList())
        {
            if (_autoConnectInFlight.Contains(device.Serial))
            {
                continue;
            }

            if (!force && _lastAutoConnectAttempt.TryGetValue(device.Serial, out var last) && now - last < TimeSpan.FromSeconds(12))
            {
                continue;
            }

            _lastAutoConnectAttempt[device.Serial] = now;
            _autoConnectInFlight.Add(device.Serial);
            _ = AutoReconnectDeviceAsync(device);
        }

        return Task.CompletedTask;
    }

    private async Task AutoReconnectDeviceAsync(DeviceViewModel device)
    {
        try
        {
            await ReconnectDeviceAsync(device, manual: false);
        }
        catch (Exception ex)
        {
            _log.Debug($"Auto-reconnect error for {device.Serial}: {ex.Message}");
        }
        finally
        {
            _autoConnectInFlight.Remove(device.Serial);
        }
    }

    private async Task ReconnectDeviceCommandAsync(DeviceViewModel device)
    {
        await ReconnectDeviceAsync(device, manual: true);
    }

    private async Task ReconnectDeviceAsync(DeviceViewModel device, bool manual)
    {
        if (_adb is null && !IsDemoMode)
        {
            if (manual)
            {
                ShowBanner("ADB helper isn't available.", BannerKind.Error);
            }

            return;
        }

        if (device.State == DeviceConnectionState.Connecting || device.IsOnline)
        {
            return;
        }

        if (IsDemoMode)
        {
            device.SetState(DeviceConnectionState.Connecting);
            await Task.Delay(700);
            device.SetState(DeviceConnectionState.Online);
            device.ApplyStatus(new ForegroundApp("com.google.android.tvlauncher", ".MainActivity"), PlaybackStatus.Unknown);
            _log.Success($"Preview: reconnected {device.Name}.");
            ShowBanner($"Preview: reconnected {device.Name}.", BannerKind.Success);
            return;
        }

        if (_adb is null)
        {
            return;
        }

        _lastAutoConnectAttempt[device.Serial] = DateTimeOffset.UtcNow;
        AdbConnectResult connect;

        await device.CommandLock.WaitAsync();
        try
        {
            device.SetState(DeviceConnectionState.Connecting);
            connect = await _adb.ConnectAsync(device.Serial, manual ? TimeSpan.FromSeconds(15) : TimeSpan.FromSeconds(8));

            if (connect.Success)
            {
                var entryState = connect.DeviceState;
                try
                {
                    var entries = await _adb.GetDevicesAsync();
                    var entry = entries.FirstOrDefault(e =>
                        e.Serial.Equals(device.Serial, StringComparison.OrdinalIgnoreCase) ||
                        e.Serial.Equals(connect.Serial, StringComparison.OrdinalIgnoreCase));
                    if (entry is not null)
                    {
                        entryState = entry.State;
                    }
                }
                catch (Exception ex)
                {
                    _log.Debug($"ADB verification failed after reconnect: {ex.Message}");
                }

                switch (entryState)
                {
                    case "device":
                        device.SetState(DeviceConnectionState.Online);
                        break;
                    case "unauthorized":
                        device.SetState(DeviceConnectionState.Unauthorized, "Accept the debugging prompt on your TV.");
                        break;
                    case "offline":
                        device.SetState(DeviceConnectionState.Offline, "The TV is offline. Wake it up and try again.");
                        break;
                    default:
                        device.SetState(DeviceConnectionState.Error, $"ADB reports this TV as “{entryState}”.");
                        break;
                }
            }
            else
            {
                device.SetState(DeviceConnectionState.Error, connect.Message);
            }
        }
        finally
        {
            device.CommandLock.Release();
        }

        if (connect.Success && device.IsOnline)
        {
            await RefreshDeviceStatusAsync(device);
            if (manual)
            {
                _log.Success($"Reconnected to {device.Name}.");
                ShowBanner($"Reconnected to {device.Name}.", BannerKind.Success);
            }
            else
            {
                _log.Info($"Reconnected to {device.Name}.");
            }
        }
        else if (manual)
        {
            var message = device.State == DeviceConnectionState.Unauthorized
                ? device.HintText
                : (string.IsNullOrWhiteSpace(connect.Message) ? device.HintText : connect.Message);
            _log.Warning($"Couldn't reconnect to {device.Name}. {message}");
            ShowBanner($"Couldn't reconnect to {device.Name}. {message}", BannerKind.Warning);
        }
        else
        {
            _log.Debug($"Auto-reconnect failed for {device.Name}: {device.HintText}");
        }
    }

    // ----- Launches and remote control -----

    private async Task ExecuteLaunchServiceAsync(object? parameter)
    {
        if (parameter is ServiceViewModel service)
        {
            await LaunchServiceAsync(service);
        }
    }

    private async Task LaunchServiceAsync(ServiceViewModel service)
    {
        if (!HasOnlineGroupDevices)
        {
            ShowBanner("No connected TVs in this group. Reconnect a TV and try again.", BannerKind.Warning);
            return;
        }

        if (IsDemoMode)
        {
            var onlineCount = GroupDevices.Count(d => d.IsOnline);
            var tvLabel = onlineCount == 1 ? "TV" : "TVs";
            _log.Success($"Preview: opened {service.Name} on {onlineCount} {tvLabel}.");
            ShowBanner($"Preview: opened {service.Name} on {onlineCount} {tvLabel}.", BannerKind.Success);
            return;
        }

        var online = GroupDevices.Where(d => d.IsOnline).ToList();
        if (_adb is null)
        {
            ShowBanner("ADB helper isn't available. Reinstall CastDeck to restore it.", BannerKind.Error);
            return;
        }
        try
        {
            var tasks = online.Select(async device =>
            {
                await device.CommandLock.WaitAsync();
                try
                {
                    if (!device.IsOnline)
                    {
                        return (Device: device, Result: CommandResult.Fail("The TV went offline."));
                    }

                    if (device.InstalledPackagesKnown && !device.HasService(service.Definition))
                    {
                        return (Device: device, Result: CommandResult.Fail("App isn't installed on this TV."));
                    }

                    var package = device.ResolveLaunchPackage(service.Definition);
                    var result = await _adb.LaunchAppAsync(device.Serial, package);
                    return (Device: device, Result: result);
                }
                catch (Exception ex)
                {
                    return (Device: device, Result: CommandResult.Fail(ex.Message));
                }
                finally
                {
                    device.CommandLock.Release();
                }
            });

            var outcomes = (await Task.WhenAll(tasks)).ToList();
            await Task.Delay(650);
            await Task.WhenAll(online.Select(RefreshDeviceStatusAsync));

            var summary = Summarize($"Opened {service.Name}", $"Couldn't open {service.Name}.", outcomes, LogLevel.Success);
            ShowBanner(summary.Message, summary.Kind);
            LogOutcome(summary.Message, summary.Level);
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to open {service.Name}: {ex.Message}");
            ShowBanner($"Couldn't open {service.Name}. {ex.Message}", BannerKind.Error);
        }
    }

    private async Task OpenYoutubeAsync()
    {
        if (!YouTubeLinkParser.TryParse(YoutubeUrl, out var videoId))
        {
            SetYoutubeError("Enter a valid YouTube link or 11-character video ID.");
            return;
        }

        SetYoutubeError(null);

        if (!HasOnlineGroupDevices)
        {
            ShowBanner("No connected TVs in this group. Reconnect a TV and try again.", BannerKind.Warning);
            return;
        }

        if (IsDemoMode)
        {
            var count = GroupDevices.Count(d => d.IsOnline);
            var tvLabel = count == 1 ? "TV" : "TVs";
            _log.Success($"Preview: opened the YouTube video on {count} {tvLabel}.");
            ShowBanner($"Preview: opened the YouTube video on {count} {tvLabel}.", BannerKind.Success);
            return;
        }

        if (_adb is null)
        {
            ShowBanner("ADB helper isn't available. Reinstall CastDeck to restore it.", BannerKind.Error);
            return;
        }

        var youtubePackages = StreamingCatalog.Builtins.First(s => s.Id == StreamingCatalog.YouTubeId).Packages;
        var online = GroupDevices.Where(d => d.IsOnline).ToList();

        try
        {
            var tasks = online.Select(async device =>
            {
                await device.CommandLock.WaitAsync();
                try
                {
                    if (!device.IsOnline)
                    {
                        return (Device: device, Result: CommandResult.Fail("The TV went offline."));
                    }

                    if (device.InstalledPackagesKnown && !youtubePackages.Any(p => device.InstalledPackages.Contains(p)))
                    {
                        return (Device: device, Result: CommandResult.Fail("YouTube isn't installed on this TV."));
                    }

                    var result = await _adb.OpenYouTubeAsync(device.Serial, videoId);
                    return (Device: device, Result: result);
                }
                catch (Exception ex)
                {
                    return (Device: device, Result: CommandResult.Fail(ex.Message));
                }
                finally
                {
                    device.CommandLock.Release();
                }
            });

            var outcomes = (await Task.WhenAll(tasks)).ToList();
            await Task.Delay(700);
            await Task.WhenAll(online.Select(RefreshDeviceStatusAsync));

            var summary = Summarize("Opened the YouTube video", "Couldn't open the YouTube video.", outcomes, LogLevel.Success);
            ShowBanner(summary.Message, summary.Kind);
            LogOutcome(summary.Message, summary.Level);
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to open the YouTube video: {ex.Message}");
            ShowBanner($"Couldn't open the YouTube video. {ex.Message}", BannerKind.Error);
        }
    }

    private async Task BroadcastKeyAsync(int keyCode, string label)
    {
        if (!HasOnlineGroupDevices)
        {
            ShowBanner("No connected TVs in this group. Reconnect a TV and try again.", BannerKind.Warning);
            return;
        }

        if (IsDemoMode)
        {
            var count = GroupDevices.Count(d => d.IsOnline);
            var tvLabel = count == 1 ? "TV" : "TVs";
            _log.Info($"Preview: sent {label} to {count} {tvLabel}.");
            ShowBanner($"Preview: sent {label} to {count} {tvLabel}.", BannerKind.Success);
            return;
        }

        if (_adb is null)
        {
            ShowBanner("ADB helper isn't available. Reinstall CastDeck to restore it.", BannerKind.Error);
            return;
        }

        var online = GroupDevices.Where(d => d.IsOnline).ToList();
        try
        {
            var tasks = online.Select(async device =>
            {
                await device.CommandLock.WaitAsync();
                try
                {
                    if (!device.IsOnline)
                    {
                        return (Device: device, Result: CommandResult.Fail("The TV went offline."));
                    }

                    var result = await _adb.SendKeyAsync(device.Serial, keyCode);
                    return (Device: device, Result: result);
                }
                catch (Exception ex)
                {
                    return (Device: device, Result: CommandResult.Fail(ex.Message));
                }
                finally
                {
                    device.CommandLock.Release();
                }
            });

            var outcomes = (await Task.WhenAll(tasks)).ToList();
            await Task.Delay(450);
            await Task.WhenAll(online.Select(RefreshDeviceStatusAsync));

            var summary = Summarize($"Sent {label}", $"Couldn't send {label}.", outcomes, LogLevel.Info);
            ShowBanner(summary.Message, summary.Kind);
            LogOutcome(summary.Message, summary.Level);
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to send {label}: {ex.Message}");
            ShowBanner($"Couldn't send {label}. {ex.Message}", BannerKind.Error);
        }
    }

    private async Task SendKeyToDeviceAsync(DeviceViewModel device, int keyCode, string label)
    {
        if (!device.IsOnline)
        {
            return;
        }

        if (IsDemoMode)
        {
            _log.Info($"Preview: sent {label} to {device.Name}.");
            ShowBanner($"Preview: sent {label} to {device.Name}.", BannerKind.Success);
            return;
        }

        if (_adb is null)
        {
            return;
        }

        CommandResult result;
        await device.CommandLock.WaitAsync();
        try
        {
            if (!device.IsOnline)
            {
                return;
            }

            result = await _adb.SendKeyAsync(device.Serial, keyCode);
        }
        finally
        {
            device.CommandLock.Release();
        }

        if (result.Success)
        {
            await Task.Delay(320);
            await RefreshDeviceStatusAsync(device);
            _log.Info($"Sent {label} to {device.Name}.");
            ShowBanner($"Sent {label} to {device.Name}.", BannerKind.Success);
        }
        else
        {
            _log.Warning($"Couldn't send {label} to {device.Name}. {result.Message}");
            ShowBanner($"Couldn't send {label} to {device.Name}. {result.Message}", BannerKind.Warning);
        }
    }

    private static (string Message, BannerKind Kind, LogLevel Level) Summarize(
        string successAction,
        string failureAction,
        IReadOnlyList<(DeviceViewModel Device, CommandResult Result)> outcomes,
        LogLevel allSuccessLevel)
    {
        var total = outcomes.Count;
        var successes = outcomes.Count(o => o.Result.Success);
        var failures = outcomes.Where(o => !o.Result.Success).ToList();

        string FailureText()
        {
            var parts = failures.Take(2).Select(f => $"{f.Device.Name}: {f.Result.Message}").ToList();
            var text = string.Join(" ", parts);
            if (failures.Count > 2)
            {
                text += $" (+{failures.Count - 2} more)";
            }

            return text;
        }

        if (failures.Count == 0)
        {
            var message = total == 1 ? $"{successAction} on {outcomes[0].Device.Name}." : $"{successAction} on all {total} TVs.";
            return (message, BannerKind.Success, allSuccessLevel);
        }

        if (successes == 0)
        {
            return ($"{failureAction} {FailureText()}", BannerKind.Error, LogLevel.Warning);
        }

        return ($"{successAction} on {successes} of {total} TVs. {FailureText()}", BannerKind.Warning, LogLevel.Warning);
    }

    private void LogOutcome(string message, LogLevel level)
    {
        switch (level)
        {
            case LogLevel.Success:
                _log.Success(message);
                break;
            case LogLevel.Warning:
                _log.Warning(message);
                break;
            case LogLevel.Error:
                _log.Error(message);
                break;
            default:
                _log.Info(message);
                break;
        }
    }

    // ----- Banner / activity / settings -----

    private void SetYoutubeError(string? message)
    {
        _youtubeError = message ?? string.Empty;
        _hasYoutubeError = !string.IsNullOrEmpty(message);
        OnPropertiesChanged(nameof(YoutubeError), nameof(HasYoutubeError));
    }

    public void ShowBanner(string message, BannerKind kind)
    {
        _bannerMessage = message;
        _bannerKind = kind;
        _hasBanner = !string.IsNullOrWhiteSpace(message);
        OnPropertiesChanged(nameof(HasBanner), nameof(BannerMessage), nameof(BannerKind), nameof(BannerBrush),
            nameof(BannerBackground), nameof(BannerGlyph));
    }

    public void DismissBanner()
    {
        _hasBanner = false;
        OnPropertyChanged(nameof(HasBanner));
    }

    private void OnLogEntryAdded(LogEntry entry)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(new Action(() => AddActivityEntry(entry)));
            return;
        }

        AddActivityEntry(entry);
    }

    private void AddActivityEntry(LogEntry entry)
    {
        if (entry.Level == LogLevel.Debug)
        {
            return;
        }

        Activity.Add(new ActivityEntryViewModel(entry));
        while (Activity.Count > 300)
        {
            Activity.RemoveAt(0);
        }

        OnActivityChanged();
    }

    private void OnActivityChanged()
    {
        OnPropertiesChanged(nameof(HasActivity), nameof(HasNoActivity));
    }

    private void ClearActivity()
    {
        Activity.Clear();
        _log.ClearFile();
        OnActivityChanged();
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(_paths.DataRoot);
            Process.Start(new ProcessStartInfo { FileName = _paths.DataRoot, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Warning($"Couldn't open the data folder: {ex.Message}");
        }
    }

    private void OnDevicesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertiesChanged(nameof(HasDevices), nameof(HasNoDevices), nameof(DeviceCountLabel));
    }

    private void PersistDevices()
    {
        _store.SaveDevices(_deviceRecords);
    }

    private void SetAdbReady(bool ready)
    {
        _isAdbReady = ready;
        OnPropertiesChanged(nameof(IsAdbReady), nameof(AdbStatusText), nameof(AdbStatusBrush), nameof(AdbStatusSoftBrush));
    }
}
