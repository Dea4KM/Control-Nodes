using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Text;
using Windows.UI;

namespace ControlNodes;

public sealed partial class MainWindow : Window
{
    private const double AppNodeWidth = 365;
    private const double AppNodeHeight = 90;
    private const double AppDataNodeWidth = 220;

    private readonly Random _layoutRandom = new();

    private IReadOnlyList<InstalledApplication> _applications =
        Array.Empty<InstalledApplication>();
    private List<ScatterPosition> _positions = new();
    private List<SavedApplicationNode> _layoutHistory = new();
    private IReadOnlyList<AppDataDirectory> _appDataDirectories = Array.Empty<AppDataDirectory>();
    private IReadOnlyList<AppDataDirectory> _visibleAppDataDirectories = Array.Empty<AppDataDirectory>();
    private Dictionary<string, IReadOnlyList<AppDataDirectory>> _appDataChildrenByParent =
        new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ScatterPosition> _appDataPositions = new(StringComparer.OrdinalIgnoreCase);
    private string? _focusedApplicationId;
    private string? _focusedAppDataDirectoryId;
    private bool _appDataWasTruncated;

    private const double AppDataRevealZoom = 1.12;
    private const double AppDataFolderRevealZoom = 1.32;
    private const double AppDataApplicationFocusRadius = 560;
    private const double AppDataApplicationSwitchMargin = 140;
    private const double AppDataFolderFocusRadius = 320;
    private const double AppDataFolderSwitchMargin = 70;
    private double _graphBaseSize = 2400;
    private double _spread = 280;
    private const double MinZoom = 0.35;
    private const double MaxZoom = 4.0;
    private const double CameraSmoothingSeconds = 0.115;

    private readonly CompositeTransform _cameraTransform = new();
    private double _cameraX;
    private double _cameraY;
    private double _zoom = 1.0;
    private double _targetCameraX;
    private double _targetCameraY;
    private double _targetZoom = 1.0;
    private long _lastFrameTimestamp;
    private bool _renderingAttached;
    private bool _pointerHandlersAttached;
    private bool _isPanning;
    private uint _activePointerId;
    private Windows.Foundation.Point _lastPointerPosition;
    private Windows.Foundation.Point _lastInteractionPosition;
    private bool _hasLastInteractionPosition;

    public MainWindow()
    {
        InitializeComponent();

        // RenderTransform changes the camera without rebuilding or relaying out nodes.
        GraphCanvas.RenderTransform = _cameraTransform;

        // Restore the last known graph immediately. The next scan still queries
        // Windows live and reconciles this saved layout against installed apps.
        LoadSavedLayout();
        DrawGraph();
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        ScanButton.Content = "SCANNING...";
        ScanStatus.Text = "Reading installed application entries from Windows...";
        LayerTwoLabel.Text = "LAYER 02  ·  INSTALLED APPS  ·  SCANNING";

        try
        {
            // Installed apps and AppData directories are both discovered live.
            // Only Layer 2 application coordinates are persisted between runs.
            var scans = await Task.Run(() =>
            {
                var applications = SystemScanner.ScanInstalledApplications();
                var appData = AppDataScanner.Scan(applications.Applications);
                return (Applications: applications, AppData: appData);
            });

            var scanResult = scans.Applications;
            var discoveredApplications = scanResult.Applications;
            _appDataDirectories = scans.AppData.Directories;
            _appDataWasTruncated = scans.AppData.WasTruncated;
            _appDataChildrenByParent = _appDataDirectories
                .Where(directory => directory.ParentId is not null)
                .GroupBy(directory => directory.ParentId!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<AppDataDirectory>)group
                        .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                    StringComparer.OrdinalIgnoreCase);
            _focusedApplicationId = null;
            _focusedAppDataDirectoryId = null;
            _visibleAppDataDirectories = Array.Empty<AppDataDirectory>();
            _appDataPositions.Clear();

            var hadNoLayout = _layoutHistory.Count == 0;
            var newNodeCount = ReconcileApplicationLayout(discoveredApplications, hadNoLayout);
            BuildVisibleAppDataLayout();

            UpdateGraphBounds(preserveCamera: !hadNoLayout);
            DrawGraph(centerView: hadNoLayout);

            var saveWarning = string.Empty;
            try
            {
                ApplicationLayoutStore.Save(new ApplicationLayoutSnapshot
                {
                    SchemaVersion = 1,
                    Nodes = _layoutHistory
                });
            }
            catch (Exception saveException)
            {
                saveWarning = $" Layout could not be saved: {saveException.Message}";
            }

            var unresolvedSummary = scanResult.UnresolvedLaunchTargets == 0
                ? " All visible entries were matched."
                : $" Could not resolve a launch target for: " +
                  string.Join(", ", scanResult.UnresolvedDisplayNames.Take(4)) +
                  (scanResult.UnresolvedLaunchTargets > 4
                      ? $" (+{scanResult.UnresolvedLaunchTargets - 4} more)."
                      : ".");

            var launchableCount = _applications.Count(application =>
                !string.IsNullOrWhiteSpace(application.ExecutablePath));

            var appDataFolderCount = _appDataDirectories.Count(directory => !directory.IsScopeRoot);
            var appDataSummary =
                $" AppData folders: {appDataFolderCount} across Local, LocalLow and Roaming." +
                (_appDataWasTruncated
                    ? " The 5,000-folder safety limit was reached."
                    : scans.AppData.InaccessibleDirectories > 0
                        ? $" {scans.AppData.InaccessibleDirectories} inaccessible folder(s) were skipped."
                        : string.Empty);

            var duplicateSummary = scanResult.DuplicateRegistryViewEntriesSkipped == 0
                ? string.Empty
                : $" Collapsed {scanResult.DuplicateRegistryViewEntriesSkipped} duplicate registry-view record(s).";
            var scanMessage =
                $"Unique uninstall entries: {scanResult.UniqueUninstallEntries}. " +
                $"Graph nodes: {_applications.Count}. Launchable: {launchableCount}." +
                duplicateSummary +
                unresolvedSummary +
                appDataSummary +
                " Only AppData scopes with a matched folder are shown for each app; unrelated sibling folders are hidden. Zooming out preserves the open path; use FOLD APPDATA to close it." +
                (newNodeCount == 0
                    ? " Saved Layer 2 positions were kept."
                    : $" Added {newNodeCount} new app node(s); existing app nodes stayed in place.");

            ScanStatus.Text = scanMessage + saveWarning;
            LayerTwoLabel.Text = $"02  INSTALLED APPLICATIONS  ·  {_applications.Count}";
            LayerThreeLabel.Text =
                $"03  APPDATA FOLDERS  ·  {appDataFolderCount}  ·  ZOOM TO EXPAND" +
                (_appDataWasTruncated ? " +" : string.Empty);
        }
        catch (Exception ex)
        {
            // Keep the last good graph visible if a live scan fails.
            ScanStatus.Text = $"Scan failed. The saved graph was kept: {ex.Message}";
            LayerTwoLabel.Text = $"02  INSTALLED APPLICATIONS  ·  {_applications.Count} CACHED";
            LayerThreeLabel.Text =
                $"03  APPDATA FOLDERS  ·  {_appDataDirectories.Count(directory => !directory.IsScopeRoot)} CACHED";
        }
        finally
        {
            ScanButton.Content = "SCAN AGAIN";
            ScanButton.IsEnabled = true;
        }
    }

    private void LoadSavedLayout()
    {
        var snapshot = ApplicationLayoutStore.Load();

        // Older builds kept removed programs as historical records. Drop those
        // now so only the current installed set occupies saved layout positions.
        _layoutHistory = snapshot.Nodes
            .Where(node => node.IsInstalled)
            .ToList();

        var installedNodes = _layoutHistory
            .OrderBy(node => node.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _applications = installedNodes
            .Select(node => node.ToInstalledApplication())
            .ToArray();

        _positions = installedNodes
            .Select(node => new ScatterPosition(node.X, node.Y))
            .ToList();

        UpdateGraphBounds(preserveCamera: false);

        if (_applications.Count > 0)
        {
            ScanStatus.Text =
                $"Showing {_applications.Count} app node(s) from the last saved scan. Scan again to check for changes.";
            LayerTwoLabel.Text = $"LAYER 02  ·  SAVED LAYOUT  ·  {_applications.Count}";
        }
    }

    private int ReconcileApplicationLayout(
        IReadOnlyList<InstalledApplication> discoveredApplications,
        bool initializeLayout)
    {
        var discovered = discoveredApplications
            .Select(application => new
            {
                Id = ApplicationLayoutStore.GetStableId(application),
                LegacyId = ApplicationLayoutStore.GetLegacyStableId(application),
                Application = application
            })
            .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(item => item.Application.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var previouslyKnownIds = new HashSet<string>(
            _layoutHistory.Select(node => node.Id),
            StringComparer.OrdinalIgnoreCase);
        var legacyKnownIds = new HashSet<string>(
            _layoutHistory.Select(node => ApplicationLayoutStore.GetLegacyStableId(
                new InstalledApplication(
                    node.DisplayName,
                    node.Publisher,
                    node.Version,
                    node.ExecutablePath,
                    string.Empty))),
            StringComparer.OrdinalIgnoreCase);

        var reconciledById = new Dictionary<string, SavedApplicationNode>(
            StringComparer.OrdinalIgnoreCase);

        if (initializeLayout)
        {
            _positions = CreateScatterPositions(discovered.Count, out _spread);

            for (var i = 0; i < discovered.Count; i++)
            {
                var item = discovered[i];
                var position = _positions[i];

                reconciledById[item.Id] = new SavedApplicationNode
                {
                    Id = item.Id,
                    DisplayName = item.Application.DisplayName,
                    Publisher = item.Application.Publisher,
                    Version = item.Application.Version,
                    ExecutablePath = item.Application.ExecutablePath,
                    X = position.X,
                    Y = position.Y,
                    IsInstalled = true
                };
            }
        }
        else
        {
            // A saved node may be claimed by only ONE discovered registry entry.
            // This matters during migration because multiple registry entries can
            // share the same old display-name/publisher/executable identity.
            var savedById = _layoutHistory
                .GroupBy(node => node.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

            var claimedNodes = new HashSet<SavedApplicationNode>();

            // First preserve all exact registry-identity matches.
            foreach (var item in discovered)
            {
                if (savedById.TryGetValue(item.Id, out var savedNode) &&
                    claimedNodes.Add(savedNode))
                {
                    reconciledById[item.Id] = savedNode;
                }
            }

            // Then migrate old identities one-to-one. Never let a single saved node
            // stand in for two different registry entries.
            var legacyCandidates = _layoutHistory
                .GroupBy(
                    node => ApplicationLayoutStore.GetLegacyStableId(
                        new InstalledApplication(
                            node.DisplayName,
                            node.Publisher,
                            node.Version,
                            node.ExecutablePath,
                            string.Empty)),
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.ToList(),
                    StringComparer.OrdinalIgnoreCase);

            foreach (var item in discovered)
            {
                if (reconciledById.ContainsKey(item.Id))
                    continue;

                if (!legacyCandidates.TryGetValue(item.LegacyId, out var candidates))
                    continue;

                var savedNode = candidates.FirstOrDefault(candidate => !claimedNodes.Contains(candidate));
                if (savedNode is null)
                    continue;

                claimedNodes.Add(savedNode);
                savedNode.Id = item.Id;
                reconciledById[item.Id] = savedNode;
            }

            // Only nodes present in this live scan survive. Removed apps release
            // their positions before new entries are placed.
            var occupiedPositions = reconciledById.Values
                .Select(node => new ScatterPosition(node.X, node.Y))
                .ToList();

            // Every remaining discovered entry gets its own fresh layout record.
            foreach (var item in discovered)
            {
                if (reconciledById.ContainsKey(item.Id))
                    continue;

                var newPosition = FindNextFreePosition(occupiedPositions);
                var newNode = new SavedApplicationNode
                {
                    Id = item.Id,
                    DisplayName = item.Application.DisplayName,
                    Publisher = item.Application.Publisher,
                    Version = item.Application.Version,
                    ExecutablePath = item.Application.ExecutablePath,
                    X = newPosition.X,
                    Y = newPosition.Y,
                    IsInstalled = true
                };

                reconciledById.Add(item.Id, newNode);
                occupiedPositions.Add(newPosition);
            }
        }

        // Rebuild history from the completed one-to-one map. This invariant means
        // every discovered ID has exactly one saved node before drawing starts.
        _layoutHistory = discovered
            .Select(item => reconciledById[item.Id])
            .ToList();

        foreach (var item in discovered)
        {
            var node = reconciledById[item.Id];
            node.DisplayName = item.Application.DisplayName;
            node.Publisher = item.Application.Publisher;
            node.Version = item.Application.Version;
            node.ExecutablePath = item.Application.ExecutablePath;
            node.IsInstalled = true;
        }

        _applications = discovered
            .Select(item => reconciledById[item.Id].ToInstalledApplication())
            .ToArray();

        _positions = discovered
            .Select(item =>
            {
                var node = reconciledById[item.Id];
                return new ScatterPosition(node.X, node.Y);
            })
            .ToList();

        return discovered.Count(item =>
            !previouslyKnownIds.Contains(item.Id) &&
            !legacyKnownIds.Contains(item.LegacyId));
    }

    private void UpdateGraphBounds(bool preserveCamera)
    {
        var oldSize = _graphBaseSize;
        var applicationExtent = _positions.Count == 0
            ? 320
            : _positions.Max(position =>
                Math.Max(
                    Math.Abs(position.X) + AppNodeWidth / 2,
                    Math.Abs(position.Y) + AppNodeHeight + 60));

        var appDataExtent = _appDataPositions.Count == 0
            ? 320
            : _appDataPositions.Values.Max(position =>
                Math.Max(
                    Math.Abs(position.X) + AppDataNodeWidth / 2,
                    Math.Abs(position.Y) + 60));

        var maxExtent = Math.Max(applicationExtent, appDataExtent);
        _spread = Math.Max(320, maxExtent);
        _graphBaseSize = Math.Max(2400, Math.Ceiling((maxExtent + 220) * 2 / 100) * 100);

        if (preserveCamera && Math.Abs(_graphBaseSize - oldSize) > 0.001)
        {
            // The graph's origin is its canvas center. Compensate for canvas growth
            // so changing bounds does not shift any already-visible node.
            var centerShift = (_graphBaseSize - oldSize) / 2;
            _cameraX += centerShift;
            _targetCameraX += centerShift;
            _cameraY += centerShift;
            _targetCameraY += centerShift;
        }
    }

    private ScatterPosition FindNextFreePosition(IReadOnlyList<ScatterPosition> occupied)
    {
        const double step = 48;
        var maxExistingX = occupied.Count == 0 ? 320 : occupied.Max(position => Math.Abs(position.X));
        var maxExistingY = occupied.Count == 0 ? 320 : occupied.Max(position => Math.Abs(position.Y));
        var searchMargin = Math.Max(420, Math.Max(maxExistingX, maxExistingY) * 0.20);

        var minX = Math.Floor((-maxExistingX - searchMargin) / step) * step;
        var maxX = Math.Ceiling((maxExistingX + searchMargin) / step) * step;
        var minY = Math.Floor((-maxExistingY - searchMargin) / step) * step;
        var maxY = Math.Ceiling((maxExistingY + searchMargin) / step) * step;

        var bestPosition = new ScatterPosition(maxExistingX + AppNodeWidth + 60, 0);
        var bestScore = double.PositiveInfinity;

        // Search the existing cloud for a vacant gap. Coordinates of saved nodes
        // are never relaxed or re-randomized to make room for the newcomer.
        for (var y = minY; y <= maxY; y += step)
        {
            for (var x = minX; x <= maxX; x += step)
            {
                var candidate = new ScatterPosition(x, y);
                if (!IsPositionAvailable(candidate, occupied))
                    continue;

                var nearestDistanceSquared = occupied.Count == 0
                    ? 0
                    : occupied.Min(existing =>
                    {
                        var dx = candidate.X - existing.X;
                        var dy = candidate.Y - existing.Y;
                        return dx * dx + dy * dy;
                    });

                // Prefer a nearby vacant gap over pushing the graph outward.
                // Existing nodes are never moved to create the gap.
                var nearestDistance = Math.Sqrt(nearestDistanceSquared);
                var distanceFromRoot = Math.Sqrt(x * x + y * y);
                var score = distanceFromRoot + nearestDistance * 0.35;

                if (score < bestScore)
                {
                    bestScore = score;
                    bestPosition = candidate;
                }
            }
        }

        // If the current cloud is completely packed, place the new node just
        // beyond its right edge rather than moving any existing node.
        if (double.IsPositiveInfinity(bestScore))
        {
            var fallbackX = maxExistingX + AppNodeWidth + 60;
            while (!IsPositionAvailable(new ScatterPosition(fallbackX, 0), occupied))
                fallbackX += AppNodeWidth + 60;

            bestPosition = new ScatterPosition(fallbackX, 0);
        }

        return bestPosition;
    }

    private static bool IsPositionAvailable(
        ScatterPosition candidate,
        IReadOnlyList<ScatterPosition> occupied)
    {
        // Keep the System node and its labels clear.
        if (Math.Abs(candidate.X) < 205 && Math.Abs(candidate.Y) < 145)
            return false;

        return !occupied.Any(existing =>
            Math.Abs(candidate.X - existing.X) < AppNodeWidth + 22 &&
            Math.Abs(candidate.Y - existing.Y) < AppNodeHeight + 20);
    }

    private void DrawGraph(bool centerView = true)
    {
        GraphCanvas.Children.Clear();

        // Keep one stable graph coordinate space. Camera movement is a render transform.
        GraphCanvas.Width = _graphBaseSize;
        GraphCanvas.Height = _graphBaseSize;

        var centerX = _graphBaseSize / 2;
        var centerY = _graphBaseSize / 2;
        var root = new GraphPoint(centerX, centerY);

        var appLabelBackgrounds = _applications
            .Select(CreateApplicationLabel)
            .ToList();
        var appDataLabelBackgrounds = _visibleAppDataDirectories
            .ToDictionary(directory => directory.Id, CreateAppDataLabel,
                StringComparer.OrdinalIgnoreCase);

        // Obstacles use the measured black background dimensions, not the
        // invisible positioning hosts surrounding each label.
        var labelObstacles = new Dictionary<string, LabelObstacle>(
            StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            var applicationId = ApplicationLayoutStore.GetStableId(_applications[i]);
            var label = appLabelBackgrounds[i];
            var labelTop = centerY + _positions[i].Y + 15;
            labelObstacles[applicationId] = new LabelObstacle(
                centerX + _positions[i].X - label.DesiredSize.Width / 2,
                labelTop,
                centerX + _positions[i].X + label.DesiredSize.Width / 2,
                labelTop + label.DesiredSize.Height);
        }

        foreach (var directory in _visibleAppDataDirectories)
        {
            if (!_appDataPositions.TryGetValue(directory.Id, out var position))
                continue;

            var label = appDataLabelBackgrounds[directory.Id];
            var labelTop = centerY + position.Y + 10;
            labelObstacles[directory.Id] = new LabelObstacle(
                centerX + position.X - label.DesiredSize.Width / 2,
                labelTop,
                centerX + position.X + label.DesiredSize.Width / 2,
                labelTop + label.DesiredSize.Height);
        }

        var waypointMarkers = new List<GraphPoint>();
        var routeIndex = 0;

        void AddConnector(
            GraphPoint start,
            GraphPoint end,
            string? sourceId,
            string? targetId,
            bool showWaypoint)
        {
            var margin = 180.0;
            var minX = Math.Min(start.X, end.X) - margin;
            var maxX = Math.Max(start.X, end.X) + margin;
            var minY = Math.Min(start.Y, end.Y) - margin;
            var maxY = Math.Max(start.Y, end.Y) + margin;

            var nearbyObstacles = labelObstacles
                .Where(pair =>
                    !string.Equals(pair.Key, sourceId, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(pair.Key, targetId, StringComparison.OrdinalIgnoreCase) &&
                    pair.Value.Right >= minX &&
                    pair.Value.Left <= maxX &&
                    pair.Value.Bottom >= minY &&
                    pair.Value.Top <= maxY)
                .Select(pair => pair.Value.Inflate(16))
                .ToList();

            var route = FindConstellationRoute(start, end, nearbyObstacles, routeIndex++);
            var geometry = CreateConnectorGeometry(route, out var routeMarkers);
            if (showWaypoint)
                waypointMarkers.AddRange(routeMarkers);

            var connector = new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = geometry,
                Stroke = new SolidColorBrush(Color.FromArgb(92, 105, 117, 132)),
                StrokeThickness = 1.1
            };
            GraphCanvas.Children.Add(connector);
        }

        // Layer 2: installed applications remain attached to the System node.
        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            var applicationId = ApplicationLayoutStore.GetStableId(_applications[i]);
            AddConnector(
                root,
                new GraphPoint(centerX + _positions[i].X, centerY + _positions[i].Y),
                null,
                applicationId,
                true);
        }

        var directoryPositions = _appDataPositions.ToDictionary(
            pair => pair.Key,
            pair => new GraphPoint(centerX + pair.Value.X, centerY + pair.Value.Y),
            StringComparer.OrdinalIgnoreCase);

        var applicationPositions = _applications
            .Select((application, index) => new
            {
                Id = ApplicationLayoutStore.GetStableId(application),
                Position = index < _positions.Count
                    ? new GraphPoint(centerX + _positions[index].X, centerY + _positions[index].Y)
                    : root
            })
            .ToDictionary(item => item.Id, item => item.Position, StringComparer.OrdinalIgnoreCase);

        // The three AppData areas appear as branches of the application in focus.
        if (_focusedApplicationId is not null &&
            applicationPositions.TryGetValue(_focusedApplicationId, out var focusedApplicationPosition))
        {
            foreach (var directory in _visibleAppDataDirectories.Where(item => item.IsScopeRoot))
            {
                if (!directoryPositions.TryGetValue(directory.Id, out var endpoint))
                    continue;

                AddConnector(
                    focusedApplicationPosition,
                    endpoint,
                    _focusedApplicationId,
                    directory.Id,
                    true);
            }
        }

        // Only expanded branches are rendered. Each visible folder connects to
        // its actual parent, never to an unrelated folder or to the System node.
        foreach (var directory in _visibleAppDataDirectories.Where(item => item.ParentId is not null))
        {
            if (!directoryPositions.TryGetValue(directory.Id, out var endpoint) ||
                !directoryPositions.TryGetValue(directory.ParentId!, out var parent))
            {
                continue;
            }

            AddConnector(
                parent,
                endpoint,
                directory.ParentId,
                directory.Id,
                directory.Depth <= 2);
        }

        // A matched folder also gets a direct relationship to the focused app.
        // This is restricted to that app so unrelated app branches do not clutter
        // the currently opened constellation.
        if (_focusedApplicationId is not null &&
            applicationPositions.TryGetValue(_focusedApplicationId, out var relatedApplicationPosition))
        {
            foreach (var directory in _visibleAppDataDirectories)
            {
                if (!directoryPositions.TryGetValue(directory.Id, out var directoryPosition) ||
                    !directory.RelatedApplicationIds.Any(id =>
                        string.Equals(id, _focusedApplicationId, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                AddConnector(
                    relatedApplicationPosition,
                    directoryPosition,
                    _focusedApplicationId,
                    directory.Id,
                    true);
            }
        }

        // Render intermediate route points first, beneath all graph nodes.
        foreach (var marker in waypointMarkers)
        {
            var waypoint = new Ellipse
            {
                Width = 3.5,
                Height = 3.5,
                Fill = new SolidColorBrush(Color.FromArgb(150, 214, 183, 122))
            };
            Canvas.SetLeft(waypoint, marker.X - 1.75);
            Canvas.SetTop(waypoint, marker.Y - 1.75);
            GraphCanvas.Children.Add(waypoint);
        }

        // Layer 3 folder points and labels.
        foreach (var directory in _visibleAppDataDirectories)
        {
            if (!directoryPositions.TryGetValue(directory.Id, out var position))
                continue;

            DrawAppDataNode(
                directory,
                appDataLabelBackgrounds[directory.Id],
                position.X,
                position.Y);
        }

        // Layer 2 installed application points and labels, now 25% larger.
        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            DrawApplicationNode(
                appLabelBackgrounds[i],
                centerX + _positions[i].X,
                centerY + _positions[i].Y);
        }

        DrawSystemNode(centerX, centerY);
        AppCountText.Text = $"{_applications.Count} APPS";

        if (centerView)
            CenterGraph();
        else
            GraphScrollViewer.UpdateLayout();
    }

    private void BuildVisibleAppDataLayout()
    {
        _appDataPositions = new Dictionary<string, ScatterPosition>(
            StringComparer.OrdinalIgnoreCase);
        _visibleAppDataDirectories = Array.Empty<AppDataDirectory>();

        if (_focusedApplicationId is null)
            return;

        var applicationIndex = -1;
        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            if (string.Equals(
                ApplicationLayoutStore.GetStableId(_applications[i]),
                _focusedApplicationId,
                StringComparison.OrdinalIgnoreCase))
            {
                applicationIndex = i;
                break;
            }
        }

        if (applicationIndex < 0)
            return;

        var directoriesById = _appDataDirectories.ToDictionary(
            directory => directory.Id,
            StringComparer.OrdinalIgnoreCase);

        // A scope is eligible only when the scanner found a directory that
        // actually matches this application inside that Local/LocalLow/Roaming tree.
        var matchedDirectories = _appDataDirectories
            .Where(directory =>
                !directory.IsScopeRoot &&
                directory.RelatedApplicationIds.Contains(
                    _focusedApplicationId,
                    StringComparer.OrdinalIgnoreCase))
            .ToArray();

        if (matchedDirectories.Length == 0)
            return;

        var matchingScopes = matchedDirectories
            .Select(directory => directory.Scope)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Keep only the real path from each scope root to the matched app folder,
        // plus the descendants beneath that matched folder. Do not expose every
        // unrelated folder that happens to share the same Local/LocalLow/Roaming root.
        var relevantDirectoryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var matchedDirectory in matchedDirectories)
        {
            var ancestor = matchedDirectory;
            while (true)
            {
                relevantDirectoryIds.Add(ancestor.Id);

                if (ancestor.ParentId is null ||
                    !directoriesById.TryGetValue(ancestor.ParentId, out ancestor!))
                {
                    break;
                }
            }

            var pendingDirectories = new Stack<AppDataDirectory>();
            pendingDirectories.Push(matchedDirectory);

            while (pendingDirectories.Count > 0)
            {
                var pendingDirectory = pendingDirectories.Pop();
                relevantDirectoryIds.Add(pendingDirectory.Id);

                if (!_appDataChildrenByParent.TryGetValue(
                    pendingDirectory.Id, out var descendants))
                {
                    continue;
                }

                foreach (var descendant in descendants)
                    pendingDirectories.Push(descendant);
            }
        }

        var applicationPosition = _positions[applicationIndex];
        var applicationAngle = Math.Atan2(applicationPosition.Y, applicationPosition.X);

        // Reserve all Layer 2 labels and the System label as fixed obstacles.
        // AppData placement never changes saved application coordinates.
        var occupiedBounds = new List<AppDataNodeBounds>
        {
            new(-140, -85, 140, 85)
        };

        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            var position = _positions[i];
            occupiedBounds.Add(new AppDataNodeBounds(
                position.X - AppNodeWidth / 2 - 14,
                position.Y - 18,
                position.X + AppNodeWidth / 2 + 14,
                position.Y + 160));
        }

        var roots = _appDataDirectories
            .Where(directory =>
                directory.IsScopeRoot &&
                matchingScopes.Contains(directory.Scope))
            .OrderBy(directory => directory.Scope switch
            {
                "Local" => 0,
                "LocalLow" => 1,
                "Roaming" => 2,
                _ => 3
            })
            .ToArray();

        const double rootDistance = 405;
        for (var i = 0; i < roots.Length; i++)
        {
            var rootOffset = (i - (roots.Length - 1) / 2.0) * 0.30;
            var preferredLateral = Math.Tan(rootOffset) * rootDistance;
            var position = FindAppDataNodePosition(
                applicationPosition,
                applicationAngle,
                rootDistance,
                preferredLateral,
                roots[i],
                occupiedBounds);

            _appDataPositions[roots[i].Id] = position;
            occupiedBounds.Add(GetAppDataNodeBounds(roots[i], position));
        }

        var visibleIds = new HashSet<string>(
            roots.Select(directory => directory.Id),
            StringComparer.OrdinalIgnoreCase);

        if (_focusedAppDataDirectoryId is null)
        {
            _visibleAppDataDirectories = roots;
            return;
        }

        if (!directoriesById.TryGetValue(
            _focusedAppDataDirectoryId,
            out var focusedDirectory) ||
            !relevantDirectoryIds.Contains(focusedDirectory.Id))
        {
            _focusedAppDataDirectoryId = null;
            _visibleAppDataDirectories = roots;
            return;
        }

        // Keep the entire ancestry visible while expanding only the selected
        // folder's next level. Each child is placed in a free forward-facing slot.
        var ancestry = new List<AppDataDirectory>();
        var current = focusedDirectory;
        while (true)
        {
            ancestry.Add(current);
            if (current.ParentId is null ||
                !directoriesById.TryGetValue(current.ParentId, out current!))
            {
                break;
            }
        }
        ancestry.Reverse();

        foreach (var parent in ancestry)
        {
            if (!_appDataPositions.TryGetValue(parent.Id, out var parentPosition) ||
                !_appDataChildrenByParent.TryGetValue(parent.Id, out var allChildren))
            {
                continue;
            }

            var children = allChildren
                .Where(child => relevantDirectoryIds.Contains(child.Id))
                .ToArray();

            var outwardAngle = Math.Atan2(parentPosition.Y, parentPosition.X);
            var baseDistance = parent.IsScopeRoot ? 275.0 : 225.0;

            for (var i = 0; i < children.Length; i++)
            {
                var child = children[i];
                var fanOffset = GetOutwardFanOffset(child.Id, i, children.Length);
                var preferredLateral = Math.Tan(fanOffset) * baseDistance;
                var position = FindAppDataNodePosition(
                    parentPosition,
                    outwardAngle,
                    baseDistance + Math.Sqrt(i) * 12,
                    preferredLateral,
                    child,
                    occupiedBounds);

                _appDataPositions[child.Id] = position;
                occupiedBounds.Add(GetAppDataNodeBounds(child, position));
                visibleIds.Add(child.Id);
            }
        }

        _visibleAppDataDirectories = _appDataDirectories
            .Where(directory => visibleIds.Contains(directory.Id))
            .ToArray();
    }

    private static AppDataNodeBounds GetAppDataNodeBounds(
        AppDataDirectory directory,
        ScatterPosition position)
    {
        // Folder names wrap inside a 206px label. Estimate extra vertical space
        // for longer names instead of assuming every label is one line tall.
        var wrappedLines = Math.Max(1, (int)Math.Ceiling(directory.Name.Length / 24.0));
        var estimatedLabelHeight = 28 + wrappedLines * 13;
        var bottomOffset = Math.Max(96, 10 + estimatedLabelHeight + 12);

        return new AppDataNodeBounds(
            position.X - AppDataNodeWidth / 2 - 8,
            position.Y - 16,
            position.X + AppDataNodeWidth / 2 + 8,
            position.Y + bottomOffset);
    }

    private static ScatterPosition FindAppDataNodePosition(
        ScatterPosition parentPosition,
        double outwardAngle,
        double preferredForwardDistance,
        double preferredLateralDistance,
        AppDataDirectory directory,
        IReadOnlyList<AppDataNodeBounds> occupiedBounds)
    {
        var outwardX = Math.Cos(outwardAngle);
        var outwardY = Math.Sin(outwardAngle);
        var tangentX = -outwardY;
        var tangentY = outwardX;
        var stableNudge = (GetStableAngle(directory.Id) / (Math.PI * 2) - 0.5) * 18;
        int[] sideSlots = [0, -1, 1, -2, 2];

        bool IsAvailable(ScatterPosition candidate)
        {
            var paddedBounds = GetAppDataNodeBounds(directory, candidate).Inflate(12);
            return !occupiedBounds.Any(existing => paddedBounds.Intersects(existing));
        }

        // Five lateral slots form a compact row. Additional rows move farther
        // outward, so dense folders spread instead of piling onto one another.
        // Every candidate is checked against already placed labels and fixed nodes.
        for (var attempt = 0; attempt < 500; attempt++)
        {
            var row = attempt / sideSlots.Length;
            var sideSlot = sideSlots[attempt % sideSlots.Length];
            var forward = preferredForwardDistance + row * 122;
            var lateral = preferredLateralDistance + sideSlot * 272 + stableNudge;

            var candidate = new ScatterPosition(
                parentPosition.X + outwardX * forward + tangentX * lateral,
                parentPosition.Y + outwardY * forward + tangentY * lateral);

            if (IsAvailable(candidate))
                return candidate;
        }

        // Extremely dense fallback: preserve outward direction and keep moving
        // forward until a free label rectangle is found.
        var fallbackForward = preferredForwardDistance + 500 * 122 / sideSlots.Length;
        while (true)
        {
            var candidate = new ScatterPosition(
                parentPosition.X + outwardX * fallbackForward +
                    tangentX * (preferredLateralDistance + stableNudge),
                parentPosition.Y + outwardY * fallbackForward +
                    tangentY * (preferredLateralDistance + stableNudge));

            if (IsAvailable(candidate))
                return candidate;

            fallbackForward += 140;
        }
    }

    private void UpdateProgressiveExpansion(bool allowFocusChange = true)
    {
        // Zooming out is only a camera/framing operation. It must never fold
        // the branch or forget the selected folder; Fold AppData does that.
        if (!allowFocusChange)
            return;

        var previousApplicationId = _focusedApplicationId;
        var previousDirectoryId = _focusedAppDataDirectoryId;
        var nextApplicationId = previousApplicationId;
        var nextDirectoryId = previousDirectoryId;

        if (_targetZoom >= AppDataRevealZoom)
        {
            string? nearestApplicationId = null;
            var nearestApplicationDistance = double.PositiveInfinity;
            var currentApplicationDistance = double.PositiveInfinity;

            for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
            {
                var id = ApplicationLayoutStore.GetStableId(_applications[i]);
                var distance = GetScreenDistance(_positions[i]);
                if (distance < nearestApplicationDistance)
                {
                    nearestApplicationDistance = distance;
                    nearestApplicationId = id;
                }

                if (string.Equals(id, nextApplicationId, StringComparison.OrdinalIgnoreCase))
                    currentApplicationDistance = distance;
            }

            if (nextApplicationId is null)
            {
                if (nearestApplicationDistance <= AppDataApplicationFocusRadius)
                    nextApplicationId = nearestApplicationId;
            }
            else if (!string.Equals(
                         nearestApplicationId,
                         nextApplicationId,
                         StringComparison.OrdinalIgnoreCase) &&
                     nearestApplicationDistance <= AppDataApplicationFocusRadius &&
                     nearestApplicationDistance + AppDataApplicationSwitchMargin < currentApplicationDistance)
            {
                // A different app can take focus when the user deliberately
                // zooms/pans toward it. Moving away never auto-closes a branch.
                nextApplicationId = nearestApplicationId;
            }

            if (!string.Equals(
                nextApplicationId,
                previousApplicationId,
                StringComparison.OrdinalIgnoreCase))
            {
                nextDirectoryId = null;
            }

            _focusedApplicationId = nextApplicationId;
            _focusedAppDataDirectoryId = nextDirectoryId;

            if (!string.IsNullOrWhiteSpace(nextApplicationId))
            {
                // New app focus builds only scope roots that contain a folder
                // matched to this application before testing folder focus.
                if (!string.Equals(
                    nextApplicationId,
                    previousApplicationId,
                    StringComparison.OrdinalIgnoreCase))
                {
                    BuildVisibleAppDataLayout();
                }

                // The threshold controls when a new folder may be opened. It
                // does not clear an already-open folder while zooming out.
                if (_targetZoom >= AppDataFolderRevealZoom)
                {
                    string? nearestDirectoryId = null;
                    var nearestDirectoryDistance = double.PositiveInfinity;
                    var currentDirectoryDistance = double.PositiveInfinity;

                    foreach (var directory in _visibleAppDataDirectories)
                    {
                        if (!_appDataPositions.TryGetValue(directory.Id, out var position))
                            continue;

                        var distance = GetScreenDistance(position);
                        if (distance < nearestDirectoryDistance)
                        {
                            nearestDirectoryDistance = distance;
                            nearestDirectoryId = directory.Id;
                        }

                        if (string.Equals(
                            directory.Id,
                            nextDirectoryId,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            currentDirectoryDistance = distance;
                        }
                    }

                    if (nextDirectoryId is null)
                    {
                        if (nearestDirectoryDistance <= AppDataFolderFocusRadius)
                            nextDirectoryId = nearestDirectoryId;
                    }
                    else if (!string.Equals(
                                 nearestDirectoryId,
                                 nextDirectoryId,
                                 StringComparison.OrdinalIgnoreCase) &&
                             nearestDirectoryDistance <= AppDataFolderFocusRadius &&
                             nearestDirectoryDistance + AppDataFolderSwitchMargin < currentDirectoryDistance)
                    {
                        nextDirectoryId = nearestDirectoryId;
                    }
                }
            }
            else
            {
                nextDirectoryId = null;
            }
        }

        if (string.Equals(previousApplicationId, nextApplicationId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(previousDirectoryId, nextDirectoryId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _focusedApplicationId = nextApplicationId;
        _focusedAppDataDirectoryId = nextDirectoryId;
        BuildVisibleAppDataLayout();
        UpdateGraphBounds(preserveCamera: true);
        DrawGraph(centerView: false);
    }

    private double GetScreenDistance(ScatterPosition position)
    {
        var graphCenter = _graphBaseSize / 2;
        var screenX = GraphScrollViewer.ActualWidth / 2 +
            (graphCenter + position.X - _targetCameraX) * _targetZoom;
        var screenY = GraphScrollViewer.ActualHeight / 2 +
            (graphCenter + position.Y - _targetCameraY) * _targetZoom;

        var centerDeltaX = screenX - GraphScrollViewer.ActualWidth / 2;
        var centerDeltaY = screenY - GraphScrollViewer.ActualHeight / 2;
        var centerDistance = Math.Sqrt(
            centerDeltaX * centerDeltaX + centerDeltaY * centerDeltaY);

        if (!_hasLastInteractionPosition)
            return centerDistance;

        // Zooming directly over a node should expand it even when the pointer
        // is away from the viewport center. Panning also updates this position.
        var pointerDeltaX = screenX - _lastInteractionPosition.X;
        var pointerDeltaY = screenY - _lastInteractionPosition.Y;
        var pointerDistance = Math.Sqrt(
            pointerDeltaX * pointerDeltaX + pointerDeltaY * pointerDeltaY);

        return Math.Min(centerDistance, pointerDistance);
    }

    private static double GetStableAngle(string value)
    {
        // FNV-1a gives a stable branch orientation across application launches.
        uint hash = 2166136261;
        foreach (var character in value)
        {
            hash ^= character;
            hash *= 16777619;
        }

        return hash / (double)uint.MaxValue * Math.PI * 2;
    }

    private static double GetAppDataSiblingSpacing(
        IReadOnlyList<AppDataDirectory> directories)
    {
        const double collisionWidth = AppDataNodeWidth + 24;
        var maximumLabelHeight = directories.Count == 0
            ? 48
            : directories.Max(directory => GetAppDataLabelCollisionHeight(directory));
        var collisionHeight = maximumLabelHeight + 24;

        // The extra margin accounts for halos and keeps long wrapped names apart.
        var diagonalClearance = Math.Sqrt(
            collisionWidth * collisionWidth + collisionHeight * collisionHeight);

        return Math.Max(320, diagonalClearance + 24);
    }

    private static double GetAppDataLabelCollisionHeight(AppDataDirectory directory)
    {
        // AppData names wrap inside a 206px label. Estimate conservatively so
        // unusually long folder names receive more separation than short ones.
        var wrappedLines = Math.Max(1, (int)Math.Ceiling(directory.Name.Length / 24.0));
        return 28 + wrappedLines * 13;
    }

    private bool IsAppDataPositionAvailable(
        AppDataDirectory directory,
        ScatterPosition candidatePosition,
        IReadOnlyList<KeyValuePair<string, ScatterPosition>> occupiedAppDataPositions,
        IReadOnlyDictionary<string, AppDataDirectory> directoriesById)
    {
        var candidateBounds = new LabelObstacle(
            candidatePosition.X - AppDataNodeWidth / 2,
            candidatePosition.Y + 10,
            candidatePosition.X + AppDataNodeWidth / 2,
            candidatePosition.Y + 10 + GetAppDataLabelCollisionHeight(directory))
            .Inflate(10);

        // Keep the System node's large central label clear.
        var systemBounds = new LabelObstacle(-126, -69, 126, 69).Inflate(12);
        if (LabelObstaclesOverlap(candidateBounds, systemBounds))
            return false;

        // Layer 2 nodes are fixed obstacles; their saved positions are never moved.
        for (var i = 0; i < _positions.Count; i++)
        {
            var applicationPosition = _positions[i];
            var applicationBounds = new LabelObstacle(
                applicationPosition.X - AppNodeWidth / 2,
                applicationPosition.Y + 15,
                applicationPosition.X + AppNodeWidth / 2,
                applicationPosition.Y + 15 + AppNodeHeight)
                .Inflate(10);

            if (LabelObstaclesOverlap(candidateBounds, applicationBounds))
                return false;
        }

        foreach (var occupied in occupiedAppDataPositions)
        {
            if (!directoriesById.TryGetValue(occupied.Key, out var occupiedDirectory))
                continue;

            var occupiedBounds = new LabelObstacle(
                occupied.Value.X - AppDataNodeWidth / 2,
                occupied.Value.Y + 10,
                occupied.Value.X + AppDataNodeWidth / 2,
                occupied.Value.Y + 10 + GetAppDataLabelCollisionHeight(occupiedDirectory))
                .Inflate(10);

            if (LabelObstaclesOverlap(candidateBounds, occupiedBounds))
                return false;
        }

        return true;
    }

    private static bool LabelObstaclesOverlap(
        LabelObstacle first,
        LabelObstacle second)
    {
        return first.Left < second.Right &&
            first.Right > second.Left &&
            first.Top < second.Bottom &&
            first.Bottom > second.Top;
    }

    private static double GetOutwardFanOffset(string childId, int index, int count)
    {
        // A small stable variation keeps sibling paths organic; the bounded
        // fan stays within the forward-facing hemisphere.
        var organicVariation = (GetStableAngle(childId) / (Math.PI * 2) - 0.5) * 0.16;
        var spread = count <= 1
            ? 0
            : ((double)index / (count - 1) - 0.5) * 0.86;

        return Math.Clamp(spread + organicVariation, -0.56, 0.56);
    }

    private List<ScatterPosition> CreateScatterPositions(int count, out double spread)
    {
        var positions = new List<ScatterPosition>(count);

        // A loose random cloud, with enough room for full wrapped labels.
        spread = Math.Max(320, 210 + Math.Sqrt(Math.Max(1, count)) * 62);

        for (var i = 0; i < count; i++)
        {
            var placed = false;

            while (!placed)
            {
                var attempts = Math.Max(600, count * 40);

                for (var attempt = 0; attempt < attempts; attempt++)
                {
                    var x = (_layoutRandom.NextDouble() * 2 - 1) * spread;
                    var y = (_layoutRandom.NextDouble() * 2 - 1) * spread;

                    // Leave a clear pocket around the central System node and its labels.
                    if (Math.Abs(x) < 205 && Math.Abs(y) < 145)
                        continue;

                    // Avoid collisions between the floating full-name labels.
                    var overlaps = positions.Any(existing =>
                        Math.Abs(x - existing.X) < AppNodeWidth + 22 &&
                        Math.Abs(y - existing.Y) < AppNodeHeight + 20);

                    if (overlaps)
                        continue;

                    positions.Add(new ScatterPosition(x, y));
                    placed = true;
                    break;
                }

                // Increase the field only when the current area is genuinely crowded.
                if (!placed)
                    spread += 60;
            }
        }

        return positions;
    }

    private readonly record struct ScatterPosition(double X, double Y);

    private readonly record struct AppDataNodeBounds(
        double Left,
        double Top,
        double Right,
        double Bottom)
    {
        public AppDataNodeBounds Inflate(double amount) => new(
            Left - amount,
            Top - amount,
            Right + amount,
            Bottom + amount);

        public bool Intersects(AppDataNodeBounds other) =>
            Left < other.Right &&
            Right > other.Left &&
            Top < other.Bottom &&
            Bottom > other.Top;
    }

    private void GraphScrollViewer_PointerWheelChanged(
        object sender,
        PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(GraphScrollViewer);
        var wheelDelta = point.Properties.MouseWheelDelta;
        e.Handled = true;

        if (wheelDelta == 0)
            return;

        var pointer = point.Position;
        _lastInteractionPosition = pointer;
        _hasLastInteractionPosition = true;
        var viewportCenterX = GraphScrollViewer.ActualWidth / 2;
        var viewportCenterY = GraphScrollViewer.ActualHeight / 2;

        // Resolve the anchor against the target camera so rapid wheel events accumulate.
        var previousZoom = _targetZoom;
        var anchorWorldX = _targetCameraX + (pointer.X - viewportCenterX) / previousZoom;
        var anchorWorldY = _targetCameraY + (pointer.Y - viewportCenterY) / previousZoom;

        // Match the standalone prototype's wheel response.
        var zoomFactor = Math.Exp(wheelDelta * 0.00135);
        var newZoom = Math.Clamp(previousZoom * zoomFactor, MinZoom, MaxZoom);

        if (Math.Abs(newZoom - previousZoom) < 0.00001)
            return;

        _targetZoom = newZoom;
        _targetCameraX = anchorWorldX - (pointer.X - viewportCenterX) / newZoom;
        _targetCameraY = anchorWorldY - (pointer.Y - viewportCenterY) / newZoom;

        // Only zooming in may select a new branch/folder. Zooming out preserves
        // the expanded path exactly as it is so the user can frame a screenshot.
        UpdateProgressiveExpansion(allowFocusChange: newZoom > previousZoom);
        StartCameraAnimation();
    }

    private void GraphScrollViewer_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_pointerHandlersAttached)
        {
            // Capture input on the canvas before it can become normal ScrollViewer scrolling.
            GraphViewport.AddHandler(
                UIElement.PointerWheelChangedEvent,
                new PointerEventHandler(GraphScrollViewer_PointerWheelChanged),
                true);
            GraphViewport.AddHandler(
                UIElement.PointerPressedEvent,
                new PointerEventHandler(GraphCanvas_PointerPressed),
                true);
            GraphViewport.AddHandler(
                UIElement.PointerMovedEvent,
                new PointerEventHandler(GraphCanvas_PointerMoved),
                true);
            GraphViewport.AddHandler(
                UIElement.PointerReleasedEvent,
                new PointerEventHandler(GraphCanvas_PointerReleased),
                true);
            GraphViewport.AddHandler(
                UIElement.PointerCanceledEvent,
                new PointerEventHandler(GraphCanvas_PointerReleased),
                true);

            _pointerHandlersAttached = true;
        }

        CenterGraph();
    }

    private void GraphScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyCameraTransform();
    }

    private void GraphCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(GraphScrollViewer);

        // Only the primary mouse button pans; touch and pen pointers can pan directly.
        if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse &&
            !point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPanning = true;
        _activePointerId = e.Pointer.PointerId;
        _lastPointerPosition = point.Position;
        _lastInteractionPosition = point.Position;
        _hasLastInteractionPosition = true;
        GraphViewport.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void GraphCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPanning || e.Pointer.PointerId != _activePointerId)
            return;

        var point = e.GetCurrentPoint(GraphScrollViewer).Position;
        var deltaX = point.X - _lastPointerPosition.X;
        var deltaY = point.Y - _lastPointerPosition.Y;

        _targetCameraX -= deltaX / _targetZoom;
        _targetCameraY -= deltaY / _targetZoom;
        _lastPointerPosition = point;
        _lastInteractionPosition = point;
        _hasLastInteractionPosition = true;

        UpdateProgressiveExpansion();
        StartCameraAnimation();
        e.Handled = true;
    }

    private void GraphCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPanning || e.Pointer.PointerId != _activePointerId)
            return;

        _isPanning = false;
        GraphViewport.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void StartCameraAnimation()
    {
        if (_renderingAttached)
            return;

        _lastFrameTimestamp = 0;
        CompositionTarget.Rendering += CompositionTarget_Rendering;
        _renderingAttached = true;
    }

    private void CompositionTarget_Rendering(object? sender, object e)
    {
        var now = Stopwatch.GetTimestamp();
        var deltaSeconds = _lastFrameTimestamp == 0
            ? 1.0 / 60.0
            : (now - _lastFrameTimestamp) / (double)Stopwatch.Frequency;
        _lastFrameTimestamp = now;

        // Frame-rate-independent exponential easing; wheel events never restart an animation.
        deltaSeconds = Math.Clamp(deltaSeconds, 0, 0.064);
        var blend = 1.0 - Math.Exp(-deltaSeconds / CameraSmoothingSeconds);

        _cameraX += (_targetCameraX - _cameraX) * blend;
        _cameraY += (_targetCameraY - _cameraY) * blend;

        var logZoom = Math.Log(_zoom);
        var logTargetZoom = Math.Log(_targetZoom);
        _zoom = Math.Exp(logZoom + (logTargetZoom - logZoom) * blend);

        var settled =
            Math.Abs(_targetCameraX - _cameraX) < 0.015 &&
            Math.Abs(_targetCameraY - _cameraY) < 0.015 &&
            Math.Abs(_targetZoom - _zoom) < 0.00008;

        if (settled)
        {
            _cameraX = _targetCameraX;
            _cameraY = _targetCameraY;
            _zoom = _targetZoom;
        }

        ApplyCameraTransform();

        if (settled)
        {
            CompositionTarget.Rendering -= CompositionTarget_Rendering;
            _renderingAttached = false;
            _lastFrameTimestamp = 0;
        }
    }

    private void ApplyCameraTransform()
    {
        var viewportWidth = GraphScrollViewer.ActualWidth;
        var viewportHeight = GraphScrollViewer.ActualHeight;

        _cameraTransform.CenterX = 0;
        _cameraTransform.CenterY = 0;
        _cameraTransform.ScaleX = _zoom;
        _cameraTransform.ScaleY = _zoom;
        _cameraTransform.TranslateX = viewportWidth / 2 - _cameraX * _zoom;
        _cameraTransform.TranslateY = viewportHeight / 2 - _cameraY * _zoom;
    }

    private void CenterGraph()
    {
        // Initial load and rescans reset immediately to the graph's natural center.
        if (_renderingAttached)
        {
            CompositionTarget.Rendering -= CompositionTarget_Rendering;
            _renderingAttached = false;
        }

        _lastFrameTimestamp = 0;
        _cameraX = _targetCameraX = GraphCanvas.Width / 2;
        _cameraY = _targetCameraY = GraphCanvas.Height / 2;
        _zoom = _targetZoom = 1.0;
        ApplyCameraTransform();
    }

    private void FoldAppDataButton_Click(object sender, RoutedEventArgs e)
    {
        // Folding only clears the active expansion selection. It never changes
        // application names, stable IDs, saved Layer 2 positions, or layout data.
        if (_focusedApplicationId is null && _focusedAppDataDirectoryId is null)
            return;

        var hadVisibleAppData = _visibleAppDataDirectories.Count > 0;
        _focusedApplicationId = null;
        _focusedAppDataDirectoryId = null;

        // If this application had no matching folders, there is nothing to
        // redraw; avoid rebuilding the existing application labels needlessly.
        if (!hadVisibleAppData)
            return;

        BuildVisibleAppDataLayout();
        UpdateGraphBounds(preserveCamera: true);
        DrawGraph(centerView: false);
        ApplyCameraTransform();
    }

    private void ResetViewButton_Click(object sender, RoutedEventArgs e)
    {
        // Reset mirrors the prototype: fold the active branch and restore the
        // map's starting camera. Use Fold AppData to keep the current camera.
        _focusedApplicationId = null;
        _focusedAppDataDirectoryId = null;
        BuildVisibleAppDataLayout();
        UpdateGraphBounds(preserveCamera: true);
        DrawGraph(centerView: false);

        _targetCameraX = GraphCanvas.Width / 2;
        _targetCameraY = GraphCanvas.Height / 2;
        _targetZoom = 1.0;
        StartCameraAnimation();
    }

    private void DrawSystemNode(double centerX, double centerY)
    {
        double S(double value) => value;

        var details = new StackPanel
        {
            Spacing = S(5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        details.Children.Add(new TextBlock
        {
            Text = "01  /  ROOT NODE",
            FontSize = S(9),
            FontWeight = FontWeights.Bold,
            CharacterSpacing = 120,
            Foreground = Brush(180, 161, 125),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = "SYSTEM",
            FontSize = S(22),
            FontWeight = FontWeights.Bold,
            Foreground = Brush(235, 231, 221),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = Environment.MachineName,
            FontSize = S(12),
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(222, 190, 132),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = $"USER  /  {Environment.UserName}",
            FontSize = S(10),
            Foreground = Brush(166, 178, 191),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var node = new Border
        {
            Width = S(252),
            Height = S(138),
            Background = Brush(0, 0, 0),
            BorderBrush = Brush(139, 119, 86),
            BorderThickness = new Thickness(S(1.5)),
            CornerRadius = new CornerRadius(S(12)),
            Child = details
        };

        Canvas.SetLeft(node, centerX - S(126));
        Canvas.SetTop(node, centerY - S(69));
        GraphCanvas.Children.Add(node);
    }

    private Border CreateApplicationLabel(InstalledApplication application)
    {
        var details = new StackPanel
        {
            Spacing = 2
        };

        details.Children.Add(new TextBlock
        {
            Text = application.DisplayName,
            MaxWidth = AppNodeWidth - 16,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(229, 228, 222),
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(application.Publisher))
        {
            details.Children.Add(new TextBlock
            {
                Text = application.Publisher,
                MaxWidth = AppNodeWidth - 16,
                FontSize = 11,
                Foreground = Brush(143, 153, 165),
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (string.IsNullOrWhiteSpace(application.ExecutablePath))
        {
            details.Children.Add(new TextBlock
            {
                Text = "INSTALLED ENTRY  ·  NO DIRECT LAUNCHER",
                MaxWidth = AppNodeWidth - 16,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(190, 155, 105),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var labelBackground = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(9, 6.25, 9, 6.25),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = details
        };

        ToolTipService.SetToolTip(
            labelBackground,
            application.ExecutablePath ??
                "Installed program entry. Windows did not expose a direct executable launcher.");

        // Measure at the same width used by the label host so collision checks
        // match the content-sized black background that will actually be drawn.
        labelBackground.Measure(new Windows.Foundation.Size(
            AppNodeWidth,
            double.PositiveInfinity));

        return labelBackground;
    }

    private void DrawApplicationNode(Border labelBackground, double centerX, double centerY)
    {
        // Luminous point with a floating text label; no application card.
        var halo = new Ellipse
        {
            Width = 30,
            Height = 30,
            Fill = new SolidColorBrush(Color.FromArgb(20, 214, 183, 122)),
            Stroke = new SolidColorBrush(Color.FromArgb(95, 214, 183, 122)),
            StrokeThickness = 1.25
        };
        Canvas.SetLeft(halo, centerX - 15);
        Canvas.SetTop(halo, centerY - 15);
        GraphCanvas.Children.Add(halo);

        var star = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = Brush(224, 192, 137),
            Stroke = Brush(244, 227, 194),
            StrokeThickness = 1.25
        };
        Canvas.SetLeft(star, centerX - 5);
        Canvas.SetTop(star, centerY - 5);
        GraphCanvas.Children.Add(star);

        // The invisible host keeps every label centered on its node point;
        // the black Border itself retains its measured, content-sized width.
        var label = new Grid
        {
            Width = AppNodeWidth
        };
        label.Children.Add(labelBackground);
        Canvas.SetLeft(label, centerX - AppNodeWidth / 2);
        Canvas.SetTop(label, centerY + 15);
        GraphCanvas.Children.Add(label);
    }

    private Border CreateAppDataLabel(AppDataDirectory directory)
    {
        var details = new StackPanel
        {
            Spacing = 1
        };

        details.Children.Add(new TextBlock
        {
            Text = directory.Name,
            MaxWidth = AppDataNodeWidth - 14,
            FontSize = directory.IsScopeRoot ? 10 : 9,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(194, 211, 221),
            TextWrapping = TextWrapping.Wrap
        });

        details.Children.Add(new TextBlock
        {
            Text = directory.IsScopeRoot
                ? "APPDATA AREA"
                : $"{directory.Scope.ToUpperInvariant()}  ·  FOLDER",
            MaxWidth = AppDataNodeWidth - 14,
            FontSize = 7,
            Foreground = Brush(119, 151, 171),
            TextWrapping = TextWrapping.Wrap
        });

        var label = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 4, 6, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = details
        };

        ToolTipService.SetToolTip(label, directory.FullPath);
        label.Measure(new Windows.Foundation.Size(
            AppDataNodeWidth,
            double.PositiveInfinity));

        return label;
    }

    private void DrawAppDataNode(
        AppDataDirectory directory,
        Border labelBackground,
        double centerX,
        double centerY)
    {
        var isRoot = directory.IsScopeRoot;
        var haloSize = isRoot ? 20.0 : 14.0;
        var starSize = isRoot ? 7.0 : 5.0;
        var halo = new Ellipse
        {
            Width = haloSize,
            Height = haloSize,
            Fill = new SolidColorBrush(Color.FromArgb(
                isRoot ? (byte)28 : (byte)16,
                126, 177, 205)),
            Stroke = new SolidColorBrush(Color.FromArgb(
                isRoot ? (byte)150 : (byte)85,
                126, 177, 205)),
            StrokeThickness = 1
        };
        Canvas.SetLeft(halo, centerX - haloSize / 2);
        Canvas.SetTop(halo, centerY - haloSize / 2);
        GraphCanvas.Children.Add(halo);

        var star = new Ellipse
        {
            Width = starSize,
            Height = starSize,
            Fill = Brush(145, 190, 211),
            Stroke = Brush(205, 225, 235),
            StrokeThickness = 0.8
        };
        Canvas.SetLeft(star, centerX - starSize / 2);
        Canvas.SetTop(star, centerY - starSize / 2);
        GraphCanvas.Children.Add(star);

        var label = new Grid
        {
            Width = AppDataNodeWidth
        };
        label.Children.Add(labelBackground);
        Canvas.SetLeft(label, centerX - AppDataNodeWidth / 2);
        Canvas.SetTop(label, centerY + 10);
        GraphCanvas.Children.Add(label);
    }

    private ConnectorRoute FindConstellationRoute(
        GraphPoint start,
        GraphPoint end,
        IReadOnlyList<LabelObstacle> obstacles,
        int routeIndex)
    {
        if (TryCreateOrganicRoute(start, end, obstacles, routeIndex, out var organicRoute))
            return new ConnectorRoute(organicRoute, true);

        if (TryFindGridRoute(start, end, obstacles, out var routedPoints))
            return new ConnectorRoute(routedPoints, false);

        // Last-resort fallback only: preserve the connection and the saved node
        // position even if a fully clear route cannot be found in the graph bounds.
        return new ConnectorRoute(new[] { start, end }, false);
    }

    private static bool TryCreateOrganicRoute(
        GraphPoint start,
        GraphPoint end,
        IReadOnlyList<LabelObstacle> obstacles,
        int routeIndex,
        out IReadOnlyList<GraphPoint> route)
    {
        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);

        if (length < 1)
        {
            route = Array.Empty<GraphPoint>();
            return false;
        }

        // Alternate the subtle bend direction and vary its size so the graph
        // reads like a loose star map, not a set of uniform radial spokes.
        var normalX = -deltaY / length;
        var normalY = deltaX / length;
        var side = routeIndex % 2 == 0 ? 1.0 : -1.0;
        var bendAmount = Math.Min(74, Math.Max(30, length * 0.075))
            + (routeIndex % 3) * 8;

        var control = new GraphPoint(
            (start.X + end.X) / 2 + normalX * bendAmount * side,
            (start.Y + end.Y) / 2 + normalY * bendAmount * side);

        // Check the actual quadratic curve, not just its control point.
        const int samples = 48;
        for (var sample = 1; sample < samples; sample++)
        {
            var t = sample / (double)samples;
            var point = QuadraticBezierPoint(start, control, end, t);

            if (obstacles.Any(obstacle => obstacle.Contains(point)))
            {
                route = Array.Empty<GraphPoint>();
                return false;
            }
        }

        route = new[] { start, control, end };
        return true;
    }

    private bool TryFindGridRoute(
        GraphPoint start,
        GraphPoint end,
        IReadOnlyList<LabelObstacle> obstacles,
        out IReadOnlyList<GraphPoint> route)
    {
        const double cellSize = 24;
        const double turnPenalty = 22;
        const int anchorSearchRadius = 12;

        var maxCellX = Math.Max(0, (int)Math.Ceiling(_graphBaseSize / cellSize) - 1);
        var maxCellY = maxCellX;

        GraphPoint CellCenter(int x, int y) => new(
            x * cellSize + cellSize / 2,
            y * cellSize + cellSize / 2);

        bool IsCellOpen(int x, int y)
        {
            if (x < 0 || y < 0 || x > maxCellX || y > maxCellY)
                return false;

            var point = CellCenter(x, y);
            return !obstacles.Any(obstacle => obstacle.Contains(point));
        }

        bool IsClearSegment(GraphPoint first, GraphPoint second) =>
            !obstacles.Any(obstacle => SegmentCrossesRectInterior(first, second, obstacle));

        bool TryFindAnchor(GraphPoint target, out int anchorX, out int anchorY)
        {
            var baseX = (int)Math.Clamp(
                Math.Round((target.X - cellSize / 2) / cellSize), 0, maxCellX);
            var baseY = (int)Math.Clamp(
                Math.Round((target.Y - cellSize / 2) / cellSize), 0, maxCellY);

            for (var radius = 0; radius <= anchorSearchRadius; radius++)
            {
                for (var offsetY = -radius; offsetY <= radius; offsetY++)
                {
                    for (var offsetX = -radius; offsetX <= radius; offsetX++)
                    {
                        if (Math.Max(Math.Abs(offsetX), Math.Abs(offsetY)) != radius)
                            continue;

                        var candidateX = baseX + offsetX;
                        var candidateY = baseY + offsetY;
                        if (!IsCellOpen(candidateX, candidateY))
                            continue;

                        if (!IsClearSegment(target, CellCenter(candidateX, candidateY)))
                            continue;

                        anchorX = candidateX;
                        anchorY = candidateY;
                        return true;
                    }
                }
            }

            anchorX = anchorY = 0;
            return false;
        }

        if (!TryFindAnchor(start, out var startX, out var startY) ||
            !TryFindAnchor(end, out var endX, out var endY))
        {
            route = Array.Empty<GraphPoint>();
            return false;
        }

        var startState = new RouteState(startX, startY, -1);
        var open = new PriorityQueue<RouteState, double>();
        var costs = new Dictionary<RouteState, double>
        {
            [startState] = 0
        };
        var previous = new Dictionary<RouteState, RouteState>();

        open.Enqueue(startState, GridHeuristic(startX, startY, endX, endY));
        RouteState? goalState = null;

        while (open.TryDequeue(out var current, out _))
        {
            if (current.X == endX && current.Y == endY)
            {
                goalState = current;
                break;
            }

            if (!costs.TryGetValue(current, out var currentCost))
                continue;

            var currentPoint = CellCenter(current.X, current.Y);

            for (var direction = 0; direction < GridDirections.Length; direction++)
            {
                var move = GridDirections[direction];
                var nextX = current.X + move.X;
                var nextY = current.Y + move.Y;

                if (!IsCellOpen(nextX, nextY))
                    continue;

                // Do not slip diagonally through the corner of two obstacles.
                if (move.X != 0 && move.Y != 0 &&
                    (!IsCellOpen(current.X + move.X, current.Y) ||
                     !IsCellOpen(current.X, current.Y + move.Y)))
                {
                    continue;
                }

                var nextPoint = CellCenter(nextX, nextY);
                if (!IsClearSegment(currentPoint, nextPoint))
                    continue;

                var moveLength = cellSize * (move.X != 0 && move.Y != 0
                    ? Math.Sqrt(2)
                    : 1);
                var bendCost = current.Direction >= 0 && current.Direction != direction
                    ? turnPenalty
                    : 0;
                var nextCost = currentCost + moveLength + bendCost;
                var nextState = new RouteState(nextX, nextY, direction);

                if (costs.TryGetValue(nextState, out var knownCost) &&
                    nextCost >= knownCost)
                {
                    continue;
                }

                costs[nextState] = nextCost;
                previous[nextState] = current;

                var priority = nextCost + GridHeuristic(nextX, nextY, endX, endY);
                open.Enqueue(nextState, priority);
            }
        }

        if (goalState is null)
        {
            route = Array.Empty<GraphPoint>();
            return false;
        }

        var states = new List<RouteState>();
        var cursor = goalState.Value;
        states.Add(cursor);

        while (cursor != startState)
        {
            if (!previous.TryGetValue(cursor, out var predecessor))
            {
                route = Array.Empty<GraphPoint>();
                return false;
            }

            cursor = predecessor;
            states.Add(cursor);
        }

        states.Reverse();

        var points = new List<GraphPoint> { start };
        foreach (var state in states)
        {
            var point = CellCenter(state.X, state.Y);
            if (Distance(points[^1], point) > 2)
                points.Add(point);
        }

        if (Distance(points[^1], end) > 2)
            points.Add(end);
        else
            points[^1] = end;

        route = SimplifyRoute(points);
        return route.Count >= 2;
    }

    private static double GridHeuristic(int x, int y, int goalX, int goalY)
    {
        var deltaX = Math.Abs(goalX - x);
        var deltaY = Math.Abs(goalY - y);
        var diagonal = Math.Min(deltaX, deltaY);
        var straight = Math.Max(deltaX, deltaY) - diagonal;
        return 24 * (diagonal * Math.Sqrt(2) + straight);
    }

    private static IReadOnlyList<GraphPoint> SimplifyRoute(IReadOnlyList<GraphPoint> points)
    {
        if (points.Count <= 2)
            return points.ToList();

        var simplified = new List<GraphPoint> { points[0] };

        for (var i = 1; i < points.Count - 1; i++)
        {
            var previous = simplified[^1];
            var current = points[i];
            var next = points[i + 1];

            var firstX = current.X - previous.X;
            var firstY = current.Y - previous.Y;
            var secondX = next.X - current.X;
            var secondY = next.Y - current.Y;
            var cross = firstX * secondY - firstY * secondX;
            var dot = firstX * secondX + firstY * secondY;

            if (Math.Abs(cross) > 0.001 || dot < 0)
                simplified.Add(current);
        }

        simplified.Add(points[^1]);
        return simplified;
    }

    private static PathGeometry CreateConnectorGeometry(
        ConnectorRoute route,
        out IReadOnlyList<GraphPoint> waypointMarkers)
    {
        var points = route.Points;
        var markers = new List<GraphPoint>();
        var geometry = new PathGeometry();

        if (points.Count < 2)
        {
            waypointMarkers = markers;
            return geometry;
        }

        var figure = new PathFigure
        {
            StartPoint = new Windows.Foundation.Point(points[0].X, points[0].Y),
            IsClosed = false,
            IsFilled = false
        };

        if (route.IsOrganicCurve && points.Count == 3)
        {
            figure.Segments.Add(new QuadraticBezierSegment
            {
                Point1 = new Windows.Foundation.Point(points[1].X, points[1].Y),
                Point2 = new Windows.Foundation.Point(points[2].X, points[2].Y)
            });

            // Mark a point on the curve itself, not the invisible control point.
            markers.Add(QuadraticBezierPoint(points[0], points[1], points[2], 0.5));
        }
        else
        {
            var currentPoint = points[0];
            const double cornerRadius = 17;

            for (var i = 1; i < points.Count - 1; i++)
            {
                var previous = points[i - 1];
                var corner = points[i];
                var next = points[i + 1];
                var incomingLength = Distance(previous, corner);
                var outgoingLength = Distance(corner, next);

                if (incomingLength < 0.001 || outgoingLength < 0.001)
                    continue;

                var incomingTrim = Math.Min(cornerRadius, incomingLength * 0.42);
                var outgoingTrim = Math.Min(cornerRadius, outgoingLength * 0.42);

                var entry = new GraphPoint(
                    corner.X + (previous.X - corner.X) / incomingLength * incomingTrim,
                    corner.Y + (previous.Y - corner.Y) / incomingLength * incomingTrim);
                var exit = new GraphPoint(
                    corner.X + (next.X - corner.X) / outgoingLength * outgoingTrim,
                    corner.Y + (next.Y - corner.Y) / outgoingLength * outgoingTrim);

                if (Distance(currentPoint, entry) > 0.01)
                {
                    figure.Segments.Add(new LineSegment
                    {
                        Point = new Windows.Foundation.Point(entry.X, entry.Y)
                    });
                }

                figure.Segments.Add(new QuadraticBezierSegment
                {
                    Point1 = new Windows.Foundation.Point(corner.X, corner.Y),
                    Point2 = new Windows.Foundation.Point(exit.X, exit.Y)
                });

                markers.Add(QuadraticBezierPoint(entry, corner, exit, 0.5));
                currentPoint = exit;
            }

            var end = points[^1];
            if (Distance(currentPoint, end) > 0.01)
            {
                figure.Segments.Add(new LineSegment
                {
                    Point = new Windows.Foundation.Point(end.X, end.Y)
                });
            }
        }

        geometry.Figures.Add(figure);
        waypointMarkers = markers;
        return geometry;
    }

    private static GraphPoint QuadraticBezierPoint(
        GraphPoint start,
        GraphPoint control,
        GraphPoint end,
        double progress)
    {
        var inverse = 1 - progress;
        return new GraphPoint(
            inverse * inverse * start.X +
                2 * inverse * progress * control.X +
                progress * progress * end.X,
            inverse * inverse * start.Y +
                2 * inverse * progress * control.Y +
                progress * progress * end.Y);
    }

    private static double Distance(GraphPoint first, GraphPoint second)
    {
        var deltaX = second.X - first.X;
        var deltaY = second.Y - first.Y;
        return Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
    }

    private static bool SegmentCrossesRectInterior(
        GraphPoint start,
        GraphPoint end,
        LabelObstacle rectangle)
    {
        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;

        if (!TryGetOpenAxisInterval(
            start.X, deltaX, rectangle.Left, rectangle.Right,
            out var xEntry, out var xExit))
        {
            return false;
        }

        if (!TryGetOpenAxisInterval(
            start.Y, deltaY, rectangle.Top, rectangle.Bottom,
            out var yEntry, out var yExit))
        {
            return false;
        }

        var entry = Math.Max(0, Math.Max(xEntry, yEntry));
        var exit = Math.Min(1, Math.Min(xExit, yExit));

        return exit - entry > 0.000001;
    }

    private static bool TryGetOpenAxisInterval(
        double origin,
        double delta,
        double minimum,
        double maximum,
        out double entry,
        out double exit)
    {
        if (Math.Abs(delta) < 0.0000001)
        {
            entry = double.NegativeInfinity;
            exit = double.PositiveInfinity;
            return origin > minimum && origin < maximum;
        }

        var first = (minimum - origin) / delta;
        var second = (maximum - origin) / delta;
        entry = Math.Min(first, second);
        exit = Math.Max(first, second);
        return entry < exit;
    }

    private readonly record struct RouteState(int X, int Y, int Direction);

    private readonly record struct ConnectorRoute(
        IReadOnlyList<GraphPoint> Points,
        bool IsOrganicCurve);

    private readonly record struct GraphPoint(double X, double Y);

    private readonly record struct LabelObstacle(
        double Left,
        double Top,
        double Right,
        double Bottom)
    {
        public LabelObstacle Inflate(double amount) => new(
            Left - amount,
            Top - amount,
            Right + amount,
            Bottom + amount);

        public bool Contains(GraphPoint point) =>
            point.X > Left && point.X < Right &&
            point.Y > Top && point.Y < Bottom;
    }

    private static readonly (int X, int Y)[] GridDirections =
    {
        (1, 0),
        (1, 1),
        (0, 1),
        (-1, 1),
        (-1, 0),
        (-1, -1),
        (0, -1),
        (1, -1)
    };

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
