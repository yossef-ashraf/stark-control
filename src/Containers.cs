using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
namespace Stark;

sealed record ServiceTemplate(string Image, int Port, string Data, string? Password = null);
partial class Desktop
{
    internal static string LoopbackBinding(string binding)
    {
        if (!Regex.IsMatch(binding, @"\A127\.0\.0\.1:\d{1,5}\z") || int.Parse(binding.Split(':')[1]) is < 1 or > 65535)
            throw new IOException("No unique local port mapping.");
        return binding;
    }
    internal static bool ValidImage(string name) =>
        Regex.IsMatch(name, @"\A[a-z0-9][a-z0-9./_-]*(?::[A-Za-z0-9_.-]+(?:@sha256:[a-f0-9]{64})?|@sha256:[a-f0-9]{64})\z");
    static readonly HashSet<string> WebServiceTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        "Adminer", "phpMyAdmin", "Mailpit", "Grafana", "Prometheus", "Meilisearch", "Nginx", "Caddy", "Apache"
    };

    void Containers(object sender, RoutedEventArgs args) => Safe(() =>
    {
        using var stream = typeof(Desktop).Assembly.GetManifestResourceStream("StarkControl.Services.json")!;
        var templates = JsonSerializer.Deserialize<Dictionary<string, ServiceTemplate>>(stream)!;
        var extra = System.IO.Path.Combine(Inventory.Home, "services.json");
        if (File.Exists(extra)) foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, ServiceTemplate>>(File.ReadAllText(extra))!) templates[pair.Key] = pair.Value;

        var panel = new StackPanel { Margin = new Thickness(24) };
        var win = new Window
        {
            Owner = this,
            Title = "Services   /   Containers",
            Width = 880,
            Height = 750,
            MaxHeight = SystemParameters.WorkArea.Height - 24,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        // Top live Docker status banner
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var engineDot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), Fill = ColorOf("#857B72") };
        var engineText = new TextBlock { Text = Local("Checking Docker Desktop engine…", "جارٍ فحص محرك Docker Desktop…"), FontWeight = FontWeights.SemiBold, FontSize = 13 };
        statusRow.Children.Add(engineDot);
        statusRow.Children.Add(engineText);
        var banner = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 14), BorderThickness = new Thickness(1), Child = statusRow };
        banner.SetResourceReference(Border.BackgroundProperty, "BgCard");
        banner.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
        panel.Children.Add(banner);

        void Label(string text)
        {
            var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 5), FontWeight = FontWeights.Medium };
            panel.Children.Add(tb);
        }
        Label("Docker Desktop • Linux containers • local engine only");
        var type = new ComboBox { ItemsSource = templates.Keys.Order().ToArray(), Padding = new Thickness(7) };
        panel.Children.Add(type);
        TextBox Field(string caption)
        {
            Label(caption);
            var field = new TextBox { Padding = new Thickness(7), FlowDirection = FlowDirection.LeftToRight };
            panel.Children.Add(field);
            return field;
        }
        var name = Field("Instance name");
        var image = Field("Image and version");
        var port = Field("Loopback port");
        var secret = new PasswordBox { Padding = new Thickness(7) };
        var hint = new TextBlock { Text = "Database password • visible to Docker administrators", Margin = new Thickness(0, 10, 0, 5), FontWeight = FontWeights.Medium };
        panel.Children.Add(hint); panel.Children.Add(secret);

        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 12) };
        panel.Children.Add(buttons);
        var result = new TextBox
        {
            IsReadOnly = true,
            Height = 190,
            Padding = new Thickness(10),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FlowDirection = FlowDirection.LeftToRight,
            FontFamily = new System.Windows.Media.FontFamily("Consolas")
        };
        panel.Children.Add(result);

        ServiceTemplate Template() => templates[(string)type.SelectedItem];
        Button? openUiBtn = null;
        type.SelectionChanged += (_, _) =>
        {
            var key = (string)type.SelectedItem;
            name.Text = key.ToLowerInvariant();
            image.Text = Template().Image;
            port.Text = (key.Equals("phpMyAdmin", StringComparison.OrdinalIgnoreCase) ? 8081 : Template().Port < 1024 ? 8080 : Template().Port).ToString();
            secret.Clear();
            secret.Visibility = hint.Visibility = Template().Password == null ? Visibility.Collapsed : Visibility.Visible;
            if (openUiBtn != null) openUiBtn.Visibility = WebServiceTemplates.Contains(key) ? Visibility.Visible : Visibility.Collapsed;
        };
        type.SelectedItem = "Redis";

        CancellationTokenSource? active = null;
        var cancel = new Button { Content = "Cancel", IsEnabled = false, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(cancel);
        win.Closed += (_, _) => active?.Cancel();
        cancel.Click += (_, _) => active?.Cancel();

        async Task CheckEngine()
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var v = await ContainerEngine.Invoke(["version", "--format", "{{.Server.Version}}"], cts.Token);
                if (!win.IsVisible) return;
                engineDot.Fill = ColorOf("#1F6E4A");
                engineText.Text = Local($"Docker Desktop ready (v{v}) · {templates.Count} service templates available", $"محرك Docker Desktop جاهز (v{v}) · يتوفر {templates.Count} قالب خدمة");
            }
            catch
            {
                if (!win.IsVisible) return;
                engineDot.Fill = ColorOf("#B13932");
                engineText.Text = Local($"Docker Desktop stopped · click Start Docker ({templates.Count} templates)", $"محرك Docker Desktop متوقف · اضغط تشغيل Docker ({templates.Count} قالب)");
            }
        }
        win.Loaded += (_, _) => _ = CheckEngine();

        Task<string> Docker(params string[] argv) => ContainerEngine.Invoke(argv, active!.Token);
        Button Add(string caption, Func<Task<string>> action, bool primary = false)
        {
            var button = new Button { Content = caption, Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 6, 6) };
            if (primary) button.Style = (Style)FindResource("Primary");
            buttons.Children.Add(button);
            button.Click += async (_, _) =>
            {
                active = new();
                buttons.IsEnabled = type.IsEnabled = name.IsEnabled = image.IsEnabled = port.IsEnabled = secret.IsEnabled = false;
                cancel.IsEnabled = true;
                result.Text = Appearance.T("Working…");
                try { var output = await action(); result.Text = output == "" ? "✓" : output; }
                catch (Exception ex)
                {
                    var message = ex.Message;
                    if (win.IsVisible && (active.IsCancellationRequested || ex is OperationCanceledException || message.StartsWith("Docker client stopped")))
                    {
                        using var probe = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        try
                        {
                            var current = await ContainerEngine.Owned(Instance(), probe.Token);
                            message += "\nEngine state: " + await ContainerEngine.Invoke(["inspect", "--format", "{{.State.Status}}", current], probe.Token);
                        }
                        catch { message += "\nNo verified state. Check Docker before retrying."; }
                    }
                    result.Text = message;
                    if (win.IsVisible) Notice.Error(win, message);
                }
                finally
                {
                    active.Dispose(); active = null;
                    buttons.IsEnabled = type.IsEnabled = name.IsEnabled = image.IsEnabled = port.IsEnabled = secret.IsEnabled = true;
                    cancel.IsEnabled = false;
                    _ = CheckEngine();
                }
            };
            return button;
        }
        string Instance() => Regex.IsMatch(name.Text, @"\A[a-z0-9][a-z0-9-]{0,47}\z") ? "stark-" + name.Text : throw new IOException("Use lowercase letters, digits and hyphens.");
        Task<string> Owned() => ContainerEngine.Owned(Instance(), active!.Token);

        Add("Start Docker", async () => { await Docker("desktop", "start", "--timeout", "150"); return await Docker("version", "--format", "{{.Server.Version}}"); });
        Add("Discover", () => Docker("ps", "-a", "--format", "{{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}"));
        Add("Compose", () => Docker("compose", "ls"));
        Add("Resources", () => Docker("stats", "--no-stream", "--format", "{{.Name}}\t{{.CPUPerc}}\t{{.MemUsage}}"));
        Add("Create", async () =>
        {
            var id = Instance(); var t = Template();
            if (!ValidImage(image.Text) ||
                !int.TryParse(port.Text, out var n) || n is < 1024 or > 65535 || Inventory.PortBusy(n) ||
                t.Port is < 1 or > 65535 || !Regex.IsMatch(t.Data, @"\A/[a-zA-Z0-9/_-]+\z"))
                throw new IOException("Check image, volume path and available port.");
            if (t.Password != null && (t.Password is not ("POSTGRES_PASSWORD" or "MYSQL_ROOT_PASSWORD" or "MARIADB_ROOT_PASSWORD") || secret.Password.Length < 12))
                throw new IOException("Enter a database password of at least 12 characters.");
            if (!Confirm($"Run {image.Text} as {id} on 127.0.0.1:{n}? Docker will retain volume {id}-data. Use trusted images only.")) return "Cancelled";
            var command = new List<string> { "run", "-d", "--name", id, "--label", "stark.control=managed", "-p", $"127.0.0.1:{n}:{t.Port}", "-v", id + "-data:" + t.Data };
            if (type.SelectedItem as string == "Mailpit")
            {
                if (n == 1025 || Inventory.PortBusy(1025)) throw new IOException("SMTP 1025 is busy. Choose another port in Compose.");
                command.AddRange(["-p","127.0.0.1:1025:1025"]);
            }
            if (image.Text.Contains("phpmyadmin", StringComparison.OrdinalIgnoreCase))
            {
                command.AddRange(["--add-host=host.docker.internal:host-gateway", "-e", "PMA_ARBITRARY=1", "-e", "PMA_HOST=host.docker.internal"]);
            }
            if (t.Password != null) command.AddRange(["--env", t.Password]);
            command.Add(image.Text);
            var pwd = secret.Password; secret.Clear();
            var container = await ContainerEngine.Invoke(command.ToArray(), active!.Token, t.Password, pwd, line => Dispatcher.InvokeAsync(() => result.Text = line));
            var imageId = await Docker("inspect", "--format", "{{.Image}}", container);
            return $"127.0.0.1:{n}\n{container}\n{imageId}" + (type.SelectedItem as string == "Mailpit" ? "\nSMTP 127.0.0.1:1025" : "");
        }, true);
        Add("Health", async () => await Docker("inspect", "--format", "{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{end}} {{json .NetworkSettings.Ports}}", await Owned()));
        Add("Logs", async () => await Docker("logs", "--tail", "100", await Owned()));
        foreach (var verb in new[] { "start", "stop", "restart", "rm" })
            Add(verb == "rm" ? "Remove" : char.ToUpper(verb[0]) + verb[1..], async () =>
            {
                var id = await Owned();
                if (!Confirm($"{verb} {Instance()}? The data volume will be retained.")) return "Cancelled";
                return await Docker(verb, id);
            });
        async Task<string> Address()
        {
            var id = await Owned();
            var binding = await Docker("port", id, Template().Port + "/tcp");
            return LoopbackBinding(binding);
        }
        openUiBtn = Add("Open UI ↗", async () =>
        {
            var url = "http://" + await Address() + "/";
            Shell(url);
            return "Opened " + url;
        });
        openUiBtn.Visibility = WebServiceTemplates.Contains((string)type.SelectedItem) ? Visibility.Visible : Visibility.Collapsed;
        Add("Copy Address", async () =>
        {
            var addr = await Address();
            Clipboard.SetText(addr);
            Notice.Toast(win, addr);
            return addr;
        });

        Label("Removal keeps named volumes. Use the instance name without the stark- prefix.");
        win.ShowDialog();
    });
}
