using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ControlNodes;

internal sealed record InstalledApplicationRecord(
    string Id,
    string Name,
    string Publisher,
    string Version,
    string InstallLocation,
    string RegistrySource,
    string InstallDate);

internal static class InstalledApplicationScanner
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly RegistryLocation[] Locations =
    {
        new(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM · 64-bit"),
        new(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM · 32-bit"),
        new(RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU · 64-bit"),
        new(RegistryHive.CurrentUser, RegistryView.Registry32, "HKCU · 32-bit")
    };

    public static IReadOnlyList<InstalledApplicationRecord> Scan()
    {
        var records = new Dictionary<string, InstalledApplicationRecord>(StringComparer.OrdinalIgnoreCase);

        foreach (var location in Locations)
        {
            try
            {
                using var hive = RegistryKey.OpenBaseKey(location.Hive, location.View);
                using var uninstallKey = hive.OpenSubKey(UninstallPath, writable: false);

                if (uninstallKey is null)
                    continue;

                foreach (var subKeyName in uninstallKey.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = uninstallKey.OpenSubKey(subKeyName, writable: false);
                        if (appKey is null || IsEnabled(appKey.GetValue("SystemComponent")) ||
                            IsEnabled(appKey.GetValue("NoDisplay")))
                        {
                            continue;
                        }

                        var name = ReadString(appKey, "DisplayName");
                        if (string.IsNullOrWhiteSpace(name))
                            continue;

                        var publisher = ReadString(appKey, "Publisher");
                        var version = ReadString(appKey, "DisplayVersion");
                        var installLocation = Environment.ExpandEnvironmentVariables(ReadString(appKey, "InstallLocation"));
                        var installDate = ReadString(appKey, "InstallDate");

                        // A number of installers register the same product in more than one view.
                        // Collapse exact-looking duplicates while keeping the entry with a useful path.
                        var identity = string.Join("\u001F", name, publisher, version);
                        var candidate = new InstalledApplicationRecord(
                            location.Label + "\\" + subKeyName,
                            name,
                            publisher,
                            string.IsNullOrWhiteSpace(version) ? "Not reported" : version,
                            string.IsNullOrWhiteSpace(installLocation) ? "Not reported" : installLocation,
                            location.Label,
                            installDate);

                        if (!records.TryGetValue(identity, out var existing) ||
                            (existing.InstallLocation == "Not reported" && candidate.InstallLocation != "Not reported"))
                        {
                            records[identity] = candidate;
                        }
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
                    {
                        // An individual broken or inaccessible uninstall entry should not abort the scan.
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
            {
                // Some registry views may be unavailable on restricted Windows installations.
            }
        }

        return records.Values
            .OrderBy(record => record.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string ReadString(RegistryKey key, string valueName)
    {
        var value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
    }

    private static bool IsEnabled(object? value)
    {
        if (value is null)
            return false;

        return value switch
        {
            int number => number != 0,
            long number => number != 0,
            string text => text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private sealed record RegistryLocation(RegistryHive Hive, RegistryView View, string Label);
}
