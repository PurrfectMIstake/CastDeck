using System.Windows.Media;
using CastDeck.Services;

namespace CastDeck.ViewModels;

public sealed class ActivityEntryViewModel
{
    public ActivityEntryViewModel(LogEntry entry)
    {
        TimeLabel = entry.Timestamp.ToString("HH:mm:ss");
        LevelLabel = entry.Level switch
        {
            LogLevel.Success => "OK",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            LogLevel.Debug => "DEBUG",
            _ => "INFO",
        };
        Message = entry.Message;
        AccentBrush = entry.Level switch
        {
            LogLevel.Success => UiBrushes.Green,
            LogLevel.Warning => UiBrushes.Amber,
            LogLevel.Error => UiBrushes.Red,
            LogLevel.Debug => UiBrushes.Dim,
            _ => UiBrushes.Blue,
        };
    }

    public string TimeLabel { get; }

    public string LevelLabel { get; }

    public string Message { get; }

    public Brush AccentBrush { get; }
}
