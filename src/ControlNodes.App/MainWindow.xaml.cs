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
    private const double AppNodeWidth = 188;
    private const double AppNodeHeight = 38;

    private readonly Random _layoutRandom = new();

    private IReadOnlyList<InstalledApplication> _applications =
        Array.Empty<InstalledApplication>();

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

            DrawGraph();

            ScanStatus.Text = _applications.Count == 0
                ? "Scan complete. No runnable Control Panel applications were found."
                : $"Scan complete. Found {_applications.Count} runnable installed application(s).";

            LayerTwoLabel.Text = $"LAYER 02  ·  INSTALLED APPS  ·  {_applications.Count}";
        }
        catch (Exception ex)
        {
            _applications = Array.Empty<InstalledApplication>();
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

    private void DrawGraph()
    {
        GraphCanvas.Children.Clear();

        var count = _applications.Count;
        var positions = CreateScatterPositions(count, out var spread);

        var canvasSize = Math.Max(900, 2 * (spread + AppNodeWidth + 90));
        GraphCanvas.Width = canvasSize;
        GraphCanvas.Height = canvasSize;

        var centerX = canvasSize / 2;
        var centerY = canvasSize / 2;

        // Each faint spoke means "this app is installed on this system".
        // There are deliberately no app-to-app connections or enclosing orbit.
        foreach (var position in positions)
        {
            GraphCanvas.Children.Add(new Line
            {
                X1 = centerX,
                Y1 = centerY,
                X2 = centerX + position.X,
                Y2 = centerY + position.Y,
                Stroke = new SolidColorBrush(Color.FromArgb(72, 71, 133, 163)),
                StrokeThickness = 1
            });
        }

        for (var i = 0; i < count; i++)
        {
            DrawApplicationNode(
                _applications[i],
                centerX + positions[i].X,
                centerY + positions[i].Y);
        }

        DrawSystemNode(centerX, centerY);
        AppCountText.Text = $"{count} APPS";

        CenterGraph();
    }

    private List<ScatterPosition> CreateScatterPositions(int count, out double spread)
    {
        var positions = new List<ScatterPosition>(count);

        // A loose cloud of points, not a circle, ring, grid, or fixed orbit.
        spread = Math.Max(280, 170 + Math.Sqrt(Math.Max(1, count)) * 47);

        for (var i = 0; i < count; i++)
        {
            var placed = false;

            while (!placed)
            {
                var attempts = Math.Max(500, count * 30);

                for (var attempt = 0; attempt < attempts; attempt++)
                {
                    var x = (_layoutRandom.NextDouble() * 2 - 1) * spread;
                    var y = (_layoutRandom.NextDouble() * 2 - 1) * spread;

                    // Leave a clear pocket around the central System node.
                    if (Math.Abs(x) < 165 && Math.Abs(y) < 105)
                        continue;

                    // Keep labels/nodes separated so the random cloud remains readable.
                    var overlaps = positions.Any(existing =>
                        Math.Abs(x - existing.X) < AppNodeWidth + 16 &&
                        Math.Abs(y - existing.Y) < AppNodeHeight + 14);

                    if (overlaps)
                        continue;

                    positions.Add(new ScatterPosition(x, y));
                    placed = true;
                    break;
                }

                // Increase the cloud only if there isn't room for another readable node.
                if (!placed)
                    spread += 55;
            }
        }

        return positions;
    }

    private readonly record struct ScatterPosition(double X, double Y);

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
            Text = "LAYER 01  /  ROOT",
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            CharacterSpacing = 110,
            Foreground = Brush(143, 190, 224),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = "SYSTEM",
            FontSize = 23,
            FontWeight = FontWeights.Bold,
            Foreground = Brush(237, 245, 255),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        details.Children.Add(new TextBlock
        {
            Text = Environment.MachineName,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(185, 243, 107),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var node = new Border
        {
            Width = 220,
            Height = 116,
            Background = Brush(17, 35, 54),
            BorderBrush = Brush(75, 151, 196),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(16),
            Child = details
        };

        Canvas.SetLeft(node, centerX - 110);
        Canvas.SetTop(node, centerY - 58);
        GraphCanvas.Children.Add(node);
    }

    private void DrawApplicationNode(InstalledApplication application, double centerX, double centerY)
    {
        // Small luminous point plus a floating label: more like a star map than a card grid.
        var halo = new Ellipse
        {
            Width = 25,
            Height = 25,
            Fill = new SolidColorBrush(Color.FromArgb(24, 103, 194, 255)),
            Stroke = new SolidColorBrush(Color.FromArgb(90, 103, 194, 255)),
            StrokeThickness = 1
        };
        Canvas.SetLeft(halo, centerX - 12.5);
        Canvas.SetTop(halo, centerY - 12.5);
        GraphCanvas.Children.Add(halo);

        var star = new Ellipse
        {
            Width = 9,
            Height = 9,
            Fill = Brush(165, 218, 255),
            Stroke = Brush(225, 243, 255),
            StrokeThickness = 1
        };
        Canvas.SetLeft(star, centerX - 4.5);
        Canvas.SetTop(star, centerY - 4.5);
        GraphCanvas.Children.Add(star);

        var details = new StackPanel
        {
            Spacing = 1
        };

        details.Children.Add(new TextBlock
        {
            Text = application.DisplayName,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(232, 241, 252),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        });

        details.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(application.Publisher)
                ? "INSTALLED APP"
                : application.Publisher,
            FontSize = 9,
            Foreground = Brush(132, 157, 181),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        });

        var label = new Border
        {
            Width = 164,
            Height = AppNodeHeight,
            Background = new SolidColorBrush(Color.FromArgb(145, 8, 17, 29)),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 2, 5, 2),
            Child = details
        };

        ToolTipService.SetToolTip(label, application.ExecutablePath);
        Canvas.SetLeft(label, centerX + 16);
        Canvas.SetTop(label, centerY - AppNodeHeight / 2);
        GraphCanvas.Children.Add(label);
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
