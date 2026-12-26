using System.Text;
using System.Text.Json;

namespace ControlNodes;

internal sealed class ApplicationLayoutSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public List<SavedApplicationNode> Nodes { get; set; } = new();
}

internal sealed class SavedApplicationNode
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Publisher { get; set; }
    public string? Version { get; set; }
    public string? ExecutablePath { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsInstalled { get; set; } = true;

    public InstalledApplication ToInstalledApplication()
    {
        return new InstalledApplication(DisplayName, Publisher, Version, ExecutablePath, Id);
    }
}

internal static class ApplicationLayoutStore
{
    private const int CurrentSchemaVersion = 1;
    private const string DirectoryName = "ControlNodes";
    private const string FileName = "application-layout.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        DirectoryName,
        FileName);

    public static ApplicationLayoutSnapshot Load()
    {
        try
        {
            var path = CachePath;
            if (!File.Exists(path))
                return new ApplicationLayoutSnapshot();

            var json = File.ReadAllText(path, Encoding.UTF8);
            var snapshot = JsonSerializer.Deserialize<ApplicationLayoutSnapshot>(json, JsonOptions);

            if (snapshot is null || snapshot.SchemaVersion != CurrentSchemaVersion)
                return new ApplicationLayoutSnapshot();

            snapshot.Nodes ??= new List<SavedApplicationNode>();

            // Ignore malformed entries and duplicate IDs rather than letting one
            // damaged cache record prevent the rest of the layout from loading.
            snapshot.Nodes = snapshot.Nodes
                .Where(node =>
                    node is not null &&
                    !string.IsNullOrWhiteSpace(node.Id) &&
                    !string.IsNullOrWhiteSpace(node.DisplayName) &&
                    double.IsFinite(node.X) &&
                    double.IsFinite(node.Y))
                .GroupBy(node => node.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            return snapshot;
        }
        catch
        {
            // A missing, locked, or malformed cache must never prevent the app from opening.
            return new ApplicationLayoutSnapshot();
        }
    }

    public static void Save(ApplicationLayoutSnapshot snapshot)
    {
        var path = CachePath;
        var directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("The layout cache directory could not be resolved.");

        Directory.CreateDirectory(directory);

        // Write to a temporary file first so an interrupted save does not truncate
        // the last valid layout.
        var temporaryPath = Path.Combine(
            directory,
            $"{FileName}.{Guid.NewGuid():N}.tmp");

        try
        {
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(temporaryPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public static string GetStableId(InstalledApplication application)
    {
        return !string.IsNullOrWhiteSpace(application.RegistryIdentity)
            ? application.RegistryIdentity
            : GetLegacyStableId(application);
    }

    public static string GetLegacyStableId(InstalledApplication application)
    {
        // Used only to migrate existing saved coordinates from the earlier
        // display-name/publisher/executable-name identity format.
        var name = NormalizeIdentityPart(application.DisplayName);
        var publisher = NormalizeIdentityPart(application.Publisher ?? string.Empty);
        var executable = NormalizeIdentityPart(
            Path.GetFileNameWithoutExtension(application.ExecutablePath ?? string.Empty));

        return $"{name}|{publisher}|{executable}";
    }

    private static string NormalizeIdentityPart(string value)
    {
        return string.Concat(
            value.Normalize(NormalizationForm.FormKC)
                .Where(char.IsLetterOrDigit))
            .ToUpperInvariant();
    }
}
