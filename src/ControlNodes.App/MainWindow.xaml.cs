using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace ControlNodes;

public sealed partial class MainWindow : Window
{
    private readonly List<AppEntry> _apps = new();
    private readonly List<GraphNode> _nodes = new();
    private readonly List<GraphLink> _links = new();
    private readonly List<ActivityEntry> _activity = new();
    private readonly Dictionary<string, Button> _navButtons = new();
    private readonly Dictionary<string, Border> _graphCards = new();
    private readonly List<(GraphLink Link, Line Shape)> _graphLines = new();

    private ContentControl? _pageHost;
    private TextBlock? _statusText;
    private TextBox? _globalSearch;
    private StackPanel? _appListHost;
    private StackPanel? _appInspectorHost;
    private TextBlock? _appCountText;
    private TextBlock? _activityCountText;
    private StackPanel? _activityHost;
    private ComboBox? _activityFilter;
    private Canvas? _graphCanvas;
    private StackPanel? _graphInspectorHost;
    private ScrollViewer? _graphScrollViewer;
    private ComboBox? _graphFilter;
    private Slider? _graphZoomSlider;
    private TextBlock? _graphZoomText;

    private string _currentPage = "Overview";
    private string _appQuery = "";
    private string _selectedAppId = "discord";
    private string _selectedGraphNodeId = "vcredist";
    private string _activityQuery = "All events";
    private string _graphFilterValue = "All relationships";
    private double _graphZoom = 1.0;
    private Border? _draggedCard;
    private GraphNode? _draggedNode;
    private Point _dragStartPoint;
    private double _dragStartLeft;
    private double _dragStartTop;
    private bool _dragMoved;
    private int _simulatedInstallCount;
    private int _sampleScanCount;

    public MainWindow()
    {
        InitializeComponent();
        SeedSampleData();
        BuildShell();
        Navigate("Overview");
    }

    private void SeedSampleData()
    {
        _apps.AddRange(new[]
        {
            new AppEntry("discord", "Discord", "Application", "Discord Inc.", "1.0.9187",
                @"C:\Users\Demo\AppData\Local\Discord", "Desktop communication client. Example inventory record.", "DC", "#C7A7FF"),
            new AppEntry("steam", "Steam", "Application", "Valve Corporation", "2.10.91",
                @"C:\Program Files (x86)\Steam", "Game library and desktop client. Example inventory record.", "ST", "#8AB9E8"),
            new AppEntry("obs", "OBS Studio", "Application", "OBS Project", "31.0.3",
                @"C:\Program Files\obs-studio", "Streaming and recording software. Example inventory record.", "OB", "#A99AFB"),
            new AppEntry("blender", "Blender", "Application", "Blender Foundation", "4.3.2",
                @"C:\Program Files\Blender Foundation\Blender 4.3", "3D creation suite. Example inventory record.", "BL", "#E5A66F"),
            new AppEntry("vscode", "Visual Studio Code", "Application", "Microsoft Corporation", "1.96.4",
                @"C:\Users\Demo\AppData\Local\Programs\Microsoft VS Code", "Code editor. Example inventory record.", "VS", "#62B6E9"),
            new AppEntry("vcredist", "Microsoft Visual C++ Runtime", "Runtime", "Microsoft Corporation", "14.42",
                @"C:\Windows\System32", "Shared C/C++ runtime component. Example inventory record.", "VC", "#88D6C8"),
            new AppEntry("webview", "Microsoft Edge WebView2", "Runtime", "Microsoft Corporation", "131.0",
                @"C:\Program Files (x86)\Microsoft\EdgeWebView", "Embedded web runtime. Example inventory record.", "WV", "#77CDBB"),
            new AppEntry("nvidia", "NVIDIA Display Driver", "Driver", "NVIDIA Corporation", "566.36",
                @"C:\Windows\System32\DriverStore", "Display driver package. Example inventory record.", "NV", "#9ACB78"),
            new AppEntry("audio", "Windows Audio Service", "Service", "Microsoft Corporation", "10.0",
                @"C:\Windows\System32\svchost.exe", "Windows audio service. Example inventory record.", "AU", "#D5B57C")
        });

        _nodes.AddRange(new[]
        {
            new GraphNode("discord", "Discord", "Application", "Chat and community client", 52, 65, "#C7A7FF"),
            new GraphNode("steam", "Steam", "Application", "Game library and launcher", 52, 285, "#8AB9E8"),
            new GraphNode("obs", "OBS Studio", "Application", "Recording and streaming", 52, 505, "#A99AFB"),
            new GraphNode("webview", "WebView2 Runtime", "Runtime", "Embedded web platform", 405, 65, "#88D6C8"),
            new GraphNode("vcredist", "VC++ Runtime", "Runtime", "Shared C/C++ libraries", 405, 285, "#88D6C8"),
            new GraphNode("nvidia", "NVIDIA Driver", "Driver", "Graphics device software", 405, 505, "#9ACB78"),
            new GraphNode("update", "Update Agent", "Service", "Background update service", 765, 175, "#E5B77C"),
            new GraphNode("audio", "Windows Audio", "Service", "Audio endpoint service", 765, 425, "#E5B77C"),
            new GraphNode("blender", "Blender", "Application", "3D creation suite", 765, 20, "#E5A66F"),
            new GraphNode("vscode", "Visual Studio Code", "Application", "Code editor", 765, 625, "#62B6E9")
        });

        _links.AddRange(new[]
        {
            new GraphLink("discord", "webview", "Runtime dependency"),
            new GraphLink("discord", "vcredist", "Runtime dependency"),
            new GraphLink("steam", "vcredist", "Runtime dependency"),
            new GraphLink("steam", "nvidia", "Graphics stack"),
            new GraphLink("obs", "vcredist", "Runtime dependency"),
            new GraphLink("obs", "nvidia", "Graphics stack"),
            new GraphLink("obs", "audio", "System service"),
            new GraphLink("blender", "nvidia", "Graphics stack"),
            new GraphLink("vscode", "webview", "Embedded runtime"),
            new GraphLink("discord", "update", "Update channel")
        });

        var now = DateTime.Now;
        _activity.AddRange(new[]
        {
            new ActivityEntry(now.AddMinutes(-8), "Inventory", "Sample inventory prepared", "The demo dataset is loaded. No files on this PC were scanned."),
            new ActivityEntry(now.AddMinutes(-24), "Component", "Shared runtime linked", "An illustrative relationship was added between Steam and the VC++ runtime."),
            new ActivityEntry(now.AddHours(-1), "Install", "Discord detected", "Fictional example event used to populate the interface."),
            new ActivityEntry(now.AddHours(-3), "Driver", "Graphics driver record updated", "Sample NVIDIA driver metadata. Not read from this machine.")
        });
    }

    private void BuildShell()
    {
        RootGrid.Children.Clear();

        var shell = new Grid();
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        RootGrid.Children.Add(shell);

        var rail = new Border
        {
            Background = Brush("#0E1519"),
            BorderBrush = Brush("#202D31"),
            BorderThickness = new Thickness(0, 0, 1, 0)
        };
        Grid.SetColumn(rail, 0);
        shell.Children.Add(rail);

        var railGrid = new Grid { Margin = new Thickness(20, 24, 18, 18) };
        railGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        railGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        railGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        railGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        railGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rail.Child = railGrid;

        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11 };
        var mark = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(12),
            Background = Brush("#C7F36B"),
            Child = new TextBlock
            {
                Text = "⌘",
                FontSize = 23,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = Brush("#152018"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        brand.Children.Add(mark);
        var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        brandText.Children.Add(Label("CONTROL NODES", 12, "#EAF0EA", true));
        brandText.Children.Add(Label("SYSTEM ATLAS", 9, "#82918F"));
        brand.Children.Add(brandText);
        railGrid.Children.Add(brand);

        var nav = new StackPanel { Spacing = 7 };
        Grid.SetRow(nav, 2);
        railGrid.Children.Add(nav);
        nav.Children.Add(Label("WORKSPACE", 9, "#647471", true, 9));
        AddNav(nav, "Overview", "◫");
        AddNav(nav, "Applications", "▦");
        AddNav(nav, "Relationships", "⌘");
        AddNav(nav, "Activity", "◷");

        var notice = new StackPanel { Spacing = 7 };
        notice.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Children =
            {
                new Ellipse { Width = 6, Height = 6, Fill = Brush("#C7F36B"), VerticalAlignment = VerticalAlignment.Center },
                Label("SANDBOX MODE", 9, "#C7F36B", true)
            }
        });
        notice.Children.Add(Label("All records are fictional demo data. Nothing is being scanned or monitored.", 10, "#91A09D"));
        var noticePanel = Panel(notice, 12, "#151F22", "#263632", 12);
        Grid.SetRow(noticePanel, 4);
        railGrid.Children.Add(noticePanel);

        var workspace = new Grid();
        workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(76) });
        workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(workspace, 1);
        shell.Children.Add(workspace);

        var header = new Grid { Margin = new Thickness(32, 0, 32, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headerInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        headerInfo.Children.Add(Label("CONTROL NODES  /  LOCAL WORKSPACE", 9, "#71817F"));
        _statusText = Label("Interactive sandbox · sample dataset", 11, "#A1AEAA");
        headerInfo.Children.Add(_statusText);
        header.Children.Add(headerInfo);

        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _globalSearch = new TextBox
        {
            Width = 260,
            Height = 36,
            PlaceholderText = "Search apps…  Ctrl+K",
            Background = Brush("#121B20"),
            Foreground = Brush("#EAF0EA"),
            BorderBrush = Brush("#2B3B40"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 5, 10, 5),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _globalSearch.KeyDown += GlobalSearch_KeyDown;
        _globalSearch.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                _globalSearch.Text = "";
                _appQuery = "";
                e.Handled = true;
            }
        };

        var focusSearchShortcut = new KeyboardAccelerator
        {
            Key = VirtualKey.K,
            Modifiers = VirtualKeyModifiers.Control
        };
        focusSearchShortcut.Invoked += (_, e) =>
        {
            _globalSearch.Focus(FocusState.Programmatic);
            _globalSearch.SelectAll();
            e.Handled = true;
        };
        RootGrid.KeyboardAccelerators.Add(focusSearchShortcut);

        searchRow.Children.Add(_globalSearch);
        searchRow.Children.Add(ActionButton("Demo event", AddSampleEvent, false));
        Grid.SetColumn(searchRow, 1);
        header.Children.Add(searchRow);
        Grid.SetRow(header, 0);
        workspace.Children.Add(header);

        var pageFrame = new Grid { Margin = new Thickness(32, 10, 32, 28) };
        _pageHost = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        pageFrame.Children.Add(_pageHost);
        Grid.SetRow(pageFrame, 1);
        workspace.Children.Add(pageFrame);
    }

    private void AddNav(Panel host, string name, string glyph)
    {
        var content = new Grid { ColumnSpacing = 12 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(Label(glyph, 16, "#9BAAA4"));
        var nameText = Label(name, 12, "#91A09D", true);
        Grid.SetColumn(nameText, 1);
        content.Children.Add(nameText);

        var button = new Button
        {
            Tag = name,
            Content = content,
            Background = Brush("#0E1519"),
            Foreground = Brush("#91A09D"),
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(11, 10, 11, 10)
        };
        button.Click += (_, _) => Navigate(name);
        _navButtons[name] = button;
        host.Children.Add(button);
    }

    private void Navigate(string page)
    {
        _currentPage = page;
        foreach (var pair in _navButtons)
        {
            var active = pair.Key == page;
            pair.Value.Background = Brush(active ? "#1B2925" : "#0E1519");
            pair.Value.Foreground = Brush(active ? "#EAF0EA" : "#91A09D");
        }

        if (_pageHost != null)
        {
            _pageHost.Content = page switch
            {
                "Overview" => BuildOverviewPage(),
                "Applications" => BuildApplicationsPage(),
                "Relationships" => BuildRelationshipsPage(),
                "Activity" => BuildActivityPage(),
                _ => BuildOverviewPage()
            };
        }

        SetStatus("Preview section opened · " + page);
    }

    private static string PageDescription(string page) => page switch
    {
        "Overview" => "A live-feeling workspace built from a safe, fictional dataset.",
        "Applications" => "Search, filter and inspect the example software inventory.",
        "Relationships" => "Select and move nodes to explore the example component graph.",
        "Activity" => "Filter the sample timeline and add events to the sandbox.",
        _ => "Control Nodes interactive sandbox."
    };

    private void GlobalSearch_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        _appQuery = _globalSearch?.Text ?? "";
        Navigate("Applications");
        e.Handled = true;
    }

    private UIElement BuildOverviewPage()
    {
        var page = NewPage();
        page.Children.Add(PageHeading("A map of the moving parts.", "A small interactive concept for understanding software, shared components and change."));

        var metrics = new Grid { ColumnSpacing = 12 };
        for (var i = 0; i < 3; i++)
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metrics.Children.Add(MetricCard("APPLICATION RECORDS", _apps.Count.ToString(CultureInfo.InvariantCulture), "Example entries in this session", "#C7F36B", 0));
        metrics.Children.Add(MetricCard("GRAPH NODES", _nodes.Count.ToString(CultureInfo.InvariantCulture), "Applications and shared components", "#88D6C8", 1));
        metrics.Children.Add(MetricCard("ACTIVITY EVENTS", _activity.Count.ToString("00", CultureInfo.InvariantCulture), "Events in the sample timeline", "#A99AFB", 2));
        page.Children.Add(metrics);

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        actionRow.Children.Add(ActionButton("＋  Simulate an install", SimulateInstall, true));
        actionRow.Children.Add(ActionButton("↻  Run sample scan", RunSampleScan, false));
        actionRow.Children.Add(ActionButton("Open relationship map  →", () => Navigate("Relationships"), false));
        page.Children.Add(actionRow);

        var lower = new Grid { ColumnSpacing = 14 };
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var mapPreview = new StackPanel { Spacing = 13 };
        mapPreview.Children.Add(Label("RELATIONSHIP EXPLORER", 9, "#A0B0AA", true));
        mapPreview.Children.Add(Label("A system is more than a list of programs.", 17, "#E4ECE4", true));
        mapPreview.Children.Add(Label("Applications connect to runtimes, drivers and services. The graph is the place to inspect those connections.", 11, "#91A09D"));
        var miniNodes = new Grid { ColumnSpacing = 7, RowSpacing = 7 };
        miniNodes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        miniNodes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        miniNodes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        miniNodes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        miniNodes.Children.Add(MiniNode("Discord", "#C7A7FF"));
        var second = MiniNode("Steam", "#8AB9E8"); Grid.SetColumn(second, 1); miniNodes.Children.Add(second);
        var third = MiniNode("VC++ Runtime", "#88D6C8"); Grid.SetRow(third, 1); miniNodes.Children.Add(third);
        var fourth = MiniNode("NVIDIA Driver", "#9ACB78"); Grid.SetRow(fourth, 1); Grid.SetColumn(fourth, 1); miniNodes.Children.Add(fourth);
        mapPreview.Children.Add(miniNodes);
        mapPreview.Children.Add(ActionButton("Explore relationships", () => Navigate("Relationships"), false));

        var activityPreview = new StackPanel { Spacing = 10 };
        activityPreview.Children.Add(Label("RECENT ACTIVITY", 9, "#A0B0AA", true));
        foreach (var item in _activity.OrderByDescending(x => x.Time).Take(4))
            activityPreview.Children.Add(ActivityRow(item));
        activityPreview.Children.Add(ActionButton("View activity history", () => Navigate("Activity"), false));

        lower.Children.Add(Panel(mapPreview, 18, "#11191D", "#243238", 16));
        var activityPanel = Panel(activityPreview, 18, "#11191D", "#243238", 16);
        Grid.SetColumn(activityPanel, 1);
        lower.Children.Add(activityPanel);
        page.Children.Add(lower);

        page.Children.Add(Label("SANDBOX NOTE  ·  ALL COUNTS, PATHS AND RELATIONSHIPS ARE ILLUSTRATIVE. NO LIVE SYSTEM DATA IS READ.", 9, "#64736E"));
        return ScrollPage(page);
    }

    private UIElement BuildApplicationsPage()
    {
        var page = NewPage();
        page.Children.Add(PageHeading("Application inventory", "A searchable example catalogue. Select an entry to inspect its metadata."));

        var controls = new Grid { ColumnSpacing = 10 };
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var search = new TextBox
        {
            PlaceholderText = "Filter by name, publisher or location…",
            Text = _appQuery,
            Height = 38,
            Background = Brush("#121B20"),
            Foreground = Brush("#EAF0EA"),
            BorderBrush = Brush("#2B3B40"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 5, 10, 5),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        search.TextChanged += (_, _) =>
        {
            _appQuery = search.Text;
            RefreshAppList();
        };
        controls.Children.Add(search);

        var category = new ComboBox
        {
            Width = 170,
            Height = 38,
            Background = Brush("#172126"),
            Foreground = Brush("#EAF0EA"),
            BorderBrush = Brush("#2B3B40")
        };
        foreach (var item in new[] { "All types", "Application", "Runtime", "Driver", "Service" })
            category.Items.Add(item);
        category.SelectedItem = _appCategorySelection;
        category.SelectionChanged += (_, _) =>
        {
            _appCategorySelection = category.SelectedItem?.ToString() ?? "All types";
            RefreshAppList();
        };
        Grid.SetColumn(category, 1);
        controls.Children.Add(category);
        page.Children.Add(controls);

        var split = new Grid { ColumnSpacing = 14 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });

        var listPanel = new StackPanel { Spacing = 10 };
        var listHeader = new Grid();
        listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        listHeader.Children.Add(Label("SOFTWARE RECORDS", 9, "#A0B0AA", true));
        _appCountText = Label("", 9, "#82918F");
        Grid.SetColumn(_appCountText, 1);
        listHeader.Children.Add(_appCountText);
        listPanel.Children.Add(listHeader);
        _appListHost = new StackPanel { Spacing = 7 };
        listPanel.Children.Add(_appListHost);
        split.Children.Add(Panel(listPanel, 16, "#11191D", "#243238", 16));

        _appInspectorHost = new StackPanel { Spacing = 12 };
        var inspectorPanel = Panel(_appInspectorHost, 16, "#11191D", "#243238", 16);
        Grid.SetColumn(inspectorPanel, 1);
        split.Children.Add(inspectorPanel);
        page.Children.Add(split);
        page.Children.Add(Label("Demo records are fictional and are not read from the Windows uninstall registry.", 9, "#64736E"));

        RefreshAppList();
        return ScrollPage(page);
    }

    private void RefreshAppList()
    {
        if (_appListHost == null)
            return;

        _appListHost.Children.Clear();
        var query = _appQuery.Trim();
        var category = "All types";
        // The category selector is recreated with the page; read its current selection by the stored page state.
        if (_appCategorySelection.Length > 0)
            category = _appCategorySelection;

        var results = _apps.Where(app =>
            (category == "All types" || app.Category == category) &&
            (query.Length == 0 ||
             app.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             app.Publisher.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             app.Location.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => x.Name)
            .ToList();

        if (_appCountText != null)
            _appCountText.Text = results.Count + " RECORDS";

        foreach (var app in results)
        {
            var row = new Grid { ColumnSpacing = 11 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = Brush(app.Accent),
                Child = new TextBlock
                {
                    Text = app.Initials,
                    FontSize = 10,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = Brush("#152018"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            row.Children.Add(icon);

            var copy = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(Label(app.Name, 12, "#EAF0EA", true));
            copy.Children.Add(Label(app.Publisher + "  ·  " + app.Category, 9, "#82918F"));
            Grid.SetColumn(copy, 1);
            row.Children.Add(copy);
            var version = Label(app.Version, 9, "#9BAAA4");
            version.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(version, 2);
            row.Children.Add(version);

            var button = new Button
            {
                Content = row,
                Background = Brush(app.Id == _selectedAppId ? "#1B2925" : "#172126"),
                Foreground = Brush("#EAF0EA"),
                BorderBrush = Brush(app.Id == _selectedAppId ? "#49604B" : "#26363C"),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 10, 12, 10),
                Tag = app
            };
            button.Click += (_, _) =>
            {
                _selectedAppId = app.Id;
                RefreshAppList();
                RenderAppInspector(app);
            };
            _appListHost.Children.Add(button);
        }

        if (results.Count == 0)
            _appListHost.Children.Add(Panel(Label("No matching records. Try another search or category.", 11, "#91A09D"), 16));
        if (_appInspectorHost != null)
        {
            var selected = _apps.FirstOrDefault(x => x.Id == _selectedAppId) ?? results.FirstOrDefault();
            if (selected != null)
                RenderAppInspector(selected);
        }
    }

    private void RenderAppInspector(AppEntry app)
    {
        if (_appInspectorHost == null)
            return;

        _appInspectorHost.Children.Clear();
        _appInspectorHost.Children.Add(Label("APPLICATION INSPECTOR", 9, "#A0B0AA", true));

        var hero = new StackPanel { Spacing = 9 };
        hero.Children.Add(new Border
        {
            Width = 46,
            Height = 46,
            CornerRadius = new CornerRadius(13),
            Background = Brush(app.Accent),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = app.Initials,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = Brush("#152018"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        hero.Children.Add(Label(app.Name, 18, "#EDF2EC", true));
        hero.Children.Add(Label(app.Category + "  ·  " + app.Version, 10, "#9BAAA4"));
        hero.Children.Add(Label(app.Description, 11, "#A6B2AC"));
        _appInspectorHost.Children.Add(Panel(hero, 14, "#1B2925", "#3B5145", 12));

        AddDetail("Publisher", app.Publisher);
        AddDetail("Version", app.Version);
        AddDetail("Install location", app.Location);
        AddDetail("Record status", "Illustrative sample");

        _appInspectorHost.Children.Add(ActionButton("Find in relationship map", () =>
        {
            var matching = _nodes.FirstOrDefault(x => x.Id == app.Id);
            if (matching == null)
            {
                SetStatus("No graph node is defined for " + app.Name + ".");
                return;
            }
            _selectedGraphNodeId = matching.Id;
            Navigate("Relationships");
        }, false));

        void AddDetail(string key, string value)
        {
            var block = new StackPanel { Spacing = 4 };
            block.Children.Add(Label(key.ToUpperInvariant(), 8, "#71817F", true));
            block.Children.Add(Label(value, 10, "#D5DED8"));
            _appInspectorHost.Children.Add(block);
        }
    }

    private string _appCategorySelection = "All types";

    private UIElement BuildRelationshipsPage()
    {
        var page = NewPage();
        page.Children.Add(PageHeading("Relationship explorer", "Drag nodes to rearrange the map. Select a node to inspect it."));

        var toolbar = new Grid { ColumnSpacing = 12 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _graphFilter = new ComboBox
        {
            Width = 220,
            Height = 36,
            Background = Brush("#172126"),
            Foreground = Brush("#EAF0EA"),
            BorderBrush = Brush("#2B3B40")
        };
        foreach (var value in new[] { "All relationships", "Applications → components", "Drivers & services" })
            _graphFilter.Items.Add(value);
        _graphFilter.SelectedItem = _graphFilterValue;
        _graphFilter.SelectionChanged += (_, _) =>
        {
            _graphFilterValue = _graphFilter.SelectedItem?.ToString() ?? "All relationships";
            DrawGraph();
        };
        toolbar.Children.Add(_graphFilter);

        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        zoomRow.Children.Add(Label("ZOOM", 8, "#82918F", true));
        _graphZoomSlider = new Slider { Minimum = 0.7, Maximum = 1.35, Value = _graphZoom, Width = 150, StepFrequency = 0.05 };
        _graphZoomSlider.ValueChanged += (_, e) =>
        {
            _graphZoom = e.NewValue;
            if (_graphZoomText != null)
                _graphZoomText.Text = Math.Round(_graphZoom * 100).ToString(CultureInfo.InvariantCulture) + "%";
            DrawGraph();
        };
        zoomRow.Children.Add(_graphZoomSlider);
        _graphZoomText = Label(Math.Round(_graphZoom * 100).ToString(CultureInfo.InvariantCulture) + "%", 9, "#C7F36B");
        zoomRow.Children.Add(_graphZoomText);
        Grid.SetColumn(zoomRow, 1);
        toolbar.Children.Add(zoomRow);
        var reset = ActionButton("Reset layout", ResetGraphLayout, false);
        Grid.SetColumn(reset, 2);
        toolbar.Children.Add(reset);
        page.Children.Add(toolbar);

        var split = new Grid { ColumnSpacing = 14 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

        _graphCanvas = new Canvas { Width = 1120, Height = 760, Background = Brush("#0E171A") };
        _graphScrollViewer = new ScrollViewer
        {
            Content = _graphCanvas,
            Height = 560,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var graphCardStack = new StackPanel { Spacing = 9 };
        graphCardStack.Children.Add(Label("MAP CANVAS  ·  DRAG NODES  ·  SCROLL TO PAN", 8, "#71817F", true));
        graphCardStack.Children.Add(_graphScrollViewer);
        split.Children.Add(Panel(graphCardStack, 12, "#11191D", "#243238", 16));

        _graphInspectorHost = new StackPanel { Spacing = 12 };
        var inspector = Panel(_graphInspectorHost, 16, "#11191D", "#243238", 16);
        Grid.SetColumn(inspector, 1);
        split.Children.Add(inspector);
        page.Children.Add(split);
        page.Children.Add(Label("Graph relationships are examples, not measured dependencies. A connecting line does not imply verified runtime usage.", 9, "#64736E"));

        DrawGraph();
        return ScrollPage(page);
    }

    private void DrawGraph()
    {
        if (_graphCanvas == null)
            return;

        _graphCanvas.Children.Clear();
        _graphCards.Clear();
        _graphLines.Clear();

        _graphCanvas.Width = 1120 * _graphZoom;
        var graphBottom = _nodes.Count == 0 ? 920 : _nodes.Max(node => node.Y) + 150;
        _graphCanvas.Height = Math.Max(920, graphBottom) * _graphZoom;

        var visibleLinks = _links.Where(link =>
        {
            var source = _nodes.FirstOrDefault(n => n.Id == link.FromId);
            var target = _nodes.FirstOrDefault(n => n.Id == link.ToId);
            if (source == null || target == null)
                return false;

            return _graphFilterValue switch
            {
                "Applications → components" => source.Kind == "Application",
                "Drivers & services" => target.Kind == "Driver" || target.Kind == "Service",
                _ => true
            };
        }).ToList();

        foreach (var link in visibleLinks)
        {
            var line = new Line
            {
                Stroke = Brush(link.FromId == _selectedGraphNodeId || link.ToId == _selectedGraphNodeId ? "#91B66F" : "#3A5047"),
                StrokeThickness = link.FromId == _selectedGraphNodeId || link.ToId == _selectedGraphNodeId ? 2.4 : 1.4,
                Opacity = 0.9
            };
            _graphCanvas.Children.Add(line);
            Canvas.SetZIndex(line, 0);
            _graphLines.Add((link, line));
        }

        foreach (var node in _nodes)
        {
            var cardContent = new StackPanel { Spacing = 5, Margin = new Thickness(11, 8, 11, 8) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            head.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Brush(node.Accent), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(Label(node.Kind.ToUpperInvariant(), 8, "#91A09D", true));
            cardContent.Children.Add(head);
            cardContent.Children.Add(Label(node.Name, 12, "#EDF2EC", true));
            cardContent.Children.Add(Label(node.Description, 9, "#9BAAA4"));

            var selected = node.Id == _selectedGraphNodeId;
            var card = new Border
            {
                Width = 198 * _graphZoom,
                Height = 88 * _graphZoom,
                CornerRadius = new CornerRadius(11),
                Background = Brush(selected ? "#263528" : "#172126"),
                BorderBrush = Brush(selected ? "#91B66F" : "#34464A"),
                BorderThickness = new Thickness(selected ? 1.8 : 1),
                Child = cardContent,
                Tag = node,
                IsHitTestVisible = true
            };
            card.PointerPressed += GraphNode_PointerPressed;
            card.PointerMoved += GraphNode_PointerMoved;
            card.PointerReleased += GraphNode_PointerReleased;
            card.PointerCaptureLost += GraphNode_PointerCaptureLost;

            _graphCanvas.Children.Add(card);
            Canvas.SetLeft(card, node.X * _graphZoom);
            Canvas.SetTop(card, node.Y * _graphZoom);
            Canvas.SetZIndex(card, 2);
            _graphCards[node.Id] = card;
        }

        UpdateGraphLines();
        RenderGraphInspector();
    }

    private void GraphNode_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Border card || card.Tag is not GraphNode node || _graphCanvas == null)
            return;

        _draggedCard = card;
        _draggedNode = node;
        _dragStartPoint = e.GetCurrentPoint(_graphCanvas).Position;
        _dragStartLeft = Canvas.GetLeft(card);
        _dragStartTop = Canvas.GetTop(card);
        _dragMoved = false;
        card.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void GraphNode_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!ReferenceEquals(_draggedCard, sender) || _graphCanvas == null)
            return;

        var point = e.GetCurrentPoint(_graphCanvas).Position;
        var dx = point.X - _dragStartPoint.X;
        var dy = point.Y - _dragStartPoint.Y;
        if (Math.Abs(dx) + Math.Abs(dy) > 4)
            _dragMoved = true;

        if (!_dragMoved)
            return;

        var left = Math.Clamp(_dragStartLeft + dx, 8, Math.Max(8, _graphCanvas.Width - _draggedCard.Width - 8));
        var top = Math.Clamp(_dragStartTop + dy, 8, Math.Max(8, _graphCanvas.Height - _draggedCard.Height - 8));
        Canvas.SetLeft(_draggedCard, left);
        Canvas.SetTop(_draggedCard, top);
        if (_draggedNode != null)
        {
            _draggedNode.X = left / _graphZoom;
            _draggedNode.Y = top / _graphZoom;
        }
        UpdateGraphLines();
    }

    private void GraphNode_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Border card || card.Tag is not GraphNode node)
            return;

        var wasDragged = _dragMoved;
        _draggedCard = null;
        _draggedNode = null;
        _dragMoved = false;
        card.ReleasePointerCapture(e.Pointer);

        if (!wasDragged)
        {
            _selectedGraphNodeId = node.Id;
            DrawGraph();
        }
        else
        {
            RenderGraphInspector();
            SetStatus("Moved node · " + node.Name);
        }

        e.Handled = true;
    }

    private void GraphNode_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (ReferenceEquals(_draggedCard, sender))
        {
            _draggedCard = null;
            _draggedNode = null;
            _dragMoved = false;
        }
    }

    private void UpdateGraphLines()
    {
        if (_graphCanvas == null)
            return;

        foreach (var item in _graphLines)
        {
            if (!_graphCards.TryGetValue(item.Link.FromId, out var from) ||
                !_graphCards.TryGetValue(item.Link.ToId, out var to))
                continue;

            item.Shape.X1 = Canvas.GetLeft(from) + from.Width / 2;
            item.Shape.Y1 = Canvas.GetTop(from) + from.Height / 2;
            item.Shape.X2 = Canvas.GetLeft(to) + to.Width / 2;
            item.Shape.Y2 = Canvas.GetTop(to) + to.Height / 2;
        }
    }

    private void RenderGraphInspector()
    {
        if (_graphInspectorHost == null)
            return;

        _graphInspectorHost.Children.Clear();
        var node = _nodes.FirstOrDefault(n => n.Id == _selectedGraphNodeId);
        if (node == null)
        {
            _graphInspectorHost.Children.Add(Label("Select a node", 14, "#EAF0EA", true));
            return;
        }

        _graphInspectorHost.Children.Add(Label("NODE INSPECTOR", 9, "#A0B0AA", true));
        var hero = new StackPanel { Spacing = 8 };
        hero.Children.Add(new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(12),
            Background = Brush(node.Accent),
            Child = new TextBlock
            {
                Text = node.Kind.Substring(0, Math.Min(2, node.Kind.Length)).ToUpperInvariant(),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = Brush("#152018"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        hero.Children.Add(Label(node.Name, 17, "#EDF2EC", true));
        hero.Children.Add(Label(node.Kind, 10, "#9BAAA4"));
        hero.Children.Add(Label(node.Description, 11, "#A6B2AC"));
        _graphInspectorHost.Children.Add(Panel(hero, 13, "#1B2925", "#3B5145", 12));

        var connected = _links.Where(x => x.FromId == node.Id || x.ToId == node.Id).ToList();
        _graphInspectorHost.Children.Add(Label("CONNECTED RECORDS  ·  " + connected.Count.ToString("00", CultureInfo.InvariantCulture), 8, "#82918F", true));
        foreach (var link in connected)
        {
            var otherId = link.FromId == node.Id ? link.ToId : link.FromId;
            var other = _nodes.FirstOrDefault(x => x.Id == otherId);
            if (other == null)
                continue;

            var row = new StackPanel { Spacing = 3 };
            row.Children.Add(Label(other.Name, 10, "#E2EAE2", true));
            row.Children.Add(Label(link.Relation, 9, "#82918F"));
            _graphInspectorHost.Children.Add(Panel(row, 10, "#172126", "#29383D", 9));
        }
        _graphInspectorHost.Children.Add(Label("Evidence: illustrative only", 9, "#C7F36B"));
    }

    private void ResetGraphLayout()
    {
        var positions = new Dictionary<string, Point>
        {
            ["discord"] = new Point(52, 65),
            ["steam"] = new Point(52, 285),
            ["obs"] = new Point(52, 505),
            ["webview"] = new Point(405, 65),
            ["vcredist"] = new Point(405, 285),
            ["nvidia"] = new Point(405, 505),
            ["update"] = new Point(765, 175),
            ["audio"] = new Point(765, 425),
            ["blender"] = new Point(765, 20),
            ["vscode"] = new Point(765, 625)
        };

        var extraNodeIndex = 0;
        foreach (var node in _nodes)
        {
            if (positions.TryGetValue(node.Id, out var point))
            {
                node.X = point.X;
                node.Y = point.Y;
            }
            else if (node.Id.StartsWith("northstar-", StringComparison.Ordinal))
            {
                node.X = 52;
                node.Y = 685 + (extraNodeIndex++ * 112);
            }
        }

        if (_graphZoomSlider != null)
            _graphZoomSlider.Value = 1.0;
        else
        {
            _graphZoom = 1.0;
            DrawGraph();
        }
        if (_graphScrollViewer != null)
        {
            _graphScrollViewer.ChangeView(0, 0, 1, true);
        }
        SetStatus("Graph layout reset.");
    }

    private UIElement BuildActivityPage()
    {
        var page = NewPage();
        page.Children.Add(PageHeading("Activity timeline", "A chronological view of sample changes in the sandbox."));

        var toolbar = new Grid { ColumnSpacing = 10 };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _activityFilter = new ComboBox
        {
            Width = 190,
            Height = 36,
            Background = Brush("#172126"),
            Foreground = Brush("#EAF0EA"),
            BorderBrush = Brush("#2B3B40")
        };
        foreach (var value in new[] { "All events", "Install", "Component", "Driver", "Inventory" })
            _activityFilter.Items.Add(value);
        _activityFilter.SelectedItem = _activityQuery;
        _activityFilter.SelectionChanged += (_, _) =>
        {
            _activityQuery = _activityFilter.SelectedItem?.ToString() ?? "All events";
            RefreshActivityList();
        };
        toolbar.Children.Add(Label("RECENT EVENTS", 9, "#A0B0AA", true));
        Grid.SetColumn(_activityFilter, 1);
        toolbar.Children.Add(_activityFilter);
        page.Children.Add(toolbar);

        _activityHost = new StackPanel { Spacing = 8 };
        _activityCountText = Label("", 9, "#82918F");
        page.Children.Add(_activityCountText);
        page.Children.Add(_activityHost);
        page.Children.Add(ActionButton("＋  Add sample event", AddSampleEvent, false));
        page.Children.Add(Label("Activity entries are generated by the demo actions in this session. They are not Windows event log records.", 9, "#64736E"));

        RefreshActivityList();
        return ScrollPage(page);
    }

    private void RefreshActivityList()
    {
        if (_activityHost == null)
            return;

        _activityHost.Children.Clear();
        var items = _activityQuery == "All events"
            ? _activity.OrderByDescending(x => x.Time).ToList()
            : _activity.Where(x => x.Kind.Equals(_activityQuery, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Time).ToList();

        if (_activityCountText != null)
            _activityCountText.Text = items.Count + " EVENTS";

        foreach (var item in items)
            _activityHost.Children.Add(ActivityRow(item));

        if (items.Count == 0)
            _activityHost.Children.Add(Panel(Label("No events in this category yet. Use a demo action to create one.", 11, "#91A09D"), 16));
    }

    private UIElement ActivityRow(ActivityEntry item)
    {
        var row = new Grid { ColumnSpacing = 13 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Label(item.Time.ToString("HH:mm", CultureInfo.InvariantCulture), 10, "#C7F36B", true));
        var dot = new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = Brush(item.Kind switch
            {
                "Install" => "#C7F36B",
                "Component" => "#88D6C8",
                "Driver" => "#E5B77C",
                _ => "#A99AFB"
            }),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 5, 0, 0)
        };
        Grid.SetColumn(dot, 1);
        row.Children.Add(dot);
        var copy = new StackPanel { Spacing = 4 };
        copy.Children.Add(Label(item.Title, 11, "#E4ECE4", true));
        copy.Children.Add(Label(item.Detail, 10, "#84938F"));
        copy.Children.Add(Label(item.Kind.ToUpperInvariant() + "  ·  " + item.Time.ToString("dd MMM", CultureInfo.InvariantCulture), 8, "#64736E"));
        Grid.SetColumn(copy, 2);
        row.Children.Add(copy);
        return Panel(row, 13, "#172126", "#29383D", 10);
    }

    private void SimulateInstall()
    {
        _simulatedInstallCount++;
        var id = "northstar-" + _simulatedInstallCount.ToString(CultureInfo.InvariantCulture);
        var name = _simulatedInstallCount == 1 ? "Northstar Capture" : "Northstar Capture " + _simulatedInstallCount;
        var app = new AppEntry(id, name, "Application", "Northstar Labs", "0.1.0-demo",
            @"C:\Demo\Northstar Capture", "A fictional app added by the Simulate install action.", "NC", "#C7F36B");
        _apps.Add(app);
        _nodes.Add(new GraphNode(id, name, "Application", "New demo application", 52, 685 + (_simulatedInstallCount - 1) * 112, "#C7F36B"));
        _links.Add(new GraphLink(id, "vcredist", "Example runtime link"));
        _selectedAppId = id;
        _selectedGraphNodeId = id;
        _appQuery = "";
        if (_globalSearch != null)
            _globalSearch.Text = "";
        _activity.Insert(0, new ActivityEntry(DateTime.Now, "Install", name + " installed (simulated)", "A demo record was added to the in-memory catalogue and graph."));
        SetStatus("Simulated install added · " + name);

        if (_currentPage == "Overview")
            Navigate("Overview");
        else if (_currentPage == "Applications")
            Navigate("Applications");
        else if (_currentPage == "Relationships")
            Navigate("Relationships");
        else if (_currentPage == "Activity")
            Navigate("Activity");
    }

    private void RunSampleScan()
    {
        _sampleScanCount++;
        _activity.Insert(0, new ActivityEntry(DateTime.Now, "Inventory", "Sample scan #" + _sampleScanCount.ToString(CultureInfo.InvariantCulture) + " completed",
            "The demo refreshed its in-memory sample records. No disks, registry keys or Windows services were queried."));
        SetStatus("Sample scan complete · no system access performed");
        Navigate(_currentPage);
    }

    private void AddSampleEvent()
    {
        _activity.Insert(0, new ActivityEntry(DateTime.Now, "Component", "Sandbox event created", "You triggered the Demo event action."));
        SetStatus("Added a sample activity event.");
        if (_currentPage == "Activity")
            RefreshActivityList();
        else if (_currentPage == "Overview")
            Navigate("Overview");
    }

    private static StackPanel NewPage() => new() { Spacing = 18, Margin = new Thickness(0, 12, 0, 18) };

    private static UIElement ScrollPage(UIElement content) => new ScrollViewer
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private static UIElement PageHeading(string title, string subtitle)
    {
        var block = new StackPanel { Spacing = 5 };
        block.Children.Add(Label(title, 27, "#EDF2EC", true));
        block.Children.Add(Label(subtitle, 11, "#91A09D"));
        return block;
    }

    private static Border MetricCard(string title, string value, string caption, string accent, int column)
    {
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(Label(title, 8, "#83938F", true));
        content.Children.Add(Label(value, 30, "#EDF2EC", true));
        content.Children.Add(Label(caption, 9, "#84938F"));
        var border = Panel(content, 16, "#121B20", "#243238", 14);
        Grid.SetColumn(border, column);
        return border;
    }

    private static Border MiniNode(string name, string accent)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Brush(accent), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(Label(name, 10, "#DDE7DE", true));
        return Panel(row, 10, "#172126", "#29383D", 9);
    }

    private static TextBlock Label(string value, double size, string color, bool semibold = false, double leftMargin = 0)
    {
        return new TextBlock
        {
            Text = value,
            FontSize = size,
            Foreground = Brush(color),
            FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(leftMargin, 0, 0, 0)
        };
    }

    private static Border Panel(UIElement child, double padding = 16, string background = "#11191D", string border = "#243238", double radius = 14)
    {
        return new Border
        {
            Background = Brush(background),
            BorderBrush = Brush(border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(padding),
            Child = child
        };
    }

    private static Button ActionButton(string label, Action action, bool primary)
    {
        var button = new Button
        {
            Content = Label(label, 10, primary ? "#182018" : "#DDE8DD", true),
            Background = Brush(primary ? "#C7F36B" : "#17221F"),
            Foreground = Brush(primary ? "#182018" : "#DDE8DD"),
            BorderBrush = Brush(primary ? "#C7F36B" : "#2A3A33"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 9, 13, 9),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static SolidColorBrush Brush(string hex)
    {
        var value = hex.TrimStart('#');
        var r = byte.Parse(value.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = byte.Parse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = byte.Parse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new SolidColorBrush(Color.FromArgb(255, r, g, b));
    }

    private void SetStatus(string message)
    {
        if (_statusText != null)
            _statusText.Text = message;
    }

    private sealed class AppEntry
    {
        public string Id { get; }
        public string Name { get; }
        public string Category { get; }
        public string Publisher { get; }
        public string Version { get; }
        public string Location { get; }
        public string Description { get; }
        public string Initials { get; }
        public string Accent { get; }

        public AppEntry(string id, string name, string category, string publisher, string version, string location, string description, string initials, string accent)
        {
            Id = id;
            Name = name;
            Category = category;
            Publisher = publisher;
            Version = version;
            Location = location;
            Description = description;
            Initials = initials;
            Accent = accent;
        }
    }

    private sealed class GraphNode
    {
        public string Id { get; }
        public string Name { get; }
        public string Kind { get; }
        public string Description { get; }
        public double X { get; set; }
        public double Y { get; set; }
        public string Accent { get; }

        public GraphNode(string id, string name, string kind, string description, double x, double y, string accent)
        {
            Id = id;
            Name = name;
            Kind = kind;
            Description = description;
            X = x;
            Y = y;
            Accent = accent;
        }
    }

    private sealed class GraphLink
    {
        public string FromId { get; }
        public string ToId { get; }
        public string Relation { get; }

        public GraphLink(string fromId, string toId, string relation)
        {
            FromId = fromId;
            ToId = toId;
            Relation = relation;
        }
    }

    private sealed class ActivityEntry
    {
        public DateTime Time { get; }
        public string Kind { get; }
        public string Title { get; }
        public string Detail { get; }

        public ActivityEntry(DateTime time, string kind, string title, string detail)
        {
            Time = time;
            Kind = kind;
            Title = title;
            Detail = detail;
        }
    }
}
