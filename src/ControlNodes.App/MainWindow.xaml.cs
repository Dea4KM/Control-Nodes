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
    private const double AppNodeWidth = 176;
    private const double AppNodeHeight = 66;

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
        var radius = count == 0
            ? 230
            : Math.Max(250, count * (AppNodeWidth + 28) / (2 * Math.PI));

        var canvasSize = Math.Max(900, 2 * (radius + AppNodeWidth / 2 + 110));
        GraphCanvas.Width = canvasSize;
        GraphCanvas.Height = canvasSize;

        var centerX = canvasSize / 2;
        var centerY = canvasSize / 2;

        // Layer 02 orbit. Every app is connected to the single Layer 01 system node.
        if (count > 0)
        {
            var orbit = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Stroke = new SolidColorBrush(Color.FromArgb(55, 95, 155, 181)),
                StrokeThickness = 1
            };
            Canvas.SetLeft(orbit, centerX - radius);
            Canvas.SetTop(orbit, centerY - radius);
            GraphCanvas.Children.Add(orbit);

            for (var i = 0; i < count; i++)
            {
                var angle = -Math.PI / 2 + 2 * Math.PI * i / count;
                var x = centerX + Math.Cos(angle) * radius;
                var y = centerY + Math.Sin(angle) * radius;

                GraphCanvas.Children.Add(new Line
                {
                    X1 = centerX,
                    Y1 = centerY,
                    X2 = x,
                    Y2 = y,
                    Stroke = new SolidColorBrush(Color.FromArgb(145, 71, 133, 163)),
                    StrokeThickness = 1.3
                });
            }

            for (var i = 0; i < count; i++)
            {
                var angle = -Math.PI / 2 + 2 * Math.PI * i / count;
                var x = centerX + Math.Cos(angle) * radius;
                var y = centerY + Math.Sin(angle) * radius;
                DrawApplicationNode(_applications[i], x, y);
            }
        }

        DrawSystemNode(centerX, centerY);
        AppCountText.Text = $"{count} APPS";

        CenterGraph();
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
        var details = new StackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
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
                ? "INSTALLED APPLICATION"
                : application.Publisher,
            FontSize = 9,
            Foreground = Brush(132, 157, 181),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        });

        var node = new Border
        {
            Width = AppNodeWidth,
            Height = AppNodeHeight,
            Padding = new Thickness(12, 8, 12, 8),
            Background = Brush(15, 30, 45),
            BorderBrush = Brush(48, 91, 124),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = details
        };

        ToolTipService.SetToolTip(node, application.ExecutablePath);
        Canvas.SetLeft(node, centerX - AppNodeWidth / 2);
        Canvas.SetTop(node, centerY - AppNodeHeight / 2);
        GraphCanvas.Children.Add(node);
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }
}
