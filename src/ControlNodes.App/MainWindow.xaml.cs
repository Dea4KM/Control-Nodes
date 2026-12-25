using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace ControlNodes;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        AppWindow.GetFromWindowId(windowId).Resize(new SizeInt32(1120, 680));
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        ScanButton.Content = "SCANNING...";
        ScanStatus.Text = "Reading current system information...";

        RobloxStatus.Text = "SCANNING";
        RobloxDetails.Text = "Looking for the Roblox Player installation...";
        RobloxLocation.Text = "Location: —";

        NvidiaStatus.Text = "SCANNING";
        NvidiaDetails.Text = "Reading the installed display driver from Windows...";
        NvidiaLocation.Text = "Location: —";

        try
        {
            // Every click performs a fresh read. Nothing is loaded from or saved to disk.
            var result = await Task.Run(SystemScanner.Scan);

            ShowNode(result.Roblox, RobloxStatus, RobloxDetails, RobloxLocation);
            ShowNode(result.Nvidia, NvidiaStatus, NvidiaDetails, NvidiaLocation);

            ScanStatus.Text = $"Scan completed at {result.ScannedAt:HH:mm:ss} (local time).";
        }
        catch (Exception ex)
        {
            ScanStatus.Text = $"Scan failed: {ex.Message}";
        }
        finally
        {
            ScanButton.Content = "SCAN AGAIN";
            ScanButton.IsEnabled = true;
        }
    }

    private static void ShowNode(
        ScannedNode node,
        Microsoft.UI.Xaml.Controls.TextBlock status,
        Microsoft.UI.Xaml.Controls.TextBlock details,
        Microsoft.UI.Xaml.Controls.TextBlock location)
    {
        status.Text = node.Status;
        details.Text = node.Details;
        location.Text = $"Location: {node.Location}";
    }
}
