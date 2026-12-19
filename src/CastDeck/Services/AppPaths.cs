namespace CastDeck.Services;

/// <summary>Resolves all writable locations used by CastDeck.</summary>
public sealed class AppPaths
{
    public string DataRoot { get; }
    public string DevicesFile => Path.Combine(DataRoot, "devices.json");
    public string GroupsFile => Path.Combine(DataRoot, "groups.json");
    public string CustomAppsFile => Path.Combine(DataRoot, "custom-apps.json");
    public string ToolsDir => Path.Combine(DataRoot, "tools");
    public string LogsDir => Path.Combine(DataRoot, "logs");
    public string LogFile => Path.Combine(LogsDir, "castdeck.log");

    public AppPaths(string? dataRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(dataRoot))
        {
            DataRoot = Path.GetFullPath(dataRoot);
            return;
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("CASTDECK_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            DataRoot = Path.GetFullPath(fromEnvironment);
            return;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        DataRoot = Path.Combine(localAppData, "CastDeck");
    }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(ToolsDir);
        Directory.CreateDirectory(LogsDir);
    }
}
