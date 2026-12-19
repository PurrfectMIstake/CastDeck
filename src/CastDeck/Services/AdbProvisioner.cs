using System.Reflection;
using System.Text;

namespace CastDeck.Services;

/// <summary>
/// Extracts the bundled Android platform-tools ADB binaries to a local tool directory.
/// Keeping ADB embedded lets CastDeck ship as a single executable.
/// </summary>
public static class AdbProvisioner
{
    private static readonly (string FileName, string ResourceName)[] Files =
    {
        ("adb.exe", "CastDeck.Resources.adb.exe"),
        ("AdbWinApi.dll", "CastDeck.Resources.AdbWinApi.dll"),
        ("AdbWinUsbApi.dll", "CastDeck.Resources.AdbWinUsbApi.dll"),
        ("NOTICE.txt", "CastDeck.Resources.NOTICE.txt"),
        ("source.properties", "CastDeck.Resources.source.properties"),
    };

    /// <summary>Returns the path to the extracted adb.exe, or null if provisioning failed.</summary>
    public static string? EnsureExtracted(AppPaths paths, LogService? log = null)
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var revision = ReadRevision(assembly);
            var targetDir = Path.Combine(paths.ToolsDir, $"adb-{revision}");
            Directory.CreateDirectory(targetDir);

            foreach (var (fileName, resourceName) in Files)
            {
                using var resource = assembly.GetManifestResourceStream(resourceName)
                    ?? throw new InvalidOperationException($"Embedded ADB resource '{resourceName}' is missing.");
                var targetPath = Path.Combine(targetDir, fileName);

                if (File.Exists(targetPath) && new FileInfo(targetPath).Length == resource.Length)
                {
                    continue;
                }

                var tempPath = targetPath + ".tmp";
                using (var output = File.Create(tempPath))
                {
                    resource.CopyTo(output);
                }

                File.Move(tempPath, targetPath, overwrite: true);
            }

            var adbPath = Path.Combine(targetDir, "adb.exe");
            return File.Exists(adbPath) ? adbPath : null;
        }
        catch (Exception ex)
        {
            log?.Error($"Could not prepare the bundled ADB helper: {ex.Message}");
            return null;
        }
    }

    private static string ReadRevision(Assembly assembly)
    {
        using var stream = assembly.GetManifestResourceStream("CastDeck.Resources.source.properties");
        if (stream is null)
        {
            return "bundled";
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (!line.StartsWith("Pkg.Revision=", StringComparison.Ordinal))
            {
                continue;
            }

            var revision = line["Pkg.Revision=".Length..].Trim();
            var safe = new string(revision.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray());
            return string.IsNullOrWhiteSpace(safe) ? "bundled" : safe;
        }

        return "bundled";
    }
}
