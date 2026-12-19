using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CastDeck.Models;

namespace CastDeck.Services;

public sealed class AdbException : Exception
{
    public AdbException(string message) : base(message)
    {
    }
}

public sealed record AdbRunResult(int ExitCode, string Output, bool TimedOut)
{
    public bool Success => ExitCode == 0 && !TimedOut;
}

public sealed record AdbConnectResult(bool Success, string Serial, string Message, string DeviceState);

public sealed record DeviceProperties(string? Model, string? Manufacturer, string? AndroidVersion, string? Device);

/// <summary>Thin async wrapper around Android's adb.exe with a dedicated ADB server port.</summary>
public sealed class AdbClient
{
    public const int DefaultServerPort = 15037;
    private static readonly Regex ConnectedRegex = new(@"(?:already )?connected to\s+(?<serial>\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex SuccessfulPairRegex = new(@"Successfully paired", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex PackageRegex = new(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$", RegexOptions.Compiled);
    private static readonly Regex ComponentPackageRegex = new(@"^(?<pkg>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/", RegexOptions.Compiled);

    private readonly string _adbPath;
    private readonly LogService _log;
    private readonly int _serverPort;

    public AdbClient(string adbPath, LogService log, int serverPort = DefaultServerPort)
    {
        _adbPath = adbPath;
        _log = log;
        _serverPort = serverPort;
    }

    public string AdbPath => _adbPath;

    public int ServerPort => _serverPort;

    public async Task<CommandResult> EnsureServerAsync(CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "start-server" }, TimeSpan.FromSeconds(12), ct).ConfigureAwait(false);
        if (result.Success)
        {
            return CommandResult.Ok("ADB server started.", result.Output);
        }

        return CommandResult.Fail(result.TimedOut ? "ADB server startup timed out." : CleanOutput(result.Output, "Could not start the ADB server."), result.Output);
    }

    public async Task KillServerAsync()
    {
        await RunAsync(new[] { "kill-server" }, TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "devices", "-l" }, TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);
        if (!result.Success)
        {
            throw new AdbException(result.TimedOut ? "ADB did not respond while listing devices." : CleanOutput(result.Output, "ADB could not list devices."));
        }

        return AdbParsers.ParseDevices(result.Output);
    }

    public async Task<CommandResult> PairAsync(string hostPort, string pairingCode, CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "pair", hostPort, pairingCode }, TimeSpan.FromSeconds(20), ct, redactArgs: true).ConfigureAwait(false);
        var output = result.Output;

        if (SuccessfulPairRegex.IsMatch(output))
        {
            return CommandResult.Ok("Paired successfully.", output);
        }

        if (result.TimedOut)
        {
            return CommandResult.Fail("Pairing timed out. Check the pairing port on the TV and try again.", output);
        }

        var failureLine = FindLine(output, "failed", "error", "wrong password", "unable to");
        var message = failureLine is not null
            ? CleanPairMessage(failureLine)
            : CleanOutput(output, "Pairing failed. Check the IP address, pairing port, and code.");
        _log.Debug($"adb pair {hostPort} failed: {message}");
        return CommandResult.Fail(message, output);
    }

    public async Task<AdbConnectResult> ConnectAsync(string endpoint, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (!EndpointUtil.TryNormalizeEndpoint(endpoint, out var normalized, out var validationError))
        {
            return new AdbConnectResult(false, normalized, validationError, "offline");
        }

        var result = await RunAsync(new[] { "connect", normalized }, timeout ?? TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
        var output = result.Output;

        if (result.TimedOut)
        {
            return new AdbConnectResult(false, normalized, "Connection timed out. Make sure the TV is on and debugging is enabled.", "offline");
        }

        var lower = output.ToLowerInvariant();
        if (lower.Contains("failed to connect") || lower.Contains("cannot connect") || lower.Contains("unable to connect") ||
            lower.Contains("connection refused") || lower.Contains("no route to host"))
        {
            var failureLine = FindLine(output, "failed", "cannot connect", "unable to connect", "refused", "no route");
            return new AdbConnectResult(false, normalized, CleanConnectMessage(failureLine) ?? $"Could not connect to {normalized}.", "offline");
        }

        if (!lower.Contains("connected to"))
        {
            return new AdbConnectResult(false, normalized, CleanOutput(output, $"Could not connect to {normalized}."), "offline");
        }

        var serial = normalized;
        var match = ConnectedRegex.Match(output);
        if (match.Success)
        {
            var candidate = match.Groups["serial"].Value.TrimEnd('.', ',', ';');
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                serial = candidate;
            }
        }

        var deviceState = "unknown";
        try
        {
            var devices = await GetDevicesAsync(ct).ConfigureAwait(false);
            var entry = devices.FirstOrDefault(d =>
                string.Equals(d.Serial, serial, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(d.Serial, normalized, StringComparison.OrdinalIgnoreCase));
            if (entry is not null)
            {
                serial = entry.Serial;
                deviceState = entry.State;
            }
        }
        catch (AdbException ex)
        {
            _log.Debug($"adb connect verification failed: {ex.Message}");
        }

        return new AdbConnectResult(true, serial, "Connected.", deviceState);
    }

    public async Task DisconnectAsync(string endpoint)
    {
        await RunAsync(new[] { "disconnect", endpoint }, TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false);
    }

    public async Task<DeviceProperties> GetDevicePropertiesAsync(string serial, CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "-s", serial, "shell", "getprop" }, TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);
        if (!result.Success)
        {
            return new DeviceProperties(null, null, null, null);
        }

        var props = AdbParsers.ParseProperties(result.Output);
        var model = FirstNonEmpty(props, "ro.product.model", "ro.product.vendor.model", "ro.product.system.model");
        var manufacturer = FirstNonEmpty(props, "ro.product.manufacturer", "ro.product.vendor.manufacturer", "ro.product.system.manufacturer");
        var androidVersion = FirstNonEmpty(props, "ro.build.version.release");
        var device = FirstNonEmpty(props, "ro.product.device");
        return new DeviceProperties(model, manufacturer, androidVersion, device);
    }

    public async Task<HashSet<string>> GetInstalledPackagesAsync(string serial, CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "-s", serial, "shell", "pm", "list", "packages" }, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        if (!result.Success)
        {
            throw new AdbException(CleanOutput(result.Output, "Could not read installed apps from this TV."));
        }

        return AdbParsers.ParsePackages(result.Output);
    }

    public async Task<ForegroundApp?> GetForegroundAppAsync(string serial, CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "-s", serial, "shell", "dumpsys", "activity", "activities" }, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        return result.Success ? AdbParsers.ParseForegroundApp(result.Output) : null;
    }

    public async Task<IReadOnlyList<MediaSessionInfo>> GetMediaSessionsAsync(string serial, CancellationToken ct = default)
    {
        var result = await RunAsync(new[] { "-s", serial, "shell", "dumpsys", "media_session" }, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        return result.Success ? AdbParsers.ParseMediaSessions(result.Output) : Array.Empty<MediaSessionInfo>();
    }

    public async Task<CommandResult> LaunchAppAsync(string serial, string package, CancellationToken ct = default)
    {
        if (!PackageRegex.IsMatch(package))
        {
            return CommandResult.Fail("That package name doesn't look valid.");
        }

        string? lastError = null;
        string? component = null;

        foreach (var category in new[] { "android.intent.category.LEANBACK_LAUNCHER", "android.intent.category.LAUNCHER" })
        {
            var resolved = await ResolveLauncherAsync(serial, package, category, ct).ConfigureAwait(false);
            if (resolved.Component is not null)
            {
                component = resolved.Component;
                break;
            }

            lastError ??= resolved.Error;
        }

        if (component is not null)
        {
            var start = await RunAsync(new[] { "-s", serial, "shell", "am", "start", "-n", component }, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
            if (start.Success && !LooksLikeShellError(start.Output))
            {
                return CommandResult.Ok("Opened.", start.Output);
            }

            lastError = ShellError(start.Output, "The TV did not start that app.");
        }

        // Fallback: Monkey finds the launcher activity itself.
        var monkey = await RunAsync(
            new[] { "-s", serial, "shell", "monkey", "-p", package, "-c", "android.intent.category.LEANBACK_LAUNCHER", "1" },
            TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        var monkeyOutput = monkey.Output;
        if (monkey.Success && monkeyOutput.Contains("Events injected: 1", StringComparison.OrdinalIgnoreCase) &&
            !monkeyOutput.Contains("No activities found", StringComparison.OrdinalIgnoreCase) &&
            !monkeyOutput.Contains("monkey aborted", StringComparison.OrdinalIgnoreCase))
        {
            return CommandResult.Ok("Opened.", monkeyOutput);
        }

        var friendly = ShellError(monkeyOutput, string.Empty) ?? ShellError(lastError ?? string.Empty, string.Empty);
        if (friendly is not null)
        {
            return CommandResult.Fail(friendly, monkeyOutput);
        }

        if (monkeyOutput.Contains("No activities found", StringComparison.OrdinalIgnoreCase) ||
            monkeyOutput.Contains("monkey aborted", StringComparison.OrdinalIgnoreCase) ||
            monkeyOutput.Contains("No activity found", StringComparison.OrdinalIgnoreCase))
        {
            return CommandResult.Fail("App isn't installed, or it has no TV launcher.", monkeyOutput);
        }

        return CommandResult.Fail(CleanOutput(monkeyOutput, "The TV could not open that app."), monkeyOutput);
    }

    public async Task<CommandResult> OpenYouTubeAsync(string serial, string videoId, CancellationToken ct = default)
    {
        if (!YouTubeLinkParser.TryParse(videoId, out var validId))
        {
            return CommandResult.Fail("That YouTube video id isn't valid.");
        }

        var url = YouTubeLinkParser.ToWatchUrl(validId);
        var result = await RunAsync(
            new[] { "-s", serial, "shell", "am", "start", "-a", "android.intent.action.VIEW", "-d", url },
            TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);

        if (result.Success && !LooksLikeShellError(result.Output))
        {
            return CommandResult.Ok("Opened YouTube.", result.Output);
        }

        var shellError = ShellError(result.Output, string.Empty);
        if (shellError is not null)
        {
            return CommandResult.Fail(shellError, result.Output);
        }

        return CommandResult.Fail("YouTube couldn't open the video. Make sure the YouTube app is installed.", result.Output);
    }

    public async Task<CommandResult> SendKeyAsync(string serial, int keyCode, CancellationToken ct = default)
    {
        var result = await RunAsync(
            new[] { "-s", serial, "shell", "input", "keyevent", keyCode.ToString(CultureInfo.InvariantCulture) },
            TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);

        if (result.Success && !LooksLikeShellError(result.Output))
        {
            return CommandResult.Ok("Sent.", result.Output);
        }

        return CommandResult.Fail(ShellError(result.Output, "The TV did not accept that remote command.") ?? "The TV did not accept that remote command.", result.Output);
    }

    private async Task<(string? Component, string? Error)> ResolveLauncherAsync(string serial, string package, string category, CancellationToken ct)
    {
        var result = await RunAsync(
            new[]
            {
                "-s", serial, "shell", "cmd", "package", "resolve-activity", "--brief",
                "-a", "android.intent.action.MAIN", "-c", category, package,
            },
            TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);

        if (!result.Success)
        {
            return (null, ShellError(result.Output, string.Empty));
        }

        var component = AdbParsers.ParseResolvedComponent(result.Output);
        if (component is null)
        {
            return (null, null);
        }

        var match = ComponentPackageRegex.Match(component);
        if (!match.Success || !match.Groups["pkg"].Value.Equals(package, StringComparison.OrdinalIgnoreCase))
        {
            return (null, null);
        }

        return (component, null);
    }

    private async Task<AdbRunResult> RunAsync(IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct, bool redactArgs = false)
    {
        var portText = _serverPort.ToString(CultureInfo.InvariantCulture);
        var startInfo = new ProcessStartInfo
        {
            FileName = _adbPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(_adbPath) ?? AppContext.BaseDirectory,
        };
        startInfo.Environment["ANDROID_ADB_SERVER_PORT"] = portText;
        startInfo.ArgumentList.Add("-P");
        startInfo.ArgumentList.Add(portText);

        if (redactArgs && args.Count >= 2 && args[0].Equals("pair", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.ArgumentList.Add(args[0]);
            startInfo.ArgumentList.Add(args[1]);
            if (args.Count >= 3)
            {
                startInfo.ArgumentList.Add("••••••");
            }

            for (var i = 3; i < args.Count; i++)
            {
                startInfo.ArgumentList.Add(args[i]);
            }
        }
        else
        {
            foreach (var arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }
        }

        if (redactArgs)
        {
            _log.Debug($"adb -P {portText} {string.Join(' ', startInfo.ArgumentList.Skip(2))}");
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new AdbRunResult(-1, "adb could not be started.", false);
            }
        }
        catch (Exception ex)
        {
            return new AdbRunResult(-1, $"adb could not be started: {ex.Message}", false);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        var timedOut = false;

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !ct.IsCancellationRequested;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Process may already have exited.
            }

            try
            {
                await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Ignore cleanup failures.
            }
        }
        catch (Exception ex)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore cleanup failures.
            }

            return new AdbRunResult(-1, $"adb failed: {ex.Message}", false);
        }

        string stdout = string.Empty;
        string stderr = string.Empty;
        try
        {
            stdout = await stdoutTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            // Ignore unreadable stdout.
        }

        try
        {
            stderr = await stderrTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            // Ignore unreadable stderr.
        }

        var output = Combine(stdout, stderr);
        if (timedOut)
        {
            return new AdbRunResult(-1, string.IsNullOrWhiteSpace(output) ? "adb timed out." : output, true);
        }

        int exitCode;
        try
        {
            exitCode = process.ExitCode;
        }
        catch
        {
            exitCode = -1;
        }

        return new AdbRunResult(exitCode, output, false);
    }

    private static string? FirstNonEmpty(IReadOnlyDictionary<string, string> props, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (props.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static string Combine(string stdout, string stderr)
    {
        var a = stdout.Trim();
        var b = stderr.Trim();
        if (a.Length == 0)
        {
            return b;
        }

        if (b.Length == 0)
        {
            return a;
        }

        return a + Environment.NewLine + b;
    }

    private static bool LooksLikeShellError(string output)
    {
        var lower = output.ToLowerInvariant();
        return lower.Contains("error:") || lower.Contains("error type") || lower.Contains("exception") ||
               lower.Contains("permission denial") || lower.Contains("unable to resolve intent") ||
               lower.Contains("no activity found") || lower.Contains("does not exist");
    }

    private static string? ShellError(string output, string? fallback)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return string.IsNullOrEmpty(fallback) ? null : fallback;
        }

        var lower = output.ToLowerInvariant();
        if (lower.Contains("unauthorized"))
        {
            return "This TV hasn't authorized debugging. Accept the prompt on the TV, then reconnect.";
        }

        if (lower.Contains("device offline") || lower.Contains("device not found") || lower.Contains("no devices/emulators found") ||
            lower.Contains("device '" ) && lower.Contains("not found"))
        {
            return "The TV is offline. Wake it up, check wireless debugging, and reconnect.";
        }

        if (lower.Contains("closed") || lower.Contains("connection reset") || lower.Contains("broken pipe"))
        {
            return "The TV closed the connection. Check that it is awake and debugging is still on.";
        }

        if (lower.Contains("unable to resolve intent") || lower.Contains("no activity found") || lower.Contains("no activities found") ||
            lower.Contains("does not exist") || lower.Contains("not installed"))
        {
            return "The app isn't installed or has no TV launcher on this TV.";
        }

        var line = FindLine(output, "error:", "error type", "exception", "permission denial");
        if (line is not null)
        {
            return Truncate(line.Trim(), 180);
        }

        return string.IsNullOrEmpty(fallback) ? null : fallback;
    }

    private static string CleanOutput(string output, string fallback)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('*') && !l.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (lines.Count == 0)
        {
            return fallback;
        }

        return Truncate(string.Join(" ", lines.Take(3)), 200);
    }

    private static string? FindLine(string output, params string[] needles)
    {
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var lower = line.ToLowerInvariant();
            if (needles.Any(n => lower.Contains(n, StringComparison.OrdinalIgnoreCase)))
            {
                return line;
            }
        }

        return null;
    }

    private static string CleanPairMessage(string line)
    {
        var cleaned = line.Trim();
        if (cleaned.StartsWith("Failed:", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["Failed:".Length..].Trim();
        }

        return cleaned.Length == 0 ? "Pairing failed." : Truncate(cleaned, 200);
    }

    private static string? CleanConnectMessage(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var cleaned = line.Trim();
        // "failed to connect to '192.168.1.50:5555': Connection refused" -> "Connection refused"
        var match = Regex.Match(cleaned, @"^failed to connect to\s+.+?'?:\s*(?<reason>.+)$", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            match = Regex.Match(cleaned, @"^failed to connect to\s+\S+\s*:\s*(?<reason>.+)$", RegexOptions.IgnoreCase);
        }

        if (match.Success)
        {
            cleaned = match.Groups["reason"].Value.Trim();
        }

        if (cleaned.Length == 0)
        {
            return null;
        }

        return char.ToUpperInvariant(cleaned[0]) + cleaned[1..];
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
    }
}
