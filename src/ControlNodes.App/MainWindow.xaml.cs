using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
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
    private double _graphBaseSize = 900;
    private double _spread = 280;
    private double _zoom = 1.0;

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
            _graphBaseSize = Math.Max(900, 2 * (_spread + AppNodeWidth / 2 + 110));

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
            _graphBaseSize = 900;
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

        // Canvas layout size follows zoom so ScrollViewer knows the rendered extent.
        GraphCanvas.Width = _graphBaseSize * _zoom;
        GraphCanvas.Height = _graphBaseSize * _zoom;
        GraphCanvas.RenderTransformOrigin = new Windows.Foundation.Point(0, 0);
        GraphCanvas.RenderTransform = new ScaleTransform
        {
            ScaleX = _zoom,
            ScaleY = _zoom,
            CenterX = 0,
            CenterY = 0
        };

        // Child coordinates stay in graph-space; the Canvas transform scales them together.
        var centerX = _graphBaseSize / 2;
        var centerY = _graphBaseSize / 2;

        // A faint spoke only means "discovered on this system".
        // There are no relationships drawn between application nodes.
        foreach (var position in _positions)
        {
            GraphCanvas.Children.Add(new Line
            {
                X1 = centerX,
                Y1 = centerY,
                X2 = centerX + position.X,
                Y2 = centerY + position.Y,
                Stroke = new SolidColorBrush(Color.FromArgb(95, 105, 117, 132)),
                StrokeThickness = 1
            });
        }

        for (var i = 0; i < _applications.Count && i < _positions.Count; i++)
        {
            DrawApplicationNode(
                _applications[i],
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
        Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        var wheelDelta = e.GetCurrentPoint(GraphScrollViewer).Properties.MouseWheelDelta;
        if (wheelDelta == 0)
            return;

        var pointer = e.GetCurrentPoint(GraphScrollViewer).Position;

        // Preserve the graph point under the pointer while zooming.
        var graphPointX = (GraphScrollViewer.HorizontalOffset + pointer.X) / _zoom;
        var graphPointY = (GraphScrollViewer.VerticalOffset + pointer.Y) / _zoom;

        var zoomFactor = wheelDelta > 0 ? 1.12 : 1 / 1.12;
        var newZoom = Math.Clamp(_zoom * zoomFactor, 0.45, 2.4);

        if (Math.Abs(newZoom - _zoom) > 0.0001)
        {
            _zoom = newZoom;
            DrawGraph(centerView: false);

            GraphScrollViewer.UpdateLayout();

            var newHorizontalOffset = Math.Max(0, graphPointX * _zoom - pointer.X);
            var newVerticalOffset = Math.Max(0, graphPointY * _zoom - pointer.Y);
            GraphScrollViewer.ChangeView(
                newHorizontalOffset,
                newVerticalOffset,
                null,
                true);
        }

        e.Handled = true;
    }

    private void GraphScrollViewer_Loaded(object sender, RoutedEventArgs e)
    {
        CenterGraph();
    }

    private void CenterGraph()
    {
        GraphScrollViewer.UpdateLayout();

        var centerX = GraphCanvas.Width / 2;
        var centerY = GraphCanvas.Height / 2;

        var horizontalOffset = Math.Max(0, centerX - GraphScrollViewer.ViewportWidth / 2);
        var verticalOffset = Math.Max(0, centerY - GraphScrollViewer.ViewportHeight / 2);

        GraphScrollViewer.ChangeView(horizontalOffset, verticalOffset, null, true);
    }

    private void DrawSystemNode(double centerX, double centerY)
    {
        var details = new StackPanel
        {
            Spacing = 5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        details.Children.Add(new TextBlock
        {
            Text = "01  /  ROOT NODE",
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            CharacterSpacing = 120,
            Foreground = Brush(180, 161, 125),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = "SYSTEM",
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = Brush(235, 231, 221),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = Environment.MachineName,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(222, 190, 132),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = $"USER  /  {Environment.UserName}",
            FontSize = 10,
            Foreground = Brush(166, 178, 191),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var node = new Border
        {
            Width = 252,
            Height = 138,
            Background = Brush(25, 29, 36),
            BorderBrush = Brush(139, 119, 86),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(12),
            Child = details
        };

        Canvas.SetLeft(node, centerX - 126);
        Canvas.SetTop(node, centerY - 69);
        GraphCanvas.Children.Add(node);
    }

    private void DrawApplicationNode(InstalledApplication application, double centerX, double centerY)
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

        var details = new StackPanel
        {
            Spacing = 2
        };

        details.Children.Add(new TextBlock
        {
            Text = application.DisplayName,
            Width = AppNodeWidth - 16,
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
                Width = AppNodeWidth - 16,
                FontSize = 9,
                Foreground = Brush(143, 153, 165),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var label = new Border
        {
            Width = AppNodeWidth,
            Background = new SolidColorBrush(Color.FromArgb(178, 14, 18, 24)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 5, 7, 5),
            Child = details
        };

        ToolTipService.SetToolTip(label, application.ExecutablePath);
        Canvas.SetLeft(label, centerX - AppNodeWidth / 2);
        Canvas.SetTop(label, centerY + 12);
        GraphCanvas.Children.Add(label);
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
