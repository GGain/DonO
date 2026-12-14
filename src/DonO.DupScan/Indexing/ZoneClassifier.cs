// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Win32;

namespace DonO.DupScan.Indexing;

/// <summary>Recognizes folders managed by a program, by name and from the list of installed applications.</summary>
internal sealed class ZoneClassifier
{
    private static readonly Dictionary<string, Zone> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        [".git"] = Zone.GitInternals,
        ["node_modules"] = Zone.Dependencies,
        ["bower_components"] = Zone.Dependencies,
        ["site-packages"] = Zone.Dependencies,
        [".nuget"] = Zone.Dependencies,
        [".gradle"] = Zone.Dependencies,
        [".m2"] = Zone.Dependencies,
        [".cargo"] = Zone.Dependencies,
        ["Program Files"] = Zone.InstalledApp,
        ["Program Files (x86)"] = Zone.InstalledApp,
        ["ProgramData"] = Zone.InstalledApp,
        ["WindowsApps"] = Zone.InstalledApp,
        ["XboxGames"] = Zone.InstalledApp,
        ["steamapps"] = Zone.InstalledApp,
        ["AppData"] = Zone.InstalledApp,
        ["$RECYCLE.BIN"] = Zone.RecycleBin,
    };

    private readonly HashSet<string> _installLocations;

    public ZoneClassifier(IEnumerable<string> installLocations) =>
        _installLocations = new HashSet<string>(installLocations, StringComparer.OrdinalIgnoreCase);

    public Zone Classify(Zone parentZone, string name, string fullPath)
    {
        var zone = parentZone | ByName.GetValueOrDefault(name);
        return _installLocations.Contains(fullPath) ? zone | Zone.InstalledApp : zone;
    }

    /// <summary>Classifies a loaded index again, because applications may have been installed or removed since the scan.</summary>
    public void Reclassify(FileIndex index)
    {
        var appFolderNames = _installLocations.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < index.Dirs.Count; i++)
        {
            var dir = index.Dirs[i];
            if (dir.Parent >= 0)
            {
                // Building the full path of every folder is slow, and only a few names can match.
                var path = appFolderNames.Contains(dir.Name) ? index.GetDirPath(i) : string.Empty;
                index.Dirs[i] = dir with { Zone = Classify(index.Dirs[dir.Parent].Zone, dir.Name, path) };
            }
        }
    }

    /// <summary>Folders that the installed applications registered in the Uninstall keys. Only reads the registry.</summary>
    public static IReadOnlyList<string> ReadInstallLocations()
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name).ToList();
        var result = new List<string>();
        foreach (var (hive, view) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry64),
                     (RegistryHive.LocalMachine, RegistryView.Registry32),
                     (RegistryHive.CurrentUser, RegistryView.Default),
                 })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(UninstallKey);
            foreach (var name in uninstall?.GetSubKeyNames() ?? [])
            {
                using var app = uninstall!.OpenSubKey(name);
                var location = NormalizeLocation(app?.GetValue("InstallLocation") as string)
                               ?? NormalizeLocation(FolderOfIcon(app?.GetValue("DisplayIcon") as string));
                if (location is not null)
                {
                    result.AddRange(Locate(location, drives, Directory.Exists));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The folder itself or, when it is gone, the same folder on other drives:
    /// the registry keeps the old drive letter after the letters were changed.
    /// </summary>
    internal static IEnumerable<string> Locate(string location, IEnumerable<string> drives, Func<string, bool> exists) =>
        exists(location) ? [location] : drives.Select(d => d + location[3..]).Where(exists);

    internal static string? NormalizeLocation(string? location)
    {
        var path = location?.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');

        // "D:" alone would mark a whole drive as an application.
        return path is { Length: > 3 } && path[1] == ':' && path[2] == '\\' ? path : null;
    }

    private static string? FolderOfIcon(string? icon)
    {
        // "C:\App\app.exe",0
        var path = icon?.Split(',')[0].Trim().Trim('"');
        return path is not null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) : null;
    }
}
