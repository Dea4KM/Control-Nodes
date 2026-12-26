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

        // Measure the actual labels before choosing display positions. Stored
        // positions remain the source of truth unless a connector is obstructed.
        var labelBackgrounds = _applications
            .Select(CreateApplicationLabel)
            .ToList();
        var labelSizes = labelBackgrounds
            .Select(label => label.DesiredSize)
            .ToList();
        var displayPositions = ResolveConnectorSafePositions(_positions, labelSizes);

        // Connectors remain straight. If a label blocks one, the conflicting
        // node gets a nearby display-only position; its saved position is untouched.
        for (var i = 0; i < displayPositions.Count; i++)
        {
            var connector = new Line
            {
                X1 = centerX,
                Y1 = centerY,
                X2 = centerX + displayPositions[i].X,
                Y2 = centerY + displayPositions[i].Y,
                Stroke = new SolidColorBrush(Color.FromArgb(95, 105, 117, 132)),
                StrokeThickness = 1
            };
            GraphCanvas.Children.Add(connector);
        }

        for (var i = 0; i < _applications.Count && i < displayPositions.Count; i++)
        {
            DrawApplicationNode(
                labelBackgrounds[i],
                centerX + displayPositions[i].X,
                centerY + displayPositions[i].Y);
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
            FontSize = 11,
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
                FontSize = 9,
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
                FontSize = 8,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(190, 155, 105),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var labelBackground = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 5, 7, 5),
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
            Width = 24,
            Height = 24,
            Fill = new SolidColorBrush(Color.FromArgb(20, 214, 183, 122)),
            Stroke = new SolidColorBrush(Color.FromArgb(95, 214, 183, 122)),
            StrokeThickness = 1
        };
        Canvas.SetLeft(halo, centerX - 12);
        Canvas.SetTop(halo, centerY - 12);
        GraphCanvas.Children.Add(halo);

        var star = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Brush(224, 192, 137),
            Stroke = Brush(244, 227, 194),
            StrokeThickness = 1
        };
        Canvas.SetLeft(star, centerX - 4);
        Canvas.SetTop(star, centerY - 4);
        GraphCanvas.Children.Add(star);

        // The invisible host keeps every label centered on its node point;
        // the black Border itself retains its measured, content-sized width.
        var label = new Grid
        {
            Width = AppNodeWidth
        };
        label.Children.Add(labelBackground);
        Canvas.SetLeft(label, centerX - AppNodeWidth / 2);
        Canvas.SetTop(label, centerY + 12);
        GraphCanvas.Children.Add(label);
    }

    private List<ScatterPosition> ResolveConnectorSafePositions(
        IReadOnlyList<ScatterPosition> storedPositions,
        IReadOnlyList<Windows.Foundation.Size> labelSizes)
    {
        var displayPositions = storedPositions.ToList();
        if (displayPositions.Count < 2 || labelSizes.Count != displayPositions.Count)
            return displayPositions;

        // Search only when an actual connector intersects a different node's label.
        // Adjustments affect this draw only; _positions and _layoutHistory are never changed.
        const double gridStep = 24;
        const int searchSteps = 15;
        const int maxPasses = 3;

        var offsets = new List<(double X, double Y, double DistanceSquared)>();
        for (var xStep = -searchSteps; xStep <= searchSteps; xStep++)
        {
            for (var yStep = -searchSteps; yStep <= searchSteps; yStep++)
            {
                if (xStep == 0 && yStep == 0)
                    continue;

                var offsetX = xStep * gridStep;
                var offsetY = yStep * gridStep;
                var distanceSquared = offsetX * offsetX + offsetY * offsetY;

                offsets.Add((offsetX, offsetY, distanceSquared));
            }
        }

        // Sorting offsets means the first equally good solution is always the
        // nearest one to the saved location.
        offsets.Sort((left, right) => left.DistanceSquared.CompareTo(right.DistanceSquared));

        for (var pass = 0; pass < maxPasses; pass++)
        {
            var changedThisPass = false;

            for (var labelIndex = 0; labelIndex < displayPositions.Count; labelIndex++)
            {
                var currentLabelConflicts = CountLabelConnectorIntersections(
                    labelIndex,
                    displayPositions,
                    labelSizes);

                if (currentLabelConflicts == 0)
                    continue;

                var bestTotalConflicts = CountAllLabelConnectorIntersections(
                    displayPositions,
                    labelSizes);
                var bestLabelConflicts = currentLabelConflicts;
                var bestPosition = displayPositions[labelIndex];
                var otherPositions = displayPositions
                    .Where((_, index) => index != labelIndex)
                    .ToList();

                foreach (var offset in offsets)
                {
                    var candidate = new ScatterPosition(
                        displayPositions[labelIndex].X + offset.X,
                        displayPositions[labelIndex].Y + offset.Y);

                    if (!IsPositionAvailable(candidate, otherPositions) ||
                        !IsInsideGraphBounds(candidate, labelSizes[labelIndex]))
                    {
                        continue;
                    }

                    var candidatePositions = displayPositions.ToList();
                    candidatePositions[labelIndex] = candidate;

                    var totalConflicts = CountAllLabelConnectorIntersections(
                        candidatePositions,
                        labelSizes);
                    var labelConflicts = CountLabelConnectorIntersections(
                        labelIndex,
                        candidatePositions,
                        labelSizes);

                    // Prefer fewer collisions globally. If the total is tied,
                    // prefer reducing collisions against this node's own label.
                    if (totalConflicts < bestTotalConflicts ||
                        (totalConflicts == bestTotalConflicts &&
                         labelConflicts < bestLabelConflicts))
                    {
                        bestTotalConflicts = totalConflicts;
                        bestLabelConflicts = labelConflicts;
                        bestPosition = candidate;

                        // Offsets are nearest-first, so zero conflicts is optimal.
                        if (totalConflicts == 0)
                            break;
                    }
                }

                if (bestPosition != displayPositions[labelIndex])
                {
                    displayPositions[labelIndex] = bestPosition;
                    changedThisPass = true;
                }
            }

            if (!changedThisPass ||
                CountAllLabelConnectorIntersections(displayPositions, labelSizes) == 0)
            {
                break;
            }
        }

        return displayPositions;
    }

    private bool IsInsideGraphBounds(
        ScatterPosition position,
        Windows.Foundation.Size labelSize)
    {
        const double edgeMargin = 24;
        var center = _graphBaseSize / 2;
        var labelLeft = center + position.X - labelSize.Width / 2;
        var labelTop = center + position.Y + 12;

        return center + position.X - 12 >= edgeMargin &&
               center + position.X + 12 <= _graphBaseSize - edgeMargin &&
               labelLeft >= edgeMargin &&
               labelLeft + labelSize.Width <= _graphBaseSize - edgeMargin &&
               labelTop >= edgeMargin &&
               labelTop + labelSize.Height <= _graphBaseSize - edgeMargin;
    }

    private int CountAllLabelConnectorIntersections(
        IReadOnlyList<ScatterPosition> positions,
        IReadOnlyList<Windows.Foundation.Size> labelSizes)
    {
        var conflicts = 0;
        for (var labelIndex = 0; labelIndex < positions.Count; labelIndex++)
        {
            conflicts += CountLabelConnectorIntersections(labelIndex, positions, labelSizes);
        }

        return conflicts;
    }

    private int CountLabelConnectorIntersections(
        int labelIndex,
        IReadOnlyList<ScatterPosition> positions,
        IReadOnlyList<Windows.Foundation.Size> labelSizes)
    {
        const double clearance = 8;
        var center = _graphBaseSize / 2;
        var labelPosition = positions[labelIndex];
        var labelSize = labelSizes[labelIndex];
        var labelTop = center + labelPosition.Y + 12;
        var labelBounds = new LabelObstacle(
            center + labelPosition.X - labelSize.Width / 2,
            labelTop,
            center + labelPosition.X + labelSize.Width / 2,
            labelTop + labelSize.Height).Inflate(clearance);

        var root = new GraphPoint(center, center);
        var conflicts = 0;

        for (var connectorIndex = 0; connectorIndex < positions.Count; connectorIndex++)
        {
            // A node's own connector terminates at its point above its own label.
            if (connectorIndex == labelIndex)
                continue;

            var endpoint = new GraphPoint(
                center + positions[connectorIndex].X,
                center + positions[connectorIndex].Y);

            if (SegmentCrossesRectInterior(root, endpoint, labelBounds))
                conflicts++;
        }

        return conflicts;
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
