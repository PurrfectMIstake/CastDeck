using System.Text.RegularExpressions;
using CastDeck.Models;

namespace CastDeck.Services;

/// <summary>Pure parsers for ADB and Android shell output. Kept side-effect free for testing.</summary>
public static class AdbParsers
{
    private static readonly HashSet<string> KnownDeviceStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "device", "offline", "unauthorized", "authorizing", "connecting",
        "recovery", "sideload", "bootloader", "host", "rescue", "unknown",
    };

    private static readonly Regex PropertyRegex = new(@"^\[(?<key>[^\]]+)\]:\s*\[(?<value>.*)\]\s*$", RegexOptions.Compiled);
    private static readonly Regex ComponentRegex = new(@"^(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s]+)$", RegexOptions.Compiled);
    private static readonly Regex PlaybackStateRegex = new(@"state=PlaybackState\s*\{\s*state=(?<state>\d+)", RegexOptions.Compiled);

    private static readonly Regex TopResumedRegex = new(
        @"(?<![A-Za-z])topResumedActivity[=:]\s*(?:ActivityRecord|Window)?\{[^}]*?\s+(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s}]+)",
        RegexOptions.Compiled);

    private static readonly Regex MResumedRegex = new(
        @"(?<![A-Za-z])mResumedActivity[=:]\s*(?:ActivityRecord|Window)?\{[^}]*?\s+(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s}]+)",
        RegexOptions.Compiled);

    private static readonly Regex ResumedRegex = new(
        @"(?<![A-Za-z])ResumedActivity[=:]\s*(?:ActivityRecord|Window)?\{[^}]*?\s+(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s}]+)",
        RegexOptions.Compiled);

    private static readonly Regex FocusedAppRegex = new(
        @"(?<![A-Za-z])mFocusedApp[=:]\s*(?:ActivityRecord|Window)?\{[^}]*?\s+(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s}]+)",
        RegexOptions.Compiled);

    private static readonly Regex CurrentFocusRegex = new(
        @"(?<![A-Za-z])mCurrentFocus[=:]\s*(?:ActivityRecord|Window)?\{[^}]*?\s+(?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/(?<activity>[^\s}]+)",
        RegexOptions.Compiled);

    /// <summary>Parses <c>adb devices -l</c> output.</summary>
    public static IReadOnlyList<AdbDevice> ParseDevices(string? output)
    {
        var devices = new List<AdbDevice>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return devices;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) || line.StartsWith('*'))
            {
                continue;
            }

            var tokens = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                continue;
            }

            var serial = tokens[0];
            string state;
            var nextIndex = 2;

            if (tokens[1].Equals("no", StringComparison.OrdinalIgnoreCase) &&
                tokens.Length > 2 &&
                tokens[2].Equals("permissions", StringComparison.OrdinalIgnoreCase))
            {
                state = "no permissions";
                nextIndex = 3;
            }
            else
            {
                state = tokens[1];
                if (!KnownDeviceStates.Contains(state))
                {
                    // Stray daemon or error output, not a device line.
                    continue;
                }
            }

            var extras = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = nextIndex; i < tokens.Length; i++)
            {
                var colon = tokens[i].IndexOf(':');
                if (colon > 0)
                {
                    extras[tokens[i][..colon]] = tokens[i][(colon + 1)..];
                }
            }

            devices.Add(new AdbDevice(
                serial,
                state.ToLowerInvariant(),
                extras.GetValueOrDefault("model"),
                extras.GetValueOrDefault("product"),
                extras.GetValueOrDefault("device"),
                extras.GetValueOrDefault("transport_id")));
        }

        return devices;
    }

    /// <summary>Parses <c>getprop</c> output with [key]: [value] lines.</summary>
    public static IReadOnlyDictionary<string, string> ParseProperties(string? output)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(output))
        {
            return properties;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var match = PropertyRegex.Match(rawLine.Trim());
            if (match.Success)
            {
                properties[match.Groups["key"].Value] = match.Groups["value"].Value;
            }
        }

        return properties;
    }

    /// <summary>Parses <c>pm list packages</c> output.</summary>
    public static HashSet<string> ParsePackages(string? output)
    {
        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(output))
        {
            return packages;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("package:", StringComparison.Ordinal))
            {
                var package = line["package:".Length..].Trim();
                if (package.Length > 0)
                {
                    packages.Add(package);
                }
            }
        }

        return packages;
    }

    /// <summary>Parses the last component line from <c>cmd package resolve-activity --brief</c>.</summary>
    public static string? ParseResolvedComponent(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        foreach (var rawLine in output.Split('\n').Reverse())
        {
            var line = rawLine.Trim();
            var match = ComponentRegex.Match(line);
            if (match.Success)
            {
                return line;
            }
        }

        return null;
    }

    /// <summary>Finds the resumed app in <c>dumpsys activity activities</c> output.</summary>
    public static ForegroundApp? ParseForegroundApp(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        // Order matters: resumed activity is more reliable than focused app/window.
        foreach (var regex in new[] { TopResumedRegex, MResumedRegex, ResumedRegex, FocusedAppRegex, CurrentFocusRegex })
        {
            var match = regex.Match(output);
            if (match.Success)
            {
                return new ForegroundApp(match.Groups["package"].Value, match.Groups["activity"].Value);
            }
        }

        return null;
    }

    /// <summary>Parses media session blocks from <c>dumpsys media_session</c> output.</summary>
    public static IReadOnlyList<MediaSessionInfo> ParseMediaSessions(string? output)
    {
        var sessions = new List<MediaSessionInfo>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return sessions;
        }

        string? package = null;
        var isActive = false;
        var playbackState = -1;

        void Flush()
        {
            if (!string.IsNullOrEmpty(package) && playbackState >= 0)
            {
                sessions.Add(new MediaSessionInfo(package, isActive, playbackState));
            }

            package = null;
            isActive = false;
            playbackState = -1;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();

            if (line.StartsWith("package=", StringComparison.Ordinal))
            {
                Flush();
                package = line["package=".Length..].Trim();
                continue;
            }

            if (string.IsNullOrEmpty(package))
            {
                continue;
            }

            if (line.StartsWith("isActive=", StringComparison.Ordinal))
            {
                bool.TryParse(line["isActive=".Length..].Trim(), out isActive);
                continue;
            }

            if (playbackState < 0)
            {
                var match = PlaybackStateRegex.Match(line);
                if (match.Success && int.TryParse(match.Groups["state"].Value, out var state))
                {
                    playbackState = state;
                }
            }
        }

        Flush();
        return sessions;
    }

    /// <summary>Combines a foreground app and media sessions into the state shown in the UI.</summary>
    public static PlaybackStatus ResolvePlaybackStatus(string? foregroundPackage, IReadOnlyList<MediaSessionInfo> sessions)
    {
        if (sessions.Count == 0)
        {
            return PlaybackStatus.Unknown;
        }

        if (!string.IsNullOrEmpty(foregroundPackage))
        {
            var foregroundSessions = sessions
                .Where(s => string.Equals(s.Package, foregroundPackage, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var match = foregroundSessions
                .Where(s => s.IsActive && s.PlaybackState > 0)
                .OrderByDescending(Importance)
                .FirstOrDefault()
                ?? foregroundSessions
                    .Where(s => s.PlaybackState is 2 or 3 or 4 or 5 or 6 or 8)
                    .OrderByDescending(Importance)
                    .FirstOrDefault();

            if (match is not null)
            {
                var status = MapPlaybackState(match.PlaybackState);
                if (status != PlaybackStatus.Unknown)
                {
                    return status;
                }
            }
        }

        var active = sessions
            .Where(s => s.IsActive && s.PlaybackState > 0)
            .OrderByDescending(Importance)
            .FirstOrDefault();

        if (active is not null)
        {
            var status = MapPlaybackState(active.PlaybackState);
            if (status != PlaybackStatus.Unknown)
            {
                return status;
            }
        }

        // Some TV players report isActive=false while still playing. Trust a playing state.
        var playing = sessions
            .Where(s => s.PlaybackState is 3 or 4 or 5 or 6 or 8)
            .OrderByDescending(Importance)
            .FirstOrDefault();

        return playing is not null ? MapPlaybackState(playing.PlaybackState) : PlaybackStatus.Unknown;
    }

    private static int Importance(MediaSessionInfo session) => session.PlaybackState switch
    {
        3 or 4 or 5 => 4,
        6 or 8 => 3,
        2 => 2,
        9 or 10 or 11 => 1,
        _ => 0,
    };

    private static PlaybackStatus MapPlaybackState(int state) => state switch
    {
        2 => PlaybackStatus.Paused,
        3 or 4 or 5 or 9 or 10 or 11 => PlaybackStatus.Playing,
        6 or 8 => PlaybackStatus.Buffering,
        0 or 1 or 7 => PlaybackStatus.Stopped,
        _ => PlaybackStatus.Unknown,
    };
}
