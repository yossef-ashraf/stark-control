using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
namespace Stark;
partial class Desktop : Window
{
    readonly Catalog catalog;
    readonly Proxy proxy = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Forms.NotifyIcon tray = new() { Text = "Stark Dev", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) };
    string network = "Starting proxy";
    int proxyPort;
    Project? Selected => Projects.SelectedItem as Project;
    internal Desktop(Catalog data)
    {
        catalog = data; foreach (var project in data.Items) project.RepairLegacyChoice(); InitializeComponent(); SetPage("All");
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Show Stark Dev", null, (_, _) => Restore());
        tray.ContextMenuStrip.Items.Add("Stop all", null, (_, _) => StopAll(this, new()));
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Close());
        tray.DoubleClick += (_, _) => Restore(); tray.Visible = true;
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
        Closing += CloseAfterStop;
        Closed += (_, _) => tray.Dispose();
        Loaded += async (_, _) =>
        {
            Refresh();
            network = "Proxy unavailable · direct links";
            foreach (var port in new[] { 80, 18890, 18892 })
            {
                try { await proxy.Start(port); proxyPort = port; network = "Proxy 127.0.0.1:" + port; break; }
                catch (Exception ex) { Debug.WriteLine(ex); }
            }
            timer.Start(); Update();
            await Task.WhenAll(catalog.Items.Select(ResolveAddress));
        };
        string[] states = [];
        timer.Tick += (_, _) =>
        {
            var changed = false;
            foreach (var p in catalog.Items) { var state = p.State; p.Run?.Poll(); changed |= state != p.State; }
            var next = catalog.Items.Select(p => p.State).ToArray();
            if (changed || !states.SequenceEqual(next)) Refresh(Selected); else Update();
            states = next;
        };
    }
    async Task ResolveAddress(Project p)
    {
        await p.SelectAddress(proxyPort);
        if (!closing) Refresh(Selected);
    }
    internal void Restore()
    {
        if (closing) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        var dialog = OwnedWindows.OfType<Window>().LastOrDefault(w => w.IsVisible);
        (dialog ?? this).Activate();
    }
    void Refresh(Project? focus = null)
    {
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        var list = catalog.Items.Where(p => page != "Live" || p.State is "Starting" or "Running" or "Stopping" or "Stop failed").Where(p => (p.Name + " " + p.Domain + " " + p.Category + " " + p.Framework).Contains(Search.Text, StringComparison.OrdinalIgnoreCase)).ToList();
        Projects.ItemsSource = list; Projects.SelectedItem = focus != null && list.Contains(focus) ? focus : list.FirstOrDefault();
        Empty.Visibility = !InCenter && list.Count == 0 ? Visibility.Visible : Visibility.Hidden;
        Empty.Text = page == "Live" && Search.Text == "" ? "No running applications" : catalog.Items.Count == 0 ? "Add a project folder to get started." : "No matching projects";
        Update();
    }
    void Update()
    {
        var p = Selected;
        Inspector.Visibility = p == null || InCenter ? Visibility.Collapsed : Visibility.Visible;
        Chosen.Text = p?.Name + (p?.Run is { } run && run.Ports.Length > 0 ? "   ·   " + run.Ports : "");
        Chosen.ToolTip = Chosen.Text;
        Link.Text = p?.BrowserAddress;
        Link.ToolTip = p == null ? null : "http://" + p.BrowserAddress;
        OpenButton.ToolTip = Link.ToolTip;
        DirectButton.IsEnabled = p?.State == "Running";
        Actions.IsEnabled = p != null;
        StopOneButton.IsEnabled = p?.State is "Starting" or "Running" or "Stop failed";
        StopOneButton.Content = p?.State == "Stopping" ? "Stopping…" : "Stop";
        StartOneButton.IsEnabled = p?.State is "Stopped" or "Exited" or "Failed";
        RestartButton.IsEnabled = p?.State != "Stopping";
        StartOneButton.Visibility = StopOneButton.IsEnabled || p?.State == "Stopping" ? Visibility.Collapsed : Visibility.Visible;
        StopOneButton.Visibility = StartOneButton.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        RestartButton.Visibility = OpenButton.Visibility = p?.State == "Running" ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = p?.State == "Running";
        StopAllButton.IsEnabled = catalog.Items.Any(x => x.State is "Starting" or "Running" or "Stop failed");
        PathLabel.Text = p?.Folder; PathLabel.ToolTip = p?.Folder;
        var log = p?.Run?.Log ?? "Waiting for a development server…";
        if (Logs.Text != log) { Logs.Text = log; Logs.ScrollToEnd(); }
        Summary.Text = InCenter ? centerSummary : $"{Projects.Items.Count} shown   ·   {catalog.Items.Count(x => x.State == "Running")} running";
        Status.Text = $"{network}     •     Node {(Runner.Find("node.exe") == null ? "missing" : "available")}";
    }
    string page = "All";
    bool gridMode = true;
    static System.Windows.Media.Brush ColorOf(string color) => (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;
    void Navigate(object sender, RoutedEventArgs args) => SetPage((string)((Button)sender).Tag);
    void SetPage(string name)
    {
        page = name;
        var current = Selected;
        foreach (var button in Navigation.Children.OfType<Button>().Where(b => b.Tag != null))
        {
            var active = (string)button.Tag == name;
            button.Background = ColorOf(active ? "#FFFDF9" : "Transparent");
            button.Foreground = ColorOf(active ? "#9F523B" : "#39322D");
            button.BorderBrush = ColorOf(active ? "#E7DED3" : "Transparent");
        }
        Heading.Text = name switch { "Live" => "Running", "Runtime" => "Runtimes", "Output" => "Logs", "All" => "Applications", _ => name };
        Tools.Visibility = ViewTools.Visibility = Projects.Visibility = InCenter ? Visibility.Collapsed : Visibility.Visible;
        RuntimePanel.Visibility = InCenter ? Visibility.Visible : Visibility.Collapsed;
        if (InCenter) { CenterSearch.Clear(); CenterScroll.ScrollToTop(); _ = LoadCenter(); } else revision++;
        ShowLogs(name == "Output");
        ApplyLayout();
        Refresh(current);
    }
    void ToggleLogs(object sender, RoutedEventArgs args)
    {
        if (page == "Output") SetPage("All");
        else ShowLogs(ConsolePanel.Visibility != Visibility.Visible);
    }
    void ShowLogs(bool visible)
    {
        ConsolePanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        LogButton.Content = visible ? "Hide logs" : "Show logs";
        Logs.Height = page == "Output" ? 175 : 108;
    }
    void ResizeCards(object sender, SizeChangedEventArgs args)
    {
        var list = (ListBox)sender;
        var available = Math.Max(200, args.NewSize.Width - SystemParameters.VerticalScrollBarWidth - 5);
        list.Tag = Math.Floor(available / Math.Max(1, Math.Floor(available / 254)));
    }
    void SwitchLayout(object sender, RoutedEventArgs args) { gridMode = sender == GridMode; ApplyLayout(); }
    void ApplyLayout()
    {
        bool cards = gridMode && page != "Output";
        GridMode.Visibility = ListMode.Visibility = page == "Output" ? Visibility.Collapsed : Visibility.Visible;
        Projects.ItemsPanel = (ItemsPanelTemplate)FindResource(cards ? "Cards" : "Rows");
        Projects.ItemTemplate = (DataTemplate)FindResource(cards ? "GridProject" : "ListProject");
        GridMode.Background = ColorOf(cards ? "#EFDCD1" : "#FFFDF9");
        ListMode.Background = ColorOf(cards ? "#FFFDF9" : "#EFDCD1");
    }
    void SelectProject(object s, SelectionChangedEventArgs e) => Update();
    void Filter(object s, TextChangedEventArgs e) => Refresh();
    void Safe(Action act) { try { act(); } catch (Exception e) { MessageBox.Show(this, e.Message, "Stark Dev"); } }
    string? Pick() { var d = new Microsoft.Win32.OpenFolderDialog(); return d.ShowDialog(this) == true ? d.FolderName : null; }
    void Add(object s, RoutedEventArgs e) => Safe(() => { if (Pick() is string f) Configure(Project.Read(f)); });
    void Scan(object s, RoutedEventArgs e) => Safe(() =>
    {
        if (Pick() is not string f) return;
        var folders = Directory.EnumerateDirectories(f).Prepend(f).Where(Project.Supported).ToList();
        if (folders.Count == 0) MessageBox.Show("No manifests in this folder or its immediate children.");
        foreach (var x in folders)
        {
            var choice = MessageBox.Show(this, "Review " + x + "?", "Scan", MessageBoxButton.YesNoCancel);
            if (choice == MessageBoxResult.Cancel) break;
            if (choice == MessageBoxResult.Yes) Configure(Project.Read(x));
        }
    });
    void Edit(object s, RoutedEventArgs e) => Safe(() => Configure(Project.Read(Selected!.Folder), Selected));
    void Configure(Project p, Project? old = null)
    {
        if (old?.State is "Running" or "Starting" or "Stopping" or "Stop failed") throw new Exception("Stop the project before editing.");
        var panel = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window { Title = "Project settings", Background = Background, Foreground = Foreground, Icon = Icon, Owner = this, Width = 480, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, MaxHeight = SystemParameters.WorkArea.Height - 30, ResizeMode = ResizeMode.NoResize };
        void Label(string txt) => panel.Children.Add(new TextBlock { Text = txt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 5) });
        TextBox Field(string title, string value) { Label(title); var box = new TextBox { Text = value, Padding = new Thickness(6) }; panel.Children.Add(box); return box; }
        Label(p.Framework + "  /  " + p.Folder);
        var name = Field("Project name", old?.Name ?? p.Name);
        var domain = Field("Local domain", old?.Domain ?? p.Domain);
        var category = Field("Category", old?.Category ?? "");
        var manager = Field("Package manager", old?.Manager ?? p.Manager);
        Label("Package script");
        var script = new ComboBox { ItemsSource = p.Scripts.Where(Project.IsServerScript).ToArray(), SelectedItem = old?.Script ?? p.Script, Padding = new Thickness(5) }; panel.Children.Add(script);
        if (p.Native) for (int i = panel.Children.Count - 4; i < panel.Children.Count; i++) panel.Children[i].Visibility = Visibility.Collapsed;
        Label(p.Framework == "Static" ? "Web server executable (nginx, httpd or caddy)" : p.Native ? p.Runtime + " executable" : "Node directory (leave blank for PATH)");
        var node = new ComboBox { IsEditable = true, Padding = new Thickness(6), ItemsSource = Inventory.Scan().Where(t => p.Framework == "Static" ? t.Name is "Nginx" or "Caddy" or "Apache" : t.Name == p.Runtime).Select(t => p.Native ? t.Path : Path.GetDirectoryName(t.Path)).Distinct().ToList(), Text = p.Native ? old?.RuntimePath ?? p.RuntimePath : old?.NodeFolder ?? "" };
        panel.Children.Add(node);
        Label(p.Native ? "Start runs trusted code. PHP serves public/. Go and Rust must bind to HOST and PORT." : "Start executes the chosen package script and its hooks. Use trusted folders.");
        var save = new Button { Style = (Style)FindResource("Primary"), Content = "Save project", Padding = new Thickness(10), Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(save);
        save.Click += (_, _) => Safe(() =>
        {
            p.Name = name.Text.Trim(); p.Domain = domain.Text.Trim().ToLowerInvariant(); p.Manager = manager.Text.Trim(); p.Script = script.Text; p.Category = category.Text.Trim(); if (p.Native) p.RuntimePath = node.Text.Trim(); else p.NodeFolder = node.Text.Trim(); p.Port = old?.Port ?? 0; p.InGroup = old?.InGroup ?? false;
            p.Check();
            if (p.Name == "" || catalog.Items.Any(x => x != old && (x.Domain == p.Domain || x.Folder.Equals(p.Folder, StringComparison.OrdinalIgnoreCase)))) throw new Exception("Enter a unique domain and folder, and a non-empty name.");
            var before = catalog.Items.ToList();
            if (old != null) catalog.Items.Remove(old);
            catalog.Items.Add(p);
            try { catalog.Save(); } catch { catalog.Items = before; throw; }
            dialog.DialogResult = true; Search.Clear(); SetPage("All"); Refresh(p); _ = ResolveAddress(p);
        });
        dialog.ShowDialog();
    }
    bool confirmingLaunch;
    void Launch(IEnumerable<Project> items, bool group = false)
    {
        if (confirmingLaunch || closing) return;
        confirmingLaunch = true;
        try { ConfirmLaunch(items, group); } finally { confirmingLaunch = false; }
    }
    void ConfirmLaunch(IEnumerable<Project> items, bool group) => Safe(() =>
    {
        var targets = items.Where(p => p.State is "Stopped" or "Failed" or "Exited").ToList();
        if (targets.Count == 0) { MessageBox.Show(this, "All projects are already active."); return; }
        var picker = new LaunchPicker(this, targets, group);
        if (picker.ShowDialog() != true) return;
        foreach (var (p, plan) in picker.Selected)
        {
            if (!catalog.Items.Contains(p) || p.State is not ("Stopped" or "Failed" or "Exited")) continue;
            p.Run = new Runner(p);
            p.Run.StartPlan(catalog.Items, plan);
            proxy.Register(p);
            _ = ResolveAddress(p);
        }
        Refresh(Selected); catalog.Save();
    }); void StartOne(object s, RoutedEventArgs e) => Launch([Selected!]);
    void StartAll(object s, RoutedEventArgs e) => Launch(catalog.Items, true);
    bool closing, canClose;
    async void CloseAfterStop(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (canClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false; timer.Stop();
        await Task.Yield();
        canClose = (await Task.WhenAll(catalog.Items.Select(Stop))).All(ok => ok);
        if (canClose) { mail.Dispose(); await proxy.Close(); Close(); }
        else { closing = false; IsEnabled = true; timer.Start(); MessageBox.Show(this, "Stop failed. Check project logs and retry."); }
    }
    async Task<bool> Stop(Project p)
    {
        proxy.Remove(p);
        if (p.Run == null) return true;
        var pending = p.Run.StopAsync();
        Refresh(Selected);
        var ok = await pending;
        Refresh(Selected);
        return ok;
    }
    async void StopOne(object s, RoutedEventArgs e) { if (Selected is { } p) await Stop(p); }
    async void StopAll(object s, RoutedEventArgs e) => await Task.WhenAll(catalog.Items.Select(Stop));
    async void Restart(object s, RoutedEventArgs e)
    {
        if (Selected is { } p && await Stop(p) && !closing && catalog.Items.Contains(p)) Launch([p]);
    }
    async void Remove(object s, RoutedEventArgs e)
    {
        if (Selected is not { } p) return;
        if (MessageBox.Show(this, "Stop and unregister " + p.Name + "? Files will be kept.", "Remove", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (!await Stop(p)) return;
        Safe(() =>
        {
            catalog.Items.Remove(p);
            try { catalog.Save(); } catch { catalog.Items.Add(p); throw; } finally { Refresh(); }
        });
    }
    async void Open(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } p) return;
        var run = p.Run;
        await ResolveAddress(p);
        if (p.Run == run && run?.Ready == true) Browse(p, p.BrowserAddress);
    }
    void Direct(object sender, RoutedEventArgs e)
    {
        if (Selected is { } p && p.Run?.Ready == true) Browse(p, "127.0.0.1:" + p.Port);
    }
    void Browse(Project p, string address) => Safe(() =>
    {
        var url = "http://" + address;
        p.Run?.Write("Opening " + url);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }); void Folder(object s, RoutedEventArgs e) => Safe(() => Process.Start(new ProcessStartInfo(Selected!.Folder) { UseShellExecute = true }));
    void Terminal(object s, RoutedEventArgs e) => Safe(() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/D") { WorkingDirectory = Selected!.Folder, UseShellExecute = true }));
    void Editor(object s, RoutedEventArgs e) => Safe(() => Process.Start(new ProcessStartInfo("vscode://file/" + Selected!.Folder.Replace('\\', '/')) { UseShellExecute = true }));
}
