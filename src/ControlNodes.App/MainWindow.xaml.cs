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
    private const double AppNodeWidth = 292;
    private const double AppNodeHeight = 72;

    private readonly Random _layoutRandom = new();

    private IReadOnlyList<InstalledApplication> _applications =
        Array.Empty<InstalledApplication>();
    private List<ScatterPosition> _positions = new();
    private List<SavedApplicationNode> _layoutHistory = new();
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
            // Discovery is always live. Only the node layout is loaded from disk.
            var scanResult = await Task.Run(SystemScanner.ScanInstalledApplications);
            var discoveredApplications = scanResult.Applications;
            var hadNoLayout = _layoutHistory.Count == 0;
            var newNodeCount = ReconcileApplicationLayout(discoveredApplications, hadNoLayout);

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

            var scanMessage =
                $"Control Panel entries: {scanResult.VisibleControlPanelEntries}. " +
                $"Graph nodes: {_applications.Count}. Launchable: {launchableCount}." +
                unresolvedSummary +
                (newNodeCount == 0
                    ? " Saved node positions were kept."
                    : $" Added {newNodeCount} new node(s); existing nodes stayed in place.");

            ScanStatus.Text = scanMessage + saveWarning;
            LayerTwoLabel.Text = $"LAYER 02  ·  INSTALLED APPS  ·  {_applications.Count}";
        }
        catch (Exception ex)
        {
            // Keep the last good graph visible if a live scan fails.
            ScanStatus.Text = $"Scan failed. The saved graph was kept: {ex.Message}";
            LayerTwoLabel.Text = $"LAYER 02  ·  INSTALLED APPS  ·  {_applications.Count} CACHED";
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
        var maxExtent = _positions.Count == 0
            ? 320
            : _positions.Max(position =>
                Math.Max(
                    Math.Abs(position.X) + AppNodeWidth / 2,
                    Math.Abs(position.Y) + AppNodeHeight + 60));

        _spread = Math.Max(320, maxExtent);
        _graphBaseSize = Math.Max(2400, Math.Ceiling((maxExtent + 180) * 2 / 100) * 100);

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
        var labelObstacles = new List<LabelObstacle>();

        // Build labels first so their measured black-background bounds are known.
        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            labelObstacles.Add(DrawApplicationNode(
                _applications[i],
                centerX + _positions[i].X,
                centerY + _positions[i].Y));
        }

        // Draw each system-to-app spoke as a shortest clear route. If a straight
        // spoke would pass behind a label background, route it around that label.
        for (var i = 0; i < _positions.Count; i++)
        {
            var route = FindClearConnectorRoute(
                new GraphPoint(centerX, centerY),
                new GraphPoint(centerX + _positions[i].X, centerY + _positions[i].Y),
                labelObstacles);

            for (var pointIndex = 0; pointIndex < route.Count - 1; pointIndex++)
            {
                var start = route[pointIndex];
                var end = route[pointIndex + 1];
                var connector = new Line
                {
                    X1 = start.X,
                    Y1 = start.Y,
                    X2 = end.X,
                    Y2 = end.Y,
                    Stroke = new SolidColorBrush(Color.FromArgb(95, 105, 117, 132)),
                    StrokeThickness = 1
                };

                // Keep connectors beneath node points and text while their paths
                // stay outside the measured black label backgrounds.
                Canvas.SetZIndex(connector, -1);
                GraphCanvas.Children.Add(connector);
            }
        }

        DrawSystemNode(centerX, centerY);
        AppCountText.Text = $"{_applications.Count} APPS";

        if (centerView)
            CenterGraph();
        else
            GraphScrollViewer.UpdateLayout();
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
        var viewportCenterX = GraphScrollViewer.ActualWidth / 2;
        var viewportCenterY = GraphScrollViewer.ActualHeight / 2;

        // Resolve the anchor against the target camera so rapid wheel events accumulate.
        var anchorWorldX = _targetCameraX + (pointer.X - viewportCenterX) / _targetZoom;
        var anchorWorldY = _targetCameraY + (pointer.Y - viewportCenterY) / _targetZoom;

        // Match the standalone prototype's wheel response.
        var zoomFactor = Math.Exp(wheelDelta * 0.00135);
        var newZoom = Math.Clamp(_targetZoom * zoomFactor, MinZoom, MaxZoom);

        if (Math.Abs(newZoom - _targetZoom) < 0.00001)
            return;

        _targetZoom = newZoom;
        _targetCameraX = anchorWorldX - (pointer.X - viewportCenterX) / newZoom;
        _targetCameraY = anchorWorldY - (pointer.Y - viewportCenterY) / newZoom;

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

    private void ResetViewButton_Click(object sender, RoutedEventArgs e)
    {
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

    private LabelObstacle DrawApplicationNode(InstalledApplication application, double centerX, double centerY)
    {
        double S(double value) => value;

        // Luminous point with a floating text label; no application card.
        var halo = new Ellipse
        {
            Width = S(24),
            Height = S(24),
            Fill = new SolidColorBrush(Color.FromArgb(20, 214, 183, 122)),
            Stroke = new SolidColorBrush(Color.FromArgb(95, 214, 183, 122)),
            StrokeThickness = Math.Max(0.5, S(1))
        };
        Canvas.SetLeft(halo, centerX - S(12));
        Canvas.SetTop(halo, centerY - S(12));
        GraphCanvas.Children.Add(halo);

        var star = new Ellipse
        {
            Width = S(8),
            Height = S(8),
            Fill = Brush(224, 192, 137),
            Stroke = Brush(244, 227, 194),
            StrokeThickness = Math.Max(0.5, S(1))
        };
        Canvas.SetLeft(star, centerX - S(4));
        Canvas.SetTop(star, centerY - S(4));
        GraphCanvas.Children.Add(star);

        var details = new StackPanel
        {
            Spacing = S(2)
        };

        details.Children.Add(new TextBlock
        {
            Text = application.DisplayName,
            MaxWidth = S(AppNodeWidth - 16),
            FontSize = S(11),
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(229, 228, 222),
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(application.Publisher))
        {
            details.Children.Add(new TextBlock
            {
                Text = application.Publisher,
                MaxWidth = S(AppNodeWidth - 16),
                FontSize = S(9),
                Foreground = Brush(143, 153, 165),
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (string.IsNullOrWhiteSpace(application.ExecutablePath))
        {
            details.Children.Add(new TextBlock
            {
                Text = "INSTALLED ENTRY  ·  NO DIRECT LAUNCHER",
                MaxWidth = S(AppNodeWidth - 16),
                FontSize = S(8),
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(190, 155, 105),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var labelBackground = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)),
            CornerRadius = new CornerRadius(S(4)),
            Padding = new Thickness(S(7), S(5), S(7), S(5)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = details
        };

        // Keep a stable positioning host centered under the node point, while
        // allowing the black background itself to shrink to the text's width.
        var label = new Grid
        {
            Width = S(AppNodeWidth)
        };
        label.Children.Add(labelBackground);

        // Measure the actual content-sized background. The graph's connector
        // routing uses these bounds rather than the wider invisible label host.
        labelBackground.Measure(new Windows.Foundation.Size(
            AppNodeWidth,
            double.PositiveInfinity));
        var labelSize = labelBackground.DesiredSize;
        var labelTop = centerY + S(12);
        var labelBounds = new LabelObstacle(
            centerX - labelSize.Width / 2,
            labelTop,
            centerX + labelSize.Width / 2,
            labelTop + labelSize.Height);

        ToolTipService.SetToolTip(
            labelBackground,
            application.ExecutablePath ??
                "Installed program entry. Windows did not expose a direct executable launcher.");
        Canvas.SetLeft(label, centerX - S(AppNodeWidth / 2));
        Canvas.SetTop(label, labelTop);
        GraphCanvas.Children.Add(label);

        return labelBounds;
    }

    private static List<GraphPoint> FindClearConnectorRoute(
        GraphPoint start,
        GraphPoint end,
        IReadOnlyList<LabelObstacle> labelObstacles)
    {
        const double clearance = 9;
        var route = new List<GraphPoint> { start, end };
        var maxDetours = Math.Max(12, labelObstacles.Count * 6);

        // Resolve one obstruction at a time. Rechecking the resulting segments
        // also handles a detour that approaches another label background.
        for (var detourCount = 0; detourCount < maxDetours; detourCount++)
        {
            var insertedDetour = false;

            for (var segmentIndex = 0; segmentIndex < route.Count - 1 && !insertedDetour; segmentIndex++)
            {
                var segmentStart = route[segmentIndex];
                var segmentEnd = route[segmentIndex + 1];

                foreach (var labelBounds in labelObstacles)
                {
                    var obstacle = labelBounds.Inflate(clearance);
                    if (!SegmentCrossesRectInterior(segmentStart, segmentEnd, obstacle))
                        continue;

                    if (!TryFindShortestDetour(
                        segmentStart,
                        segmentEnd,
                        obstacle,
                        out var firstWaypoint,
                        out var secondWaypoint))
                    {
                        continue;
                    }

                    route.InsertRange(segmentIndex + 1, new[]
                    {
                        firstWaypoint,
                        secondWaypoint
                    });
                    insertedDetour = true;
                    break;
                }
            }

            if (!insertedDetour)
                break;
        }

        return route;
    }

    private static bool TryFindShortestDetour(
        GraphPoint start,
        GraphPoint end,
        LabelObstacle obstacle,
        out GraphPoint firstWaypoint,
        out GraphPoint secondWaypoint)
    {
        var candidates = new[]
        {
            (First: new GraphPoint(obstacle.Left, obstacle.Top),
             Second: new GraphPoint(obstacle.Right, obstacle.Top)),
            (First: new GraphPoint(obstacle.Left, obstacle.Bottom),
             Second: new GraphPoint(obstacle.Right, obstacle.Bottom)),
            (First: new GraphPoint(obstacle.Left, obstacle.Top),
             Second: new GraphPoint(obstacle.Left, obstacle.Bottom)),
            (First: new GraphPoint(obstacle.Right, obstacle.Top),
             Second: new GraphPoint(obstacle.Right, obstacle.Bottom))
        };

        var bestLength = double.PositiveInfinity;
        firstWaypoint = default;
        secondWaypoint = default;

        foreach (var candidate in candidates)
        {
            // The chosen entry/exit legs must approach the rectangle from the
            // outside. Travelling along its expanded edge is allowed.
            if (SegmentCrossesRectInterior(start, candidate.First, obstacle) ||
                SegmentCrossesRectInterior(candidate.First, candidate.Second, obstacle) ||
                SegmentCrossesRectInterior(candidate.Second, end, obstacle))
            {
                continue;
            }

            var length =
                Distance(start, candidate.First) +
                Distance(candidate.First, candidate.Second) +
                Distance(candidate.Second, end);

            if (length >= bestLength)
                continue;

            bestLength = length;
            firstWaypoint = candidate.First;
            secondWaypoint = candidate.Second;
        }

        return !double.IsPositiveInfinity(bestLength);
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

        // A tangent touch at a corner or along an edge is not an obstruction.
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

    private static double Distance(GraphPoint first, GraphPoint second)
    {
        var deltaX = first.X - second.X;
        var deltaY = first.Y - second.Y;
        return Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
    }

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
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
