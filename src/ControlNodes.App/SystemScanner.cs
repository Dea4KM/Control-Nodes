using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ControlNodes;

internal sealed record InstalledApplication(
    string DisplayName,
    string? Publisher,
    string? Version,
    string? ExecutablePath,
    string RegistryIdentity);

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
        // Inventory is based on visible Programs and Features registry records.
        // A missing executable is launch metadata, not a reason to discard the app.
        var applicationsByIdentity = new Dictionary<string, InstalledApplication>(
            StringComparer.OrdinalIgnoreCase);
        var startMenuTargets = BuildStartMenuTargetIndex();
        var unresolvedTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hive, view) in RegistryLocations)
        {
            ScanRegistryLocation(
                hive,
                view,
                startMenuTargets,
                applicationsByIdentity,
                unresolvedTargets);
        }

        var applications = applicationsByIdentity.Values
            .OrderBy(application => application.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(application => application.Publisher, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return new ApplicationScanResult(
            applications,
            applications.Length,
            unresolvedTargets.Values
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray());
    }

    private static void ScanRegistryLocation(
        RegistryHive hive,
        RegistryView view,
        IReadOnlyDictionary<string, string> startMenuTargets,
        IDictionary<string, InstalledApplication> results,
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

                    // Match Programs and Features visibility rules:
                    // hide non-zero SystemComponent entries, child entries, and
                    // entries explicitly marked with a ReleaseType.
                    // NoDisplay is deliberately NOT used here: it is not a reliable
                    // general-purpose filter for the Control Panel program list.
                    var systemComponent = appKey.GetValue("SystemComponent");
                    var parentKeyName = Convert.ToString(appKey.GetValue("ParentKeyName"));
                    var parentDisplayName = Convert.ToString(appKey.GetValue("ParentDisplayName"));
                    var releaseType = Convert.ToString(appKey.GetValue("ReleaseType"));

                    if (IsTrue(systemComponent) ||
                        !string.IsNullOrWhiteSpace(parentKeyName) ||
                        !string.IsNullOrWhiteSpace(parentDisplayName) ||
                        !string.IsNullOrWhiteSpace(releaseType))
                    {
                        continue;
                    }

                    var publisher = Convert.ToString(appKey.GetValue("Publisher"))?.Trim();
                    var version = Convert.ToString(appKey.GetValue("DisplayVersion"))?.Trim();
                    var registryIdentity = CreateRegistryIdentity(hive, view, subKeyName);

                    var executablePath = ResolveDisplayIcon(
                        Convert.ToString(appKey.GetValue("DisplayIcon")));

                    // Prefer a verified Start Menu launcher when DisplayIcon is not
                    // itself an executable. This does not affect whether the node exists.
                    executablePath ??= ResolveStartMenuTarget(displayName, startMenuTargets);

                    results.TryAdd(
                        registryIdentity,
                        new InstalledApplication(
                            displayName,
                            publisher,
                            version,
                            executablePath,
                            registryIdentity));

                    if (executablePath is null)
                        unresolvedTargets.TryAdd(registryIdentity, displayName);
                    else
                        unresolvedTargets.Remove(registryIdentity);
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

    private static string CreateRegistryIdentity(
        RegistryHive hive,
        RegistryView view,
        string subKeyName)
    {
        // Registry subkey names (including MSI product codes) are stable across
        // launches and distinguish separate entries with identical display names.
        return $"{hive}|{view}|{subKeyName}";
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
