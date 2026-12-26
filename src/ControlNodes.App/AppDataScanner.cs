using System.Text;

namespace ControlNodes;

internal sealed record AppDataDirectory(
    string Id,
    string Name,
    string Scope,
    string FullPath,
    string RelativePath,
    string? ParentId,
    int Depth,
    bool IsScopeRoot,
    bool IsAccessible,
    IReadOnlyList<string> RelatedApplicationIds);

internal sealed record AppDataScanResult(
    IReadOnlyList<AppDataDirectory> Directories,
    bool WasTruncated,
    int InaccessibleDirectories);

internal static class AppDataScanner
{
    // AppData can contain thousands of nested folders. This limit keeps the
    // initial graph responsive while still covering the normal application trees.
    private const int MaxDirectories = 5000;

    private static readonly HashSet<string> GenericNameTokens = new(
        [
            "MICROSOFT", "WINDOWS", "UPDATE", "RUNTIME", "REDISTRIBUTABLE",
            "REDIST", "DRIVER", "CORPORATION", "COMPANY", "INC", "LTD",
            "ENTERPRISE", "PROFESSIONAL", "COMMUNITY", "FRAMEWORK", "SDK",
            "PLAYER", "APPLICATION", "APP", "SOFTWARE", "WEBVIEW2"
        ],
        StringComparer.OrdinalIgnoreCase);

    public static AppDataScanResult Scan(IReadOnlyList<InstalledApplication> applications)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appDataRoot = Directory.GetParent(localPath)?.FullName
            ?? Path.Combine(userProfile, "AppData");

        var scopes = new[]
        {
            (Name: "Local", Path: localPath),
            (Name: "LocalLow", Path: Path.Combine(appDataRoot, "LocalLow")),
            (Name: "Roaming", Path: Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
        };

        var directories = new List<AppDataDirectory>();
        var wasTruncated = false;
        var inaccessibleDirectories = 0;

        // Always expose all three AppData areas, even when one area contains
        // enough folders to reach the scan safety limit.
        var rootIds = scopes.ToDictionary(
            scope => scope.Name,
            scope => CreateId(scope.Name, string.Empty),
            StringComparer.OrdinalIgnoreCase);

        foreach (var scope in scopes)
        {
            directories.Add(new AppDataDirectory(
                rootIds[scope.Name],
                scope.Name,
                scope.Name,
                scope.Path,
                scope.Name,
                null,
                0,
                true,
                Directory.Exists(scope.Path),
                Array.Empty<string>()));
        }

        for (var scopeIndex = 0; scopeIndex < scopes.Length; scopeIndex++)
        {
            var scope = scopes[scopeIndex];
            if (!Directory.Exists(scope.Path))
                continue;

            var pending = new Stack<(string Path, string ParentId, string RelativePath, int Depth)>();
            pending.Push((scope.Path, rootIds[scope.Name], string.Empty, 0));

            // Share the global limit fairly between the remaining scopes.
            var remainingSlots = MaxDirectories - directories.Count;
            var remainingScopes = scopes.Length - scopeIndex;
            var scopeBudget = Math.Max(0, remainingSlots / remainingScopes);
            var scannedInScope = 0;

            while (pending.Count > 0 && scannedInScope < scopeBudget)
            {
                var current = pending.Pop();
                string[] childDirectories;

                try
                {
                    childDirectories = Directory.EnumerateDirectories(
                            current.Path,
                            "*",
                            SearchOption.TopDirectoryOnly)
                        .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                }
                catch (UnauthorizedAccessException)
                {
                    inaccessibleDirectories++;
                    continue;
                }
                catch (IOException)
                {
                    inaccessibleDirectories++;
                    continue;
                }

                var childrenToVisit = new List<(string Path, string Id, string RelativePath, int Depth)>();

                foreach (var childPath in childDirectories)
                {
                    if (scannedInScope >= scopeBudget)
                        break;

                    try
                    {
                        var attributes = File.GetAttributes(childPath);

                        // Do not follow junctions or symbolic links. This prevents
                        // cycles and avoids unexpectedly traversing other locations.
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                            continue;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        inaccessibleDirectories++;
                        continue;
                    }
                    catch (IOException)
                    {
                        inaccessibleDirectories++;
                        continue;
                    }

                    var name = Path.GetFileName(childPath);
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    var relativePath = string.IsNullOrEmpty(current.RelativePath)
                        ? name
                        : Path.Combine(current.RelativePath, name);
                    var id = CreateId(scope.Name, relativePath);
                    var depth = current.Depth + 1;

                    directories.Add(new AppDataDirectory(
                        id,
                        name,
                        scope.Name,
                        childPath,
                        relativePath,
                        current.ParentId,
                        depth,
                        false,
                        true,
                        Array.Empty<string>()));

                    scannedInScope++;
                    childrenToVisit.Add((childPath, id, relativePath, depth));
                }

                // Push in reverse order so traversal remains alphabetically stable.
                for (var i = childrenToVisit.Count - 1; i >= 0; i--)
                {
                    var child = childrenToVisit[i];
                    pending.Push((child.Path, child.Id, child.RelativePath, child.Depth));
                }
            }

            if (pending.Count > 0)
                wasTruncated = true;
        }

        return new AppDataScanResult(
            AddApplicationLinks(directories, applications),
            wasTruncated,
            inaccessibleDirectories);
    }

    private static IReadOnlyList<AppDataDirectory> AddApplicationLinks(
        IReadOnlyList<AppDataDirectory> directories,
        IReadOnlyList<InstalledApplication> applications)
    {
        if (directories.Count == 0 || applications.Count == 0)
            return directories;

        var aliasesByApplication = applications.ToDictionary(
            ApplicationLayoutStore.GetStableId,
            BuildApplicationAliases,
            StringComparer.OrdinalIgnoreCase);

        // Choose the strongest, shallowest matching folder for each app in each
        // AppData area. Descendants stay connected through their parent folder;
        // they do not all create duplicate links to the same application.
        var bestMatchByApplicationAndScope =
            new Dictionary<(string ApplicationId, string Scope), (string DirectoryId, int Score, int Depth)>();

        foreach (var directory in directories.Where(item => !item.IsScopeRoot))
        {
            foreach (var application in applications)
            {
                var applicationId = ApplicationLayoutStore.GetStableId(application);
                var score = ScoreDirectoryMatch(directory.RelativePath, aliasesByApplication[applicationId]);
                if (score <= 0)
                    continue;

                var key = (applicationId, directory.Scope);
                if (!bestMatchByApplicationAndScope.TryGetValue(key, out var current) ||
                    score > current.Score ||
                    (score == current.Score && directory.Depth < current.Depth))
                {
                    bestMatchByApplicationAndScope[key] =
                        (directory.Id, score, directory.Depth);
                }
            }
        }

        var applicationIdsByDirectory = new Dictionary<string, HashSet<string>>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var match in bestMatchByApplicationAndScope)
        {
            if (!applicationIdsByDirectory.TryGetValue(match.Value.DirectoryId, out var ids))
            {
                ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                applicationIdsByDirectory[match.Value.DirectoryId] = ids;
            }

            ids.Add(match.Key.ApplicationId);
        }

        return directories
            .Select(directory =>
            {
                if (!applicationIdsByDirectory.TryGetValue(directory.Id, out var applicationIds))
                    return directory;

                return directory with
                {
                    RelatedApplicationIds = applicationIds
                        .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                        .ToArray()
                };
            })
            .ToArray();
    }

    private static HashSet<string> BuildApplicationAliases(InstalledApplication application)
    {
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var words = GetWords(application.DisplayName);

        var normalizedName = Normalize(application.DisplayName);
        if (normalizedName.Length >= 4)
            aliases.Add(normalizedName);

        // q-prefixed products such as qBittorrent commonly store data under
        // the unprefixed product stem (for example BitTorrentHelper).
        if (normalizedName.Length >= 9 && normalizedName[0] == 'Q')
            aliases.Add(normalizedName[1..]);

        // Include consecutive name phrases such as "MicrosoftEdge" and
        // "VisualStudio", which commonly appear as AppData directory names.
        for (var start = 0; start < words.Count; start++)
        {
            var phrase = new StringBuilder();

            for (var end = start; end < words.Count; end++)
            {
                phrase.Append(words[end]);
                var value = phrase.ToString();

                if (end > start && value.Length >= 7)
                    aliases.Add(value);

                if (end == start &&
                    words.Count == 1 &&
                    value.Length >= 4 &&
                    !GenericNameTokens.Contains(value))
                {
                    aliases.Add(value);
                }
            }
        }

        var executableName = Normalize(
            Path.GetFileNameWithoutExtension(application.ExecutablePath ?? string.Empty));
        if (executableName.Length >= 4)
            aliases.Add(executableName);

        // qBittorrent stores one of its Local components under the historical
        // BitTorrentHelper name. Treat that as a known product alias rather
        // than relying on a loose fuzzy match for unrelated folder names.
        if (normalizedName.Equals("QBITTORRENT", StringComparison.OrdinalIgnoreCase) ||
            executableName.Equals("QBITTORRENT", StringComparison.OrdinalIgnoreCase))
        {
            aliases.Add("BITTORRENT");
        }

        return aliases;
    }

    private static int ScoreDirectoryMatch(string relativePath, IReadOnlySet<string> aliases)
    {
        var components = relativePath
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize)
            .Where(component => component.Length > 0)
            .ToArray();

        var bestScore = 0;

        for (var i = 0; i < components.Length; i++)
        {
            var component = components[i];

            foreach (var alias in aliases)
            {
                if (component.Equals(alias, StringComparison.OrdinalIgnoreCase))
                    bestScore = Math.Max(bestScore, 1200 + alias.Length);
                else if (alias.Length >= 5 &&
                         component.Length - alias.Length is >= 0 and <= 10 &&
                         component.StartsWith(alias, StringComparison.OrdinalIgnoreCase))
                    bestScore = Math.Max(bestScore, 800 + alias.Length);
            }

            if (i + 1 >= components.Length)
                continue;

            var combined = components[i] + components[i + 1];
            foreach (var alias in aliases)
            {
                if (combined.Equals(alias, StringComparison.OrdinalIgnoreCase))
                    bestScore = Math.Max(bestScore, 1100 + alias.Length);
            }
        }

        return bestScore;
    }

    private static List<string> GetWords(string value)
    {
        var words = new List<string>();
        var current = new StringBuilder();

        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                current.Append(char.ToUpperInvariant(character));
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
            words.Add(current.ToString());

        return words;
    }

    private static string Normalize(string value)
    {
        return string.Concat(value.Where(char.IsLetterOrDigit))
            .ToUpperInvariant();
    }

    private static string CreateId(string scope, string relativePath)
    {
        return string.IsNullOrEmpty(relativePath)
            ? $"APPDATA|{scope.ToUpperInvariant()}|ROOT"
            : $"APPDATA|{scope.ToUpperInvariant()}|{relativePath.ToUpperInvariant()}";
    }
}
