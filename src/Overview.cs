using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text.Json;
namespace Stark;

partial class Desktop
{
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    static string Local(string english, string arabic) => Appearance.Rtl ? arabic : english;
    sealed record ServicePing(string Name, bool Running, string Detail);
    sealed record Health(double Cpu, double Memory, double Disk, string Drive, int Ports, string Details, List<ServicePing> Services);
    static async Task<Health> HealthReport(LocalMail localMail)
    {
        GetSystemTimes(out var i, out var k, out var u);
        await Task.Delay(550);
        GetSystemTimes(out var idle, out var kernel, out var user);
        var total = kernel - k + user - u;
        var mem = new Microsoft.VisualBasic.Devices.ComputerInfo();
        var listeners = await Listener.Read();
        var ports = listeners.Where(x => x.Network == "TCP").Select(x => x.Port).Distinct().Order().ToArray();
        var drive = new DriveInfo(System.IO.Path.GetPathRoot(Inventory.Home)!);
        var tools = Inventory.Scan();
        var services = new List<ServicePing>();
        foreach (var db in Inventory.Databases().Where(d => d.Supported))
        {
            var match = Postgres.Endpoint(db, listeners);
            bool up = Postgres.MatchesEngine(db, match);
            var label = db.Type switch { "postgresql" => "PostgreSQL", "mysql" => "MySQL", "redis" => "Redis", _ => db.Type };
            services.Add(new(label, up, ":" + db.Port));
        }
        if (File.Exists(LocalMail.Binary))
            services.Add(new("Mailpit", localMail.Ready, localMail.Ready ? ":" + localMail.Smtp : ""));
        bool dockerUp = false;
        string dockerVer = "";
        try
        {
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
            dockerVer = await ContainerEngine.Invoke(["version", "--format", "{{.Server.Version}}"], cts.Token);
            dockerUp = !string.IsNullOrWhiteSpace(dockerVer);
        }
        catch { }
        services.Add(new("Docker", dockerUp, dockerUp ? "v" + dockerVer : ""));

        var report = Local("Runtime inventory", "بيئات التشغيل المثبتة") + "\n" +
            string.Join("\n", tools.Select(t => t.Display + "    " + t.Path)) + "\n\nTCP\n" + string.Join(", ", ports);
        return new(Math.Clamp(1 - (idle - i) / (double)Math.Max(total, 1), 0, 1),
            1 - mem.AvailablePhysicalMemory / (double)mem.TotalPhysicalMemory,
            1 - drive.AvailableFreeSpace / (double)drive.TotalSize, drive.Name, ports.Length, report, services);
    }

    void Overview(object sender, RoutedEventArgs args)
    {
        var layout = new DockPanel { Margin = new Thickness(24) };
        var win = new Window { Title = "Stark Control   /   Dashboard", Width = 980, Height = 740, MinWidth = 620, MinHeight = 520, MaxHeight = SystemParameters.WorkArea.Height - 24, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout };
        void Top(UIElement element) { DockPanel.SetDock(element, Dock.Top); layout.Children.Add(element); }
        var title = new TextBlock { Text = "Dashboard", FontSize = 24, FontWeight = FontWeights.SemiBold };
        Top(title);
        var summary = new TextBlock { Margin = new Thickness(0, 5, 0, 14), TextWrapping = TextWrapping.Wrap };
        summary.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Top(summary);

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(-4, 0, -4, 10) };
        Top(grid);
        Action<string, double> Meter(string tint)
        {
            var box = new StackPanel();
            var label = new TextBlock { FontSize = 12.5 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            var number = new TextBlock { FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 8) };
            var bar = new ProgressBar { Height = 6, Maximum = 1, Foreground = ColorOf(tint), BorderThickness = new Thickness(0) };
            bar.SetResourceReference(Control.BackgroundProperty, "BorderSubtle");
            box.Children.Add(label); box.Children.Add(number); box.Children.Add(bar);
            var card = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(15), Margin = new Thickness(4), Child = box, BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "BgCard");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
            grid.Children.Add(card);
            return (text, value) => { label.Text = text; number.Text = value.ToString("P0"); bar.Value = value; };
        }
        var cpu = Meter("#268C82"); var ram = Meter("#6485D0"); var disk = Meter("#C37048");

        var servicesStrip = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        Top(servicesStrip);

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        Top(actions);
        var body = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(14), FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FlowDirection = FlowDirection.LeftToRight };
        body.SetResourceReference(Control.BackgroundProperty, "BgCard");
        body.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        layout.Children.Add(body);

        void ButtonFor(string label, Action task, bool primary = false)
        {
            var b = new Button { Content = label, Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 6) };
            if (primary) b.Style = (Style)FindResource("Primary");
            actions.Children.Add(b); b.Click += (_, _) => Safe(task);
        }

        int revision = 0;
        bool refreshing = false;
        bool health = true;
        async void RefreshReport()
        {
            if (refreshing) return;
            refreshing = true;
            try
            {
                var report = await Task.Run(() => HealthReport(mail));
                if (!win.IsVisible) return;
                cpu(Local("Processor", "المعالج"), report.Cpu);
                ram(Local("Memory", "الذاكرة"), report.Memory);
                disk(Local("Disk", "القرص") + " " + report.Drive, report.Disk);

                servicesStrip.Children.Clear();
                foreach (var svc in report.Services)
                {
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), Fill = ColorOf(svc.Running ? "#1F6E4A" : "#857B72") });
                    sp.Children.Add(new TextBlock { Text = svc.Name, FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 5, 0) });
                    var statusText = svc.Running ? (svc.Detail == "" ? Local("Running", "يعمل") : svc.Detail) : Local("Stopped", "متوقف");
                    var st = new TextBlock { Text = statusText, FontSize = 11.5, FontFamily = svc.Detail.StartsWith(':') || svc.Detail.StartsWith('v') ? new FontFamily("Consolas") : FontFamily };
                    st.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                    sp.Children.Add(st);
                    var chip = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 6), BorderThickness = new Thickness(1), Child = sp };
                    chip.SetResourceReference(Border.BackgroundProperty, "BgCard");
                    chip.SetResourceReference(Border.BorderBrushProperty, svc.Running ? "SuccessBrush" : "BorderSubtle");
                    servicesStrip.Children.Add(chip);
                }

                var running = catalog.Items.Where(p => p.State == "Running").ToArray();
                summary.Text = Local($"{running.Length} of {catalog.Items.Count} applications running   •   {report.Ports} listening TCP ports",
                    $"{running.Length} من {catalog.Items.Count} تطبيقات قيد التشغيل   •   {report.Ports} منفذ TCP مستخدم") + "   •   " + DateTime.Now.ToShortTimeString();
                if (health) body.Text = string.Join("\n", running.Select(p => p.Domain + "  " + p.Address)) + "\n" + report.Details;
            }
            catch (Exception ex) { if (health) body.Text = ex.Message; }
            finally { refreshing = false; }
        }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timer.Tick += (_, _) => RefreshReport();
        void OnTheme() { if (win.IsVisible) win.Dispatcher.InvokeAsync(RefreshReport); }
        Appearance.Changed += OnTheme;
        win.Closed += (_, _) => { timer.Stop(); Appearance.Changed -= OnTheme; };
        win.Loaded += (_, _) => { RefreshReport(); timer.Start(); };

        ButtonFor("Appearance", () => { Appearance.Choose(win, settings); RefreshReport(); }, true);
        ButtonFor("System health", () => { health = true; revision++; RefreshReport(); });
        ButtonFor("Services & containers", () => { win.Close(); Containers(sender, args); });
        ButtonFor("Create project", () => { win.Close(); DriverTools(CreateProject, args); });
        ButtonFor("Windows services", async () =>
        {
            health = false; int id = ++revision;
            body.Text = Local("Reading Windows services…", "جارٍ قراءة خدمات Windows…");
            try
            {
                var list = await Commands.Run(System.IO.Path.Combine(Environment.SystemDirectory, "sc.exe"), "query", "type=", "service", "state=", "all", "bufsize=", "262144");
                if (id == revision) body.Text = list;
            }
            catch (Exception ex) { if (id == revision) body.Text = ex.Message; }
        });
        ButtonFor("Notifications", () => { health = false; revision++; body.Text = Notice.History.Count == 0 ? Appearance.T("No notifications this session.") : string.Join("\n\n", Notice.History); });
        ButtonFor("Drivers", () => { win.Close(); DriverTools(sender, args); });
        ButtonFor("Export report", () =>
        {
            var reportText = health ? body.Text : null;
            if (reportText == null || refreshing) { Notice.Show(win, "Open System health and wait for the report before exporting."); return; }
            if (Notice.Show(win, "Include local paths and project names? Choose No for a summary without them.", "Report", MessageBoxButton.YesNoCancel) is var answer)
            {
                if (answer == MessageBoxResult.Cancel) return;
                if (answer == MessageBoxResult.No) reportText = summary.Text;
            }
            if (Notice.Show(win, reportText, "Review export", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var save = new Microsoft.Win32.SaveFileDialog { FileName = "stark-report.txt", Filter = "Report|*.txt" };
            if (save.ShowDialog(win) == true) { File.WriteAllText(save.FileName, reportText); Notice.Toast(win, "Report exported"); }
        });
        ButtonFor("Share profiles", () =>
        {
            var save = new Microsoft.Win32.SaveFileDialog { FileName = "stark-profiles.json", Filter = "Profiles|*.json" };
            if (save.ShowDialog(win) == true)
            {
                File.WriteAllText(save.FileName, JsonSerializer.Serialize(catalog.Items.Select(p => new { p.Name, p.Domain, p.Aliases, p.Port, p.Framework, p.Script, p.Manager }), new JsonSerializerOptions { WriteIndented = true }));
                Notice.Toast(win, Local("Profiles exported without paths or environment variables", "تم تصدير الإعدادات بدون المسارات أو متغيرات البيئة"));
            }
        });
        ButtonFor("JSON formatter", () =>
        {
            var editor = new TextBox { AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FlowDirection = FlowDirection.LeftToRight, Padding = new Thickness(10) };
            var format = new Button { Content = "Format JSON", Style = (Style)FindResource("Primary"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 10) };
            var box = new DockPanel { Margin = new Thickness(16) }; DockPanel.SetDock(format, Dock.Top); box.Children.Add(format); box.Children.Add(editor);
            var dialog = new Window { Owner = win, Title = "JSON", Content = box, Width = 580, Height = 470, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            format.Click += (_, _) => { try { using var doc = JsonDocument.Parse(editor.Text); editor.Text = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true }); } catch (JsonException ex) { Notice.Error(dialog, ex.Message); } };
            dialog.ShowDialog();
        });
        win.ShowDialog();
    }
}
