using System.Text;

namespace CastDeck.Services;

public enum LogLevel
{
    Debug,
    Info,
    Success,
    Warning,
    Error,
}

public sealed record LogEntry(DateTimeOffset Timestamp, LogLevel Level, string Message);

/// <summary>Thread-safe activity log that feeds both the UI and a rotating text file.</summary>
public sealed class LogService
{
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly string _logFile;
    private readonly object _gate = new();

    public event Action<LogEntry>? EntryAdded;

    public LogService(string logFile)
    {
        _logFile = logFile;
        var directory = Path.GetDirectoryName(_logFile);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        RotateIfNeeded();
    }

    public void Info(string message) => Write(LogLevel.Info, message);

    public void Success(string message) => Write(LogLevel.Success, message);

    public void Warning(string message) => Write(LogLevel.Warning, message);

    public void Error(string message) => Write(LogLevel.Error, message);

    /// <summary>Writes a file-only diagnostic message that is not shown in the activity view.</summary>
    public void Debug(string message) => Write(LogLevel.Debug, message, notifyUi: false);

    public void ClearFile()
    {
        lock (_gate)
        {
            try
            {
                File.WriteAllText(_logFile, string.Empty, Utf8NoBom);
            }
            catch
            {
                // Logging must never take down the app.
            }
        }
    }

    private void Write(LogLevel level, string message, bool notifyUi = true)
    {
        var entry = new LogEntry(DateTimeOffset.Now, level, message);
        lock (_gate)
        {
            try
            {
                var line = $"{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}";
                File.AppendAllText(_logFile, line, Utf8NoBom);
            }
            catch
            {
                // Logging must never take down the app.
            }
        }

        if (!notifyUi)
        {
            return;
        }

        try
        {
            EntryAdded?.Invoke(entry);
        }
        catch
        {
            // A misbehaving subscriber must not break logging.
        }
    }

    private void RotateIfNeeded()
    {
        try
        {
            var info = new FileInfo(_logFile);
            if (!info.Exists || info.Length <= MaxLogBytes)
            {
                return;
            }

            var oldPath = _logFile + ".old";
            File.Move(_logFile, oldPath, overwrite: true);
        }
        catch
        {
            // Ignore rotation problems.
        }
    }
}
