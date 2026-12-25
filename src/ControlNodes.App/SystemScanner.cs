using Microsoft.Win32;
using System.Diagnostics;

namespace ControlNodes;

internal sealed record ScannedNode(string Status, string Details, string Location);

internal sealed record SystemScan(
    DateTimeOffset ScannedAt,
    ScannedNode Roblox,
    ScannedNode Nvidia);

internal static class SystemScanner
{
    private const string DisplayClassKey =
        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static SystemScan Scan()
    {
        // These are fresh registry and file-system reads on every scan.
        var roblox = FindRoblox();
        var nvidia = FindNvidia();

        return new SystemScan(DateTimeOffset.Now, roblox, nvidia);
    }

    private static ScannedNode FindNvidia()
    {
        try
        {
            using var displayClass = Registry.LocalMachine.OpenSubKey(DisplayClassKey);

            if (displayClass is null)
                return NotFound("NVIDIA display-driver registry information was not available.");

            foreach (var subKeyName in displayClass.GetSubKeyNames())
            {
                using var driverKey = displayClass.OpenSubKey(subKeyName);
                if (driverKey is null)
                    continue;

                var description = Convert.ToString(driverKey.GetValue("DriverDesc"));
                var provider = Convert.ToString(driverKey.GetValue("ProviderName"));

                var isNvidia =
                    (description?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (provider?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ?? false);

                if (!isNvidia)
                    continue;

                var version = Convert.ToString(driverKey.GetValue("DriverVersion"));
                var displayName = string.IsNullOrWhiteSpace(description)
                    ? "NVIDIA display adapter"
                    : description;

                var versionText = string.IsNullOrWhiteSpace(version)
                    ? "Driver version not reported"
                    : $"Driver version {version}";

                return new ScannedNode(
                    "DETECTED",
                    $"{displayName}\n{versionText}",
                    $@"HKLM\{DisplayClassKey}\{subKeyName}");
            }

            return NotFound("No NVIDIA display driver was found in the Windows display-driver registry.");
        }
        catch (Exception ex)
        {
            return new ScannedNode("SCAN ERROR", ex.Message, "Windows registry");
        }
    }

    private static ScannedNode FindRoblox()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(localAppData))
            return NotFound("The Local AppData folder could not be resolved.");

        var versionsPath = Path.Combine(localAppData, "Roblox", "Versions");

        try
        {
            if (!Directory.Exists(versionsPath))
                return NotFound("Roblox Player was not found in its standard Local AppData install location.", versionsPath);

            var candidates = new List<FileInfo>();

            foreach (var versionDirectory in Directory.EnumerateDirectories(versionsPath, "version-*"))
            {
                var executable = Path.Combine(versionDirectory, "RobloxPlayerBeta.exe");
                if (File.Exists(executable))
                    candidates.Add(new FileInfo(executable));
            }

            var player = candidates
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();

            if (player is null)
                return NotFound("No RobloxPlayerBeta.exe was found in the Roblox Versions folder.", versionsPath);

            var fileVersion = FileVersionInfo.GetVersionInfo(player.FullName).FileVersion;
            var versionText = string.IsNullOrWhiteSpace(fileVersion)
                ? "Version information unavailable"
                : $"Version {fileVersion}";

            return new ScannedNode(
                "DETECTED",
                $"Roblox Player\n{versionText}",
                player.FullName);
        }
        catch (Exception ex)
        {
            return new ScannedNode("SCAN ERROR", ex.Message, versionsPath);
        }
    }

    private static ScannedNode NotFound(string message, string location = "Not found")
    {
        return new ScannedNode("NOT FOUND", message, location);
    }
}
