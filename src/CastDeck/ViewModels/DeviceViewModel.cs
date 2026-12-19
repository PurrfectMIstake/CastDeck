using System.Windows.Media;
using CastDeck.Models;
using CastDeck.Services;

namespace CastDeck.ViewModels;

/// <summary>Live state and per-device commands for one saved TV.</summary>
public sealed class DeviceViewModel : ObservableObject
{
    private DeviceConnectionState _state = DeviceConnectionState.Offline;
    private string? _lastError;
    private string? _foregroundPackage;
    private PlaybackStatus _playback = PlaybackStatus.Unknown;
    private HashSet<string> _installedPackages = new(StringComparer.OrdinalIgnoreCase);
    private bool _installedPackagesKnown;

    public DeviceViewModel(
        DeviceRecord record,
        Func<DeviceViewModel, Task> playPauseAsync,
        Func<DeviceViewModel, Task> stopAsync,
        Func<DeviceViewModel, Task> reconnectAsync)
    {
        Record = record;
        CommandLock = new SemaphoreSlim(1, 1);
        PlayPauseCommand = new AsyncRelayCommand(_ => playPauseAsync(this), _ => IsOnline);
        StopCommand = new AsyncRelayCommand(_ => stopAsync(this), _ => IsOnline);
        ReconnectCommand = new AsyncRelayCommand(_ => reconnectAsync(this), _ => CanReconnect);
    }

    public DeviceRecord Record { get; }

    public string Serial => Record.Serial;

    public SemaphoreSlim CommandLock { get; }

    public AsyncRelayCommand PlayPauseCommand { get; }

    public AsyncRelayCommand StopCommand { get; }

    public AsyncRelayCommand ReconnectCommand { get; }

    public DeviceConnectionState State => _state;

    public bool IsOnline => _state == DeviceConnectionState.Online;

    public bool IsNotOnline => !IsOnline;

    public bool CanReconnect => _state is DeviceConnectionState.Offline or DeviceConnectionState.Error or DeviceConnectionState.Unauthorized;

    public bool ProfileLoaded { get; set; }

    public bool InstalledPackagesKnown => _installedPackagesKnown;

    public IReadOnlySet<string> InstalledPackages => _installedPackages;

    public string Name => !string.IsNullOrWhiteSpace(Record.Name)
        ? Record.Name!
        : ModelText;

    public string ModelText => string.IsNullOrWhiteSpace(Record.Model) ? "Android TV" : Record.Model!;

    public string MetaText => $"{ModelText} · {Serial}";

    public string IdentityDetails
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Record.Manufacturer))
            {
                parts.Add(Record.Manufacturer!);
            }

            parts.Add(ModelText);
            if (!string.IsNullOrWhiteSpace(Record.AndroidVersion))
            {
                parts.Add($"Android {Record.AndroidVersion}");
            }

            return string.Join(" · ", parts);
        }
    }

    public string StateLabel => _state switch
    {
        DeviceConnectionState.Online => "Online",
        DeviceConnectionState.Connecting => "Connecting",
        DeviceConnectionState.Unauthorized => "Action needed",
        DeviceConnectionState.Error => "Error",
        _ => "Offline",
    };

    public Brush StateBrush => _state switch
    {
        DeviceConnectionState.Online => UiBrushes.Green,
        DeviceConnectionState.Connecting => UiBrushes.Blue,
        DeviceConnectionState.Unauthorized => UiBrushes.Amber,
        DeviceConnectionState.Error => UiBrushes.Red,
        _ => UiBrushes.Muted,
    };

    public Brush StateSoftBrush => _state switch
    {
        DeviceConnectionState.Online => UiBrushes.GreenSoft,
        DeviceConnectionState.Connecting => UiBrushes.BlueSoft,
        DeviceConnectionState.Unauthorized => UiBrushes.AmberSoft,
        DeviceConnectionState.Error => UiBrushes.RedSoft,
        _ => UiBrushes.MutedSoft,
    };

    public string HintText => _state switch
    {
        DeviceConnectionState.Online => string.Empty,
        DeviceConnectionState.Connecting => "Connecting to TV…",
        DeviceConnectionState.Unauthorized => "Accept the “Allow debugging” prompt on your TV, then reconnect.",
        DeviceConnectionState.Error => string.IsNullOrWhiteSpace(_lastError) ? "Connection problem." : _lastError!,
        _ => string.IsNullOrWhiteSpace(_lastError)
            ? "Offline. Wake the TV and make sure wireless debugging is still on."
            : _lastError!,
    };

    public bool HasHint => !string.IsNullOrWhiteSpace(HintText);

    public string CurrentApp
    {
        get
        {
            if (!IsOnline)
            {
                return "Not connected";
            }

            return string.IsNullOrEmpty(_foregroundPackage)
                ? "No app detected"
                : StreamingCatalog.DescribeForegroundPackage(_foregroundPackage);
        }
    }

    public PlaybackStatus Playback => _playback;

    public string PlaybackLabel => _playback switch
    {
        PlaybackStatus.Playing => "Playing",
        PlaybackStatus.Paused => "Paused",
        PlaybackStatus.Buffering => "Buffering",
        PlaybackStatus.Stopped => "Stopped",
        PlaybackStatus.Idle => "Idle",
        _ => "No active playback",
    };

    public Brush PlaybackBrush => _playback switch
    {
        PlaybackStatus.Playing => UiBrushes.Green,
        PlaybackStatus.Paused => UiBrushes.Amber,
        PlaybackStatus.Buffering => UiBrushes.Blue,
        PlaybackStatus.Stopped => UiBrushes.Muted,
        _ => UiBrushes.Dim,
    };

    public string NowPlayingLine
    {
        get
        {
            if (!IsOnline)
            {
                return HintText;
            }

            if (string.IsNullOrEmpty(_foregroundPackage))
            {
                return "Waiting for status…";
            }

            return _playback == PlaybackStatus.Unknown ? CurrentApp : $"{CurrentApp} · {PlaybackLabel}";
        }
    }

    public void SetState(DeviceConnectionState state, string? error = null)
    {
        var wasOnline = IsOnline;
        error = string.IsNullOrWhiteSpace(error) ? null : error;

        if (_state == state && _lastError == error)
        {
            return;
        }

        _state = state;
        _lastError = error;

        if (!IsOnline && wasOnline)
        {
            _foregroundPackage = null;
            _playback = PlaybackStatus.Unknown;
        }

        OnPropertiesChanged(
            nameof(State), nameof(IsOnline), nameof(IsNotOnline), nameof(CanReconnect),
            nameof(StateLabel), nameof(StateBrush), nameof(StateSoftBrush), nameof(HintText), nameof(HasHint),
            nameof(CurrentApp), nameof(Playback), nameof(PlaybackLabel), nameof(PlaybackBrush), nameof(NowPlayingLine));
        RaiseCommandStates();
    }

    public void ApplyStatus(ForegroundApp? foreground, PlaybackStatus playback)
    {
        _foregroundPackage = foreground?.Package;
        _playback = playback;
        OnPropertiesChanged(nameof(ForegroundPackage), nameof(CurrentApp), nameof(Playback),
            nameof(PlaybackLabel), nameof(PlaybackBrush), nameof(NowPlayingLine));
    }

    public string ForegroundPackage => _foregroundPackage ?? string.Empty;

    public void ClearStatus()
    {
        _foregroundPackage = null;
        _playback = PlaybackStatus.Unknown;
        OnPropertiesChanged(nameof(ForegroundPackage), nameof(CurrentApp), nameof(Playback),
            nameof(PlaybackLabel), nameof(PlaybackBrush), nameof(NowPlayingLine));
    }

    public void RefreshIdentity()
    {
        OnPropertiesChanged(nameof(Name), nameof(ModelText), nameof(MetaText), nameof(IdentityDetails));
    }

    public void SetInstalledPackages(IEnumerable<string> packages)
    {
        _installedPackages = new HashSet<string>(packages, StringComparer.OrdinalIgnoreCase);
        _installedPackagesKnown = true;
        OnPropertiesChanged(nameof(InstalledPackagesKnown), nameof(InstalledPackages));
    }

    /// <summary>True when the given service has a package installed on this TV.</summary>
    public bool HasService(ServiceDefinition service)
    {
        if (!_installedPackagesKnown)
        {
            return false;
        }

        return StreamingCatalog.FindInstalledPackage(service, _installedPackages) is not null;
    }

    public string ResolveLaunchPackage(ServiceDefinition service)
    {
        return StreamingCatalog.ResolveLaunchPackage(service, _installedPackagesKnown ? _installedPackages : null);
    }

    private void RaiseCommandStates()
    {
        PlayPauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ReconnectCommand.RaiseCanExecuteChanged();
    }
}
