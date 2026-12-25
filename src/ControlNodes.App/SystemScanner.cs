using Microsoft.Win32;

namespace ControlNodes;

internal sealed record InstalledApplication(
    string DisplayName,
    string? Publisher,
    string? Version,
    string ExecutablePath);

internal static class SystemScanner
{
    private const string UninstallRegistryPath =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly (RegistryHive Hive, RegistryView View)[] RegistryLocations =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32),
        (RegistryHive.CurrentUser, RegistryView.Registry64),
        (RegistryHive.CurrentUser, RegistryView.Registry32)
    ];

    public static IReadOnlyList<InstalledApplication> ScanInstalledApplications()
    {
        var applicationsByPath = new Dictionary<string, InstalledApplication>(
            StringComparer.OrdinalIgnoreCase);

        // These are the registry locations used by Programs and Features.
        // They are read from Windows each time the user presses Scan.
        foreach (var (hive, view) in RegistryLocations)
            ScanRegistryLocation(hive, view, applicationsByPath);

        return applicationsByPath.Values
            .OrderBy(application => application.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static void ScanRegistryLocation(
        RegistryHive hive,
        RegistryView view,
        IDictionary<string, InstalledApplication> results)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = baseKey.OpenSubKey(UninstallRegistryPath);

            if (uninstallKey is null)
                return;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                try
                {
                    using var appKey = uninstallKey.OpenSubKey(subKeyName);
                    if (appKey is null)
                        continue;

                    var displayName = Convert.ToString(appKey.GetValue("DisplayName"))?.Trim();
                    if (string.IsNullOrWhiteSpace(displayName))
                        continue;

                    if (IsTrue(appKey.GetValue("SystemComponent")) ||
                        IsTrue(appKey.GetValue("NoDisplay")) ||
                        !string.IsNullOrWhiteSpace(Convert.ToString(appKey.GetValue("ParentKeyName"))))
                    {
                        continue;
                    }

                    var releaseType = Convert.ToString(appKey.GetValue("ReleaseType"));
                    if (!string.IsNullOrWhiteSpace(releaseType) &&
                        (releaseType.Contains("update", StringComparison.OrdinalIgnoreCase) ||
                         releaseType.Contains("hotfix", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    var executablePath = ResolveDisplayIcon(
                        Convert.ToString(appKey.GetValue("DisplayIcon")));

                    // Keep only installed entries whose application executable exists.
                    if (executablePath is null)
                        continue;

                    var publisher = Convert.ToString(appKey.GetValue("Publisher"))?.Trim();
                    var version = Convert.ToString(appKey.GetValue("DisplayVersion"))?.Trim();

                    results.TryAdd(
                        executablePath,
                        new InstalledApplication(displayName, publisher, version, executablePath));
                }
                catch
                {
                    // A single unreadable or malformed uninstall entry should not stop the scan.
                }
            }
        }
        catch
        {
            // Some registry hives or views may be unavailable; scan the remaining locations.
        }
    }

    private static bool IsTrue(object? value)
    {
        if (value is null)
            return false;

        return value switch
        {
            int number => number != 0,
            long number => number != 0,
            string text => text == "1" ||
                           text.Equals("true", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static string? ResolveDisplayIcon(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon))
            return null;

        var expanded = Environment.ExpandEnvironmentVariables(displayIcon.Trim());
        string candidate;

        if (expanded.StartsWith('"'))
        {
            var closingQuote = expanded.IndexOf('"', 1);
            if (closingQuote <= 1)
                return null;

            candidate = expanded[1..closingQuote];
        }
        else
        {
            // DisplayIcon values commonly end with ",0" to indicate an icon index.
            // Keep the executable path and discard that optional icon index.
            var exeEnd = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeEnd < 0)
                return null;

            candidate = expanded[..(exeEnd + 4)].Trim();
        }

        if (!Path.IsPathRooted(candidate) ||
            !string.Equals(Path.GetExtension(candidate), ".exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(candidate))
        {
            return null;
        }

        return Path.GetFullPath(candidate);
    }
}
