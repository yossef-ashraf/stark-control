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
    readonly Forms.NotifyIcon tray = new() { Text = "Stark Control", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) };
    string network = "Starting proxy";
    int proxyPort;
    Project? Selected => Projects.SelectedItem as Project;
    internal Desktop(Catalog data)
    {
        catalog = data; foreach (var project in data.Items) project.RepairLegacyChoice(); InitializeComponent(); SetPage("All");
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Show Stark Control", null, (_, _) => Restore());
        tray.ContextMenuStrip.Items.Add("Hide to tray", null, (_, _) => Hide());
        tray.ContextMenuStrip.Items.Add("Dashboard", null, (_, _) => { Restore(); Overview(this, new()); });
        tray.ContextMenuStrip.Items.Add("Databases", null, (_, _) => { Restore(); SetPage("Databases"); });
        tray.ContextMenuStrip.Items.Add("Services & containers", null, (_, _) => { Restore(); Containers(this, new()); });
        tray.ContextMenuStrip.Items.Add("Runtimes", null, (_, _) => { Restore(); SetPage("Runtime"); });
        tray.ContextMenuStrip.Items.Add("Mailpit", null, (_, _) => { Restore(); SetPage("Mail"); });
        tray.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("Stop all projects", null, (_, _) => StopAll(this, new()));
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Close());
        tray.DoubleClick += (_, _) => Restore(); tray.Visible = true;
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized && settings.MinimizeToTray) Hide(); };
        Closing += CloseAfterStop;
        void OnAppearanceChanged() { if (!closing && IsLoaded) Dispatcher.InvokeAsync(() => SetPage(page)); }
        Appearance.Changed += OnAppearanceChanged;
        Closed += (_, _) => { Appearance.Changed -= OnAppearanceChanged; tray.Dispose(); };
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
            _ = LoadQuickServices();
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
        Empty.Text = Appearance.T(page == "Live" && Search.Text == "" ? "No running applications" : catalog.Items.Count == 0 ? "Add a project folder to get started." : "No matching projects");
        Update();
    }
    void Update()
    {
        var p = Selected;
        Inspector.Visibility = p == null || InCenter ? Visibility.Collapsed : Visibility.Visible;
        InspectorColumn.Width = Inspector.Visibility == Visibility.Visible ? new GridLength(324) : new GridLength(0);
        Chosen.Text = p?.Name + (p?.Run is { } run && run.Ports.Length > 0 ? "   ·   " + run.Ports : "");
        Chosen.ToolTip = Chosen.Text;
        Link.Text = p?.BrowserAddress;
        Link.ToolTip = p == null ? null : "http://" + p.BrowserAddress;
        OpenButton.ToolTip = Link.ToolTip;
        DirectButton.IsEnabled = p?.State == "Running";
        Actions.IsEnabled = p != null;
        StopOneButton.IsEnabled = p?.State is "Starting" or "Running" or "Stop failed";
        StopOneButton.Content = Appearance.T(p?.State == "Stopping" ? "Stopping…" : "Stop");
        StartOneButton.IsEnabled = p?.State is "Stopped" or "Exited" or "Failed";
        RestartButton.IsEnabled = p?.State != "Stopping";
        StartOneButton.Visibility = StopOneButton.IsEnabled || p?.State == "Stopping" ? Visibility.Collapsed : Visibility.Visible;
        StopOneButton.Visibility = StartOneButton.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        RestartButton.Visibility = OpenButton.Visibility = p?.State == "Running" ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = p?.State == "Running";
        bool hasCompose = p != null && (File.Exists(Path.Combine(p.Folder, "docker-compose.yml")) || File.Exists(Path.Combine(p.Folder, "compose.yaml")) || File.Exists(Path.Combine(p.Folder, "docker-compose.yaml")));
        if (DockerUpBtn != null) DockerUpBtn.Visibility = DockerDownBtn.Visibility = hasCompose ? Visibility.Visible : Visibility.Collapsed;
        StopAllButton.IsEnabled = catalog.Items.Any(x => x.State is "Starting" or "Running" or "Stop failed");
        PathLabel.Text = p?.Folder; PathLabel.ToolTip = p?.Folder;
        var log = p?.Run?.Log ?? "Waiting for a development server…";
        if (Logs.Text != log) { Logs.Text = log; Logs.ScrollToEnd(); }
        Summary.Text = InCenter ? centerSummary : Appearance.Rtl
            ? $"معروض {Projects.Items.Count}   ·   قيد التشغيل {catalog.Items.Count(x => x.State == "Running")}"
            : $"{Projects.Items.Count} shown   ·   {catalog.Items.Count(x => x.State == "Running")} running";
        var nodeOk = Runner.Find("node.exe") != null;
        Status.Text = Appearance.Rtl
            ? $"{network} · Node {(nodeOk ? "✓" : "✗")}"
            : $"{network} · Node {(nodeOk ? "✓" : "✗")}";
    }
    void OpenAppearance(object sender, RoutedEventArgs args) => Appearance.Choose(this, settings);
    async void DockerUp(object sender, RoutedEventArgs args)
    {
        if (Selected is not { } p) return;
        var compose = new[] { "docker-compose.yml", "compose.yaml", "docker-compose.yaml" }.Select(f => Path.Combine(p.Folder, f)).FirstOrDefault(File.Exists);
        if (compose == null) return;
        if (!Confirm($"Run docker compose up -d for {p.Name}?")) return;
        try { var outText = await ContainerEngine.Invoke(["compose", "-f", compose, "up", "-d"]); Notice.Toast(this, p.Name + " Docker stack started"); }
        catch (Exception ex) { Notice.Error(this, ex.Message); }
    }
    async void DockerDown(object sender, RoutedEventArgs args)
    {
        if (Selected is not { } p) return;
        var compose = new[] { "docker-compose.yml", "compose.yaml", "docker-compose.yaml" }.Select(f => Path.Combine(p.Folder, f)).FirstOrDefault(File.Exists);
        if (compose == null) return;
        if (!Confirm($"Run docker compose down for {p.Name}?")) return;
        try { await ContainerEngine.Invoke(["compose", "-f", compose, "down"]); Notice.Toast(this, p.Name + " Docker stack stopped"); }
        catch (Exception ex) { Notice.Error(this, ex.Message); }
    }
    string page = "All";
    bool gridMode = false;
    static System.Windows.Media.Brush ColorOf(string color) => (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(Appearance.Color(color))!;
    void Navigate(object sender, RoutedEventArgs args) => SetPage((string)((Button)sender).Tag);
    void SetPage(string name)
    {
        page = name;
        var current = Selected;
        foreach (var button in Navigation.Children.OfType<Button>().Where(b => b.Tag != null))
        {
            var tag = (string)button.Tag;
            var active = tag == name || (tag == "Settings" && name is "Packages" or "Diagnostics" or "Backups");
            button.Background = ColorOf(active ? "#FFFFFF" : "Transparent");
            button.Foreground = ColorOf(active ? "#E04F33" : "#52525B");
            button.BorderBrush = ColorOf(active ? "#E6E6E9" : "Transparent");
        }
        Heading.Text = Appearance.T(name switch { "Live" => "Running", "Runtime" => "Runtimes", "Output" => "Logs", "All" => "Applications", _ => name });
        Tools.Visibility = ViewTools.Visibility = Projects.Visibility = InCenter ? Visibility.Collapsed : Visibility.Visible;
        if (QuickServicesBorder != null) QuickServicesBorder.Visibility = !InCenter && QuickServices.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RuntimePanel.Visibility = InCenter ? Visibility.Visible : Visibility.Collapsed;
        if (InCenter) { CenterSearch.Clear(); CenterScroll.ScrollToTop(); _ = LoadCenter(); } else { revision++; _ = LoadQuickServices(); }
        ShowLogs(name == "Output");
        ApplyLayout();
        Refresh(current);
        Appearance.Refresh(this);
    }
    void ToggleLogs(object sender, RoutedEventArgs args)
    {
        if (page == "Output") SetPage("All");
        else ShowLogs(ConsolePanel.Visibility != Visibility.Visible);
    }
    void ShowLogs(bool visible)
    {
        ConsolePanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        LogButton.Content = Appearance.T(visible ? "Hide logs" : "Show logs");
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
        GridMode.Background = ColorOf(cards ? "#FEF2F0" : "#FFFFFF");
        ListMode.Background = ColorOf(cards ? "#FFFFFF" : "#FEF2F0");
    }
    void SelectProject(object s, SelectionChangedEventArgs e) => Update();
    void Filter(object s, TextChangedEventArgs e) => Refresh();
    void Safe(Action act) { try { act(); } catch (Exception e) { Notice.Error(this, e.Message); } }
    string? Pick() { var d = new Microsoft.Win32.OpenFolderDialog(); return d.ShowDialog(this) == true ? d.FolderName : null; }
    void Add(object s, RoutedEventArgs e) => Safe(() => { if (Pick() is string f) Configure(Project.Read(f)); });
    void Scan(object s, RoutedEventArgs e) => Safe(() =>
    {
        if (Pick() is not string f) return;
        var folders = Directory.EnumerateDirectories(f).Prepend(f).Where(Project.Supported).ToList();
        if (folders.Count == 0) Notice.Show("No manifests in this folder or its immediate children.");
        foreach (var x in folders)
        {
            var choice = Notice.Show(this, "Review " + x + "?", "Scan", MessageBoxButton.YesNoCancel);
            if (choice == MessageBoxResult.Cancel) break;
            if (choice == MessageBoxResult.Yes) Configure(Project.Read(x));
        }
    });
    void Edit(object s, RoutedEventArgs e) => Safe(() => Configure(Project.Read(Selected!.Folder), Selected));
    void Configure(Project p, Project? old = null)
    {
        if (old?.State is "Running" or "Starting" or "Stopping" or "Stop failed") throw new Exception("Stop the project before editing.");
        var panel = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window { Title = "Project settings", Background = Background, Foreground = Foreground, Icon = Icon, Owner = this, Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, MaxHeight = SystemParameters.WorkArea.Height - 30, ResizeMode = ResizeMode.NoResize };
        TextBlock Label(string txt) { var tb = new TextBlock { Text = txt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 9, 0, 5), FontWeight = FontWeights.Medium }; panel.Children.Add(tb); return tb; }
        TextBox Field(string title, string value) { Label(title); var box = new TextBox { Text = value, Padding = new Thickness(6) }; panel.Children.Add(box); return box; }

        panel.Children.Add(new TextBlock { Text = p.Folder, Foreground = ColorOf("#655B53"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        var name = Field("Project name", old?.Name ?? p.Name);
        var domain = Field("Local domain (.test)", old?.Domain ?? p.Domain);
        var aliases = Field("Additional .test domains (comma separated)", string.Join(", ", (old ?? p).Aliases));
        p.ProtectedEnvironment = new((old ?? p).ProtectedEnvironment);
        Label("Environment variables • encrypted for this Windows account");
        var keys = new ComboBox { IsEditable = true, ItemsSource = p.ProtectedEnvironment.Keys.ToList() };
        var secret = new PasswordBox { Padding = new Thickness(5) };
        panel.Children.Add(keys); panel.Children.Add(secret);
        var variables = new WrapPanel();
        panel.Children.Add(variables);
        foreach (var operation in new[] { "Set variable", "Remove variable" })
        {
            var button = new Button { Content = operation, Margin = new Thickness(0, 4, 6, 4) };
            variables.Children.Add(button);
            button.Click += (_, _) => Safe(() =>
            {
                var key = ProjectSecrets.Validate(keys.Text);
                if (operation == "Set variable")
                {
                    if (secret.Password.Length == 0) throw new IOException("Enter a value.");
                    p.ProtectedEnvironment[key] = ProjectSecrets.Seal(secret.Password);
                }
                else p.ProtectedEnvironment.Remove(key);
                keys.ItemsSource = p.ProtectedEnvironment.Keys.ToList(); keys.Text = ""; secret.Clear();
            });
        }
        var category = Field("Category (optional)", old?.Category ?? "");
        if ((old ?? p).Runtime == "PHP")
        {
            var limits = new Expander { Header = "PHP limits • this project only", Margin = new Thickness(0, 10, 0, 0) };
            var content = new StackPanel(); limits.Content = content; panel.Children.Add(limits);
            void Limit(string title, int? current, Action<int?> assign, int minimum)
            {
                content.Children.Add(new TextBlock { Text = title });
                var input = new TextBox { Text = current?.ToString() ?? "" };
                content.Children.Add(input);
                assign(current);
                input.TextChanged += (_, _) =>
                {
                    bool valid = int.TryParse(input.Text, out var v) && v >= minimum && v <= 1000000 && !(minimum == -1 && v == 0);
                    assign(valid ? v : null);
                    input.BorderBrush = input.Text == "" || valid ? System.Windows.Media.Brushes.Gray : System.Windows.Media.Brushes.Firebrick;
                };
            }
            Limit("Memory MB (-1 unlimited)", old?.MemoryMb, v => p.MemoryMb = v, -1);
            Limit("Upload MB", old?.UploadMb, v => p.UploadMb = v, 1);
            Limit("Execution seconds (0 unlimited)", old?.ExecutionSeconds, v => p.ExecutionSeconds = v, 0);
        }
        var portBox = Field("Preferred port (0 = Auto)", (old?.Port ?? p.Port).ToString());

        Label("Project type / stack");
        var detectedNodeFramework = !p.Native ? p.Framework : (old is { Native: false } ? old.Framework : "Node.js");
        var stackOptions = new List<(string Label, string Framework)>
        {
            ($"Node.js ({detectedNodeFramework})", detectedNodeFramework),
            ("PHP (built-in server)", "PHP"),
            ("Laravel (PHP)", "Laravel"),
            ("Static site (Nginx / Apache / Caddy)", "Static"),
            ("Django (Python)", "Django"),
            ("Go", "Go"),
            ("Rust", "Rust")
        };
        foreach (var x in Drivers.Current.Adapters.Where(x => x.Value.Run != ""))
            if (!stackOptions.Any(o => o.Framework.Equals(x.Key, StringComparison.OrdinalIgnoreCase)))
                stackOptions.Add(($"{x.Key} ({x.Value.Provider})", x.Key));
        var currentFramework = old?.Framework ?? p.Framework;
        var stackBox = new ComboBox { ItemsSource = stackOptions.Select(x => x.Label).ToList(), Padding = new Thickness(6) };
        int stackIdx = stackOptions.FindIndex(x => x.Framework.Equals(currentFramework, StringComparison.OrdinalIgnoreCase));
        stackBox.SelectedIndex = stackIdx >= 0 ? stackIdx : 0;
        panel.Children.Add(stackBox);

        var managerLabel = Label("Package manager");
        var manager = new ComboBox { IsEditable = true, ItemsSource = new[] { "npm", "pnpm", "yarn", "bun" }, Text = old?.Manager ?? p.Manager, Padding = new Thickness(6) };
        panel.Children.Add(manager);

        var scriptLabel = Label("Package script (dev server)");
        var serverScripts = p.Scripts.Where(Project.IsServerScript).ToArray();
        var script = new ComboBox { IsEditable = true, ItemsSource = serverScripts.Length > 0 ? serverScripts : p.Scripts, Text = old?.Script ?? p.Script, Padding = new Thickness(6) };
        panel.Children.Add(script);

        var runtimeLabel = Label("Runtime executable");
        var runtimeRow = new DockPanel();
        var browseBtn = new Button { Content = "Browse…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(6, 0, 0, 0) };
        DockPanel.SetDock(browseBtn, Dock.Right);
        var runtimeBox = new ComboBox { IsEditable = true, Padding = new Thickness(6) };
        runtimeRow.Children.Add(browseBtn);
        runtimeRow.Children.Add(runtimeBox);
        panel.Children.Add(runtimeRow);

        var noteLabel = new TextBlock { Foreground = ColorOf("#655B53"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), FontSize = 12 };
        panel.Children.Add(noteLabel);

        var allTools = Inventory.Scan();
        var displayToPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void SyncStackUi(bool initial = false)
        {
            var fw = stackOptions[Math.Max(0, stackBox.SelectedIndex)].Framework;
            bool isNative = Drivers.For(fw) != null || fw is "PHP" or "Laravel" or "Static" or "Django" or "Go" or "Rust";
            var vis = isNative ? Visibility.Collapsed : Visibility.Visible;
            managerLabel.Visibility = manager.Visibility = scriptLabel.Visibility = script.Visibility = vis;

            string rtName = Drivers.For(fw)?.Provider ?? fw switch { "Laravel" => "PHP", "Django" => "Python", "Static" => "Static", _ => isNative ? fw : "Node.js" };
            runtimeLabel.Text = fw == "Static" ? "Web server executable (Nginx, Apache or Caddy)" : isNative ? $"{rtName} version / executable" : "Node.js version / directory (blank uses PATH)";
            noteLabel.Text = isNative ? "Start runs trusted code using the selected runtime. PHP serves public/ (or project root). Go and Rust bind to HOST and PORT." : "Start executes the chosen package script and its hooks. Use trusted folders.";

            displayToPath.Clear();
            var matching = allTools.Where(t => fw == "Static" ? t.Name is "Nginx" or "Caddy" or "Apache" : t.Name == rtName).ToList();
            var items = new List<string>();
            if (!isNative) items.Add("");
            foreach (var t in matching)
            {
                var targetPath = isNative ? t.Path : System.IO.Path.GetDirectoryName(t.Path) ?? "";
                var label = $"{t.Display}  —  {targetPath}";
                if (displayToPath.TryAdd(label, targetPath)) items.Add(label);
            }
            runtimeBox.ItemsSource = items;

            if (initial)
            {
                var existing = isNative ? (old?.RuntimePath ?? p.RuntimePath) : (old?.NodeFolder ?? "");
                if (string.IsNullOrWhiteSpace(existing))
                {
                    var def = settings.GetDefault(rtName);
                    if (def != "") existing = isNative ? def : System.IO.Path.GetDirectoryName(def) ?? "";
                }
                var matchLabel = displayToPath.FirstOrDefault(kv => kv.Value.Equals(existing, StringComparison.OrdinalIgnoreCase)).Key;
                runtimeBox.Text = matchLabel ?? existing;
            }
            else
            {
                var def = settings.GetDefault(rtName);
                var defVal = def == "" ? "" : (isNative ? def : System.IO.Path.GetDirectoryName(def) ?? "");
                var matchLabel = displayToPath.FirstOrDefault(kv => kv.Value.Equals(defVal, StringComparison.OrdinalIgnoreCase)).Key;
                runtimeBox.Text = matchLabel ?? (items.FirstOrDefault(x => x != "") ?? "");
            }
        }

        browseBtn.Click += (_, _) =>
        {
            var fw = stackOptions[Math.Max(0, stackBox.SelectedIndex)].Framework;
            bool isNative = Drivers.For(fw) != null || fw is "PHP" or "Laravel" or "Static" or "Django" or "Go" or "Rust";
            if (isNative)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executable|*.exe" };
                if (dlg.ShowDialog(dialog) == true) runtimeBox.Text = dlg.FileName;
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog();
                if (dlg.ShowDialog(dialog) == true) runtimeBox.Text = dlg.FolderName;
            }
        };

        stackBox.SelectionChanged += (_, _) => SyncStackUi(false);
        SyncStackUi(true);

        var save = new Button { Style = (Style)FindResource("Primary"), Content = "Save project", Padding = new Thickness(10), Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(save);
        save.Click += (_, _) => Safe(() =>
        {
            var fw = stackOptions[Math.Max(0, stackBox.SelectedIndex)].Framework;
            if (!int.TryParse(portBox.Text.Trim(), out var parsedPort) || parsedPort < 0) throw new Exception("Enter 0 for Auto port or a valid port number.");
            p.Framework = fw;
            p.Name = name.Text.Trim();
            p.Domain = domain.Text.Trim().ToLowerInvariant();
            p.Aliases = aliases.Text.ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            p.Category = category.Text.Trim();
            p.Port = parsedPort;
            p.InGroup = old?.InGroup ?? false;

            var chosenRuntime = runtimeBox.Text.Trim();
            if (displayToPath.TryGetValue(chosenRuntime, out var mapped)) chosenRuntime = mapped;

            if (p.Native)
            {
                p.Manager = fw;
                p.Script = "serve";
                p.RuntimePath = chosenRuntime;
                p.NodeFolder = "";
            }
            else
            {
                p.Manager = manager.Text.Trim();
                p.Script = script.Text.Trim();
                p.NodeFolder = chosenRuntime;
                p.RuntimePath = "";
            }
            p.Check();
            if (p.Name == "" || catalog.Items.Any(x => x != old && (x.Domains.Intersect(p.Domains).Any() || x.Folder.Equals(p.Folder, StringComparison.OrdinalIgnoreCase)))) throw new Exception("Enter a unique domain and folder, and a non-empty name.");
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
        if (targets.Count == 0) { Notice.Show(this, "All projects are already active."); return; }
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
        if (canClose) { try { if (localPma is { HasExited: false }) localPma.Kill(true); localPma?.Dispose(); } catch { } mail.Dispose(); await proxy.Close(); Close(); }
        else { closing = false; IsEnabled = true; timer.Start(); Notice.Show(this, "Stop failed. Check project logs and retry."); }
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
        if (Notice.Show(this, "Stop and unregister " + p.Name + "? Files will be kept.", "Remove", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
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
