using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ControlNodes;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void NavItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string section)
        {
            return;
        }

        PageTitle.Text = section;

        PageSubtitle.Text = section switch
        {
            "Overview" => "A clearer picture of the software and components on this machine.",
            "Applications" => "Application inventory is a planned view in this concept build.",
            "Relationships" => "Explore how applications and components could connect.",
            "Activity" => "A timeline for observed changes and system events.",
            _ => "Control Nodes visual concept."
        };

        StatusText.Text = $"Preview section selected · {section}";
    }

    private void RefreshPreview_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = $"Preview refreshed · {DateTime.Now:HH:mm:ss}";
    }
}
