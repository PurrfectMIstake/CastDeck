using System.Text;
using System.Text.Json;
using CastDeck.Models;

namespace CastDeck.Services;

/// <summary>Small JSON-file persistence layer for devices, groups, and custom apps.</summary>
public sealed class LocalStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly AppPaths _paths;
    private readonly LogService _log;
    private readonly object _gate = new();

    public LocalStore(AppPaths paths, LogService log)
    {
        _paths = paths;
        _log = log;
    }

    public List<DeviceRecord> LoadDevices() => LoadList<DeviceRecord>(_paths.DevicesFile);

    public void SaveDevices(IEnumerable<DeviceRecord> devices) => SaveList(_paths.DevicesFile, devices);

    public List<TvGroupRecord> LoadGroups() => LoadList<TvGroupRecord>(_paths.GroupsFile);

    public void SaveGroups(IEnumerable<TvGroupRecord> groups) => SaveList(_paths.GroupsFile, groups);

    public List<CustomAppRecord> LoadCustomApps() => LoadList<CustomAppRecord>(_paths.CustomAppsFile);

    public void SaveCustomApps(IEnumerable<CustomAppRecord> apps) => SaveList(_paths.CustomAppsFile, apps);

    private List<T> LoadList<T>(string path)
    {
        lock (_gate)
        {
            if (!File.Exists(path))
            {
                return new List<T>();
            }

            try
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new List<T>();
                }

                return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? new List<T>();
            }
            catch (Exception ex)
            {
                _log.Warning($"Could not read {Path.GetFileName(path)} ({ex.Message}). Starting with an empty list.");
                return new List<T>();
            }
        }
    }

    private void SaveList<T>(string path, IEnumerable<T> items)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var json = JsonSerializer.Serialize(items.ToList(), JsonOptions);
                var tempPath = path + ".tmp";
                File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                File.Move(tempPath, path, overwrite: true);
            }
            catch (Exception ex)
            {
                _log.Error($"Could not save {Path.GetFileName(path)}: {ex.Message}");
            }
        }
    }
}
