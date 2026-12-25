using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ControlNodes;

internal sealed record InstalledApplication(
    string DisplayName,
    string? Publisher,
    string? Version,
    string ExecutablePath);

internal sealed record ApplicationScanResult(
    IReadOnlyList<InstalledApplication> Applications,
    int VisibleControlPanelEntries,
    IReadOnlyList<string> UnresolvedDisplayNames)
{
    public int UnresolvedLaunchTargets => UnresolvedDisplayNames.Count;
}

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

    public static ApplicationScanResult ScanInstalledApplications()
    {
        // Several distinct Control Panel entries can share the same icon executable.
        // Deduplicate by program identity, not by executable path.
        var applicationsByIdentity = new Dictionary<string, InstalledApplication>(
            StringComparer.OrdinalIgnoreCase);
        var startMenuTargets = BuildStartMenuTargetIndex();
        var visibleEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unresolvedTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // These are the registry locations used by Programs and Features.
        // They are read from Windows each time the user presses Scan.
        foreach (var (hive, view) in RegistryLocations)
        {
            ScanRegistryLocation(
                hive,
                view,
                startMenuTargets,
                applicationsByIdentity,
                visibleEntries,
                unresolvedTargets);
        }

        var applications = applicationsByIdentity.Values
            .OrderBy(application => application.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return new ApplicationScanResult(
            applications,
            visibleEntries.Count,
            unresolvedTargets.Values.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray());
    }

    private static void ScanRegistryLocation(
        RegistryHive hive,
        RegistryView view,
        IReadOnlyDictionary<string, string> startMenuTargets,
        IDictionary<string, InstalledApplication> results,
        ISet<string> visibleEntries,
        IDictionary<string, string> unresolvedTargets)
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

                    var publisher = Convert.ToString(appKey.GetValue("Publisher"))?.Trim();
                    var version = Convert.ToString(appKey.GetValue("DisplayVersion"))?.Trim();
                    var identity = CreateEntryIdentity(displayName, publisher);
                    visibleEntries.Add(identity);

                    var executablePath = ResolveDisplayIcon(
                        Convert.ToString(appKey.GetValue("DisplayIcon")));

                    // Many Programs and Features entries use a non-launchable icon
                    // resource. In that case, resolve the matching Start Menu shortcut.
                    if (executablePath is null)
                    {
                        executablePath = ResolveStartMenuTarget(displayName, startMenuTargets);
                    }

                    // Keep the entry visible only when a real launchable executable is found.
                    if (executablePath is null)
                    {
                        unresolvedTargets.TryAdd(identity, displayName);
                        continue;
                    }

                    results.TryAdd(
                        identity,
                        new InstalledApplication(displayName, publisher, version, executablePath));
                    unresolvedTargets.Remove(identity);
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

    private static Dictionary<string, string> BuildStartMenuTargetIndex()
    {
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var programsFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
        };

        foreach (var folder in programsFolders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IEnumerable<string> shortcuts;
            try
            {
                shortcuts = Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories).ToArray();
            }
            catch
            {
                continue;
            }

            foreach (var shortcutPath in shortcuts)
            {
                try
                {
                    var shortcutName = NormalizeIdentityPart(
                        Path.GetFileNameWithoutExtension(shortcutPath));
                    if (shortcutName.Length == 0)
                        continue;

                    var targetPath = ResolveShortcutTarget(shortcutPath);
                    if (targetPath is null)
                        continue;

                    targets.TryAdd(shortcutName, targetPath);
                }
                catch
                {
                    // Ignore broken or inaccessible shortcuts.
                }
            }
        }

        return targets;
    }

    private static string? ResolveStartMenuTarget(
        string displayName,
        IReadOnlyDictionary<string, string> startMenuTargets)
    {
        var exactName = NormalizeIdentityPart(displayName);
        if (startMenuTargets.TryGetValue(exactName, out var exactTarget) &&
            IsExistingExecutable(exactTarget))
        {
            return Path.GetFullPath(exactTarget);
        }

        // Some installers append " (version)" or " app" to the Start Menu link.
        // Accept a prefix match only when it maps to exactly one executable.
        var prefixMatches = startMenuTargets
            .Where(pair =>
                pair.Key.Length >= 5 &&
                exactName.Length >= 5 &&
                (pair.Key.StartsWith(exactName, StringComparison.OrdinalIgnoreCase) ||
                 exactName.StartsWith(pair.Key, StringComparison.OrdinalIgnoreCase)))
            .Select(pair => pair.Value)
            .Where(IsExistingExecutable)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToArray();

        return prefixMatches.Length == 1
            ? Path.GetFullPath(prefixMatches[0])
            : null;
    }

    private static string? ResolveShortcutTarget(string shortcutPath)
    {
        object? shell = null;
        object? shortcut = null;

        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return null;

            shell = Activator.CreateInstance(shellType);
            if (shell is null)
                return null;

            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                binder: null,
                target: shell,
                args: [shortcutPath]);

            if (shortcut is null)
                return null;

            var targetValue = shortcut.GetType().InvokeMember(
                "TargetPath",
                BindingFlags.GetProperty,
                binder: null,
                target: shortcut,
                args: null);

            var targetPath = Convert.ToString(targetValue);
            return IsExistingExecutable(targetPath) ? targetPath : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
                Marshal.FinalReleaseComObject(shortcut);

            if (shell is not null && Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }
    }

    private static string CreateEntryIdentity(string displayName, string? publisher)
    {
        return $"{NormalizeIdentityPart(displayName)}|{NormalizeIdentityPart(publisher ?? string.Empty)}";
    }

    private static string NormalizeIdentityPart(string value)
    {
        return string.Concat(value.Where(char.IsLetterOrDigit)).ToUpperInvariant();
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

        return IsExistingExecutable(candidate)
            ? Path.GetFullPath(candidate)
            : null;
    }

    private static bool IsExistingExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        return Path.IsPathRooted(expanded) &&
               string.Equals(Path.GetExtension(expanded), ".exe", StringComparison.OrdinalIgnoreCase) &&
               File.Exists(expanded);
    }
}
