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
    private double _graphBaseSize = 2400;
    private double _spread = 280;
    private double _zoom = 1.0;
    private bool _wheelHandlerAttached;

    public MainWindow()
    {
        InitializeComponent();

        // Layer 01 is the current Windows computer. It is not loaded from a cache.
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
            // Each click performs a new registry and file-system scan.
            _applications = await Task.Run(SystemScanner.ScanInstalledApplications);
            _positions = CreateScatterPositions(_applications.Count, out _spread);
            _graphBaseSize = Math.Max(2400, 2 * (_spread + AppNodeWidth / 2 + 110));

            DrawGraph();

            ScanStatus.Text = _applications.Count == 0
                ? "Scan complete. No runnable Control Panel applications were found."
                : $"Scan complete. Found {_applications.Count} runnable installed application(s).";

            LayerTwoLabel.Text = $"LAYER 02  ·  INSTALLED APPS  ·  {_applications.Count}";
        }
        catch (Exception ex)
        {
            _applications = Array.Empty<InstalledApplication>();
            _positions.Clear();
            _spread = 280;
            _graphBaseSize = 2400;
            DrawGraph();
            ScanStatus.Text = $"Scan failed: {ex.Message}";
            LayerTwoLabel.Text = "LAYER 02  ·  INSTALLED APPS  ·  SCAN FAILED";
        }
        finally
        {
            ScanButton.Content = "SCAN AGAIN";
            ScanButton.IsEnabled = true;
        }
    }

    private void DrawGraph(bool centerView = true)
    {
        GraphCanvas.Children.Clear();

        // The Canvas is laid out at its actual rendered size. We scale every
        // coordinate and element below instead of combining Width and RenderTransform.
        GraphCanvas.Width = _graphBaseSize * _zoom;
        GraphCanvas.Height = _graphBaseSize * _zoom;

        var centerX = (_graphBaseSize / 2) * _zoom;
        var centerY = (_graphBaseSize / 2) * _zoom;

        // A faint spoke only means "discovered on this system".
        // There are no relationships drawn between application nodes.
        foreach (var position in _positions)
        {
            GraphCanvas.Children.Add(new Line
            {
                X1 = centerX,
                Y1 = centerY,
                X2 = centerX + position.X * _zoom,
                Y2 = centerY + position.Y * _zoom,
                Stroke = new SolidColorBrush(Color.FromArgb(95, 105, 117, 132)),
                StrokeThickness = Math.Max(0.6, _zoom)
            });
        }

        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            DrawApplicationNode(
                _applications[i],
                centerX + _positions[i].X * _zoom,
                centerY + _positions[i].Y * _zoom);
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
        if (wheelDelta == 0)
            return;

        var pointer = point.Position;

        // Convert the mouse position to unscaled graph coordinates first.
        var graphPointX = (GraphScrollViewer.HorizontalOffset + pointer.X) / _zoom;
        var graphPointY = (GraphScrollViewer.VerticalOffset + pointer.Y) / _zoom;

        // Smooth, bounded wheel steps. One notch changes the scale by about 10%.
        var zoomFactor = Math.Pow(1.10, wheelDelta / 120.0);
        var newZoom = Math.Clamp(_zoom * zoomFactor, 0.5, 2.2);

        if (Math.Abs(newZoom - _zoom) > 0.0001)
        {
            _zoom = newZoom;
            DrawGraph(centerView: false);

            // The Canvas dimensions now match the scaled drawing, so ScrollViewer
            // has a single, consistent extent to calculate offsets against.
            GraphScrollViewer.UpdateLayout();

            var requestedHorizontal = graphPointX * _zoom - pointer.X;
            var requestedVertical = graphPointY * _zoom - pointer.Y;

            var horizontal = Math.Clamp(requestedHorizontal, 0, GraphScrollViewer.ScrollableWidth);
            var vertical = Math.Clamp(requestedVertical, 0, GraphScrollViewer.ScrollableHeight);

            GraphScrollViewer.ChangeView(horizontal, vertical, null, true);
        }

        e.Handled = true;
    }

    private void GraphScrollViewer_Loaded(object sender, RoutedEventArgs e)
    {
        // Handle the wheel on the Canvas, before it bubbles to ScrollViewer's
        // built-in wheel-scroll behavior. Include already-handled pointer events.
        if (!_wheelHandlerAttached)
        {
            GraphCanvas.AddHandler(
                UIElement.PointerWheelChangedEvent,
                new PointerEventHandler(GraphScrollViewer_PointerWheelChanged),
                true);
            _wheelHandlerAttached = true;
        }

        CenterGraph();
    }

    private void CenterGraph()
    {
        GraphScrollViewer.UpdateLayout();

        var centerX = GraphCanvas.Width / 2;
        var centerY = GraphCanvas.Height / 2;

        var horizontalOffset = Math.Clamp(
            centerX - GraphScrollViewer.ViewportWidth / 2,
            0,
            GraphScrollViewer.ScrollableWidth);
        var verticalOffset = Math.Clamp(
            centerY - GraphScrollViewer.ViewportHeight / 2,
            0,
            GraphScrollViewer.ScrollableHeight);

        GraphScrollViewer.ChangeView(horizontalOffset, verticalOffset, null, true);
    }

    private void DrawSystemNode(double centerX, double centerY)
    {
        double S(double value) => value * _zoom;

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
            Background = Brush(25, 29, 36),
            BorderBrush = Brush(139, 119, 86),
            BorderThickness = new Thickness(S(1.5)),
            CornerRadius = new CornerRadius(S(12)),
            Child = details
        };

        Canvas.SetLeft(node, centerX - S(126));
        Canvas.SetTop(node, centerY - S(69));
        GraphCanvas.Children.Add(node);
    }

    private void DrawApplicationNode(InstalledApplication application, double centerX, double centerY)
    {
        double S(double value) => value * _zoom;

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
            Width = S(AppNodeWidth - 16),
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
                Width = S(AppNodeWidth - 16),
                FontSize = S(9),
                Foreground = Brush(143, 153, 165),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var label = new Border
        {
            Width = S(AppNodeWidth),
            Background = new SolidColorBrush(Color.FromArgb(178, 14, 18, 24)),
            CornerRadius = new CornerRadius(S(4)),
            Padding = new Thickness(S(7), S(5), S(7), S(5)),
            Child = details
        };

        ToolTipService.SetToolTip(label, application.ExecutablePath);
        Canvas.SetLeft(label, centerX - S(AppNodeWidth / 2));
        Canvas.SetTop(label, centerY + S(12));
        GraphCanvas.Children.Add(label);
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
