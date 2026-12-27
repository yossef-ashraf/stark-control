using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Security.Cryptography;
using Microsoft.Win32;
namespace Stark;
partial class Desktop
{
#if DEBUG
    internal async void VerifyPanels(object? sender, EventArgs e)
    {
        ContentRendered -= VerifyPanels;
        var report = new List<string>();
        try
        {
            foreach (var name in new[] { "Runtime", "Databases", "Ports", "DNS & HTTPS", "Mail", "Packages", "Diagnostics", "Backups" })
            {
                SetPage(name);
                await LoadCenter();
                UpdateLayout();
                if (Results.Children.Count == 0 || Results.Children.OfType<Border>().Any(r => ((string)r.Tag).StartsWith("Check failed"))) throw new IOException("Check " + name);
                CenterSearch.Text = "NoMatchingEntryForThisCheck";
                if (Results.Children.OfType<Border>().Any(r => r.Visibility == Visibility.Visible)) throw new IOException("Filter " + name);
                CenterSearch.Clear(); report.Add(name + " passed");
            }
            SetPage("All"); report.Add("PASS");
        }
        catch (Exception ex) { report.Add(ex.Message); }
        File.WriteAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "check-ui.txt"), report);
        Close();
    }
#endif
    readonly LocalMail mail = new();
    readonly Postgres postgres = new();
    readonly AppSettings settings = AppSettings.Load();
    bool InCenter => page is not ("All" or "Live" or "Output");
    string centerSummary = "";
    int revision;
    bool changing;
    static void Shell(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    void Warp(object sender, RoutedEventArgs e) => Safe(() =>
    {
        using var entry = Registry.ClassesRoot.OpenSubKey("warp");
        if (entry?.GetValue("URL Protocol") == null) throw new IOException("Warp URI handler unavailable. Use Terminal instead.");
        Shell("warp://action/new_tab?path=" + Uri.EscapeDataString(Selected!.Folder));
    });
    void ReloadCenter(object sender, RoutedEventArgs e) => _ = LoadCenter();
    void RefreshQuickServices(object sender, RoutedEventArgs e) => _ = LoadQuickServices();
    void FilterCenter(object sender, TextChangedEventArgs e)
    {
        if (Results == null) return;
        CenterHint.Visibility = CenterSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var child in Results.Children)
        {
            if (child is Border group)
                group.Visibility = ((string)group.Tag).Contains(CenterSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            else if (child is TextBlock header)
                header.Visibility = string.IsNullOrWhiteSpace(CenterSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
    }
    void SectionHeader(string title)
    {
        Results.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = ColorOf("#776358"),
            Margin = new Thickness(2, Results.Children.Count == 0 ? 0 : 14, 0, 6)
        });
    }
    WrapPanel Row(string title, string description)
    {
        var content = new DockPanel();
        var card = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        card.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        card.Children.Add(new TextBlock { Text = description, Foreground = ColorOf("#655B53"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var buttons = new WrapPanel { MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right); content.Children.Add(buttons); content.Children.Add(card);
        Results.Children.Add(new Border { Tag = title + " " + description, Background = ColorOf("#FFFDF9"), CornerRadius = new CornerRadius(9), BorderBrush = ColorOf("#E4DCD2"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(16, 12, 16, 12), Child = content });
        return buttons;
    }
    void ActionButton(WrapPanel row, string label, Func<Task> action, bool primary = false)
    {
        var b = new Button { Content = label, Margin = new Thickness(7, 3, 0, 3), Padding = new Thickness(11, 5, 11, 5) };
        if (primary) b.Style = (Style)FindResource("Primary");
        b.Click += async (_, _) =>
        {
            if (changing) return;
            changing = true; b.IsEnabled = false; b.Content = "Working…";
            try { await action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Stark Dev"); }
            finally
            {
                changing = false; b.IsEnabled = true; b.Content = label;
                if (primary && !closing)
                {
                    if (InCenter) await LoadCenter();
                    await LoadQuickServices();
                }
            }
        }; row.Children.Add(b);
    }
    void LinkButton(WrapPanel row, string label, string path) => ActionButton(row, label, () => { Shell(path); return Task.CompletedTask; });
    bool Confirm(string message) => MessageBox.Show(this, message, "Stark Dev", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    async Task LoadQuickServices()
    {
        if (QuickServices == null || closing) return;
        try
        {
            var instances = Inventory.Databases().Where(d => d.Supported).ToList();
            var ports = await Listener.Read();
            if (closing) return;
            QuickServices.Children.Clear();
            foreach (var db in instances)
            {
                var listener = ports.FirstOrDefault(r => r.Port == db.Port && r.Network == "TCP" && r.Address.StartsWith("127.0.0.1:")) ?? ports.FirstOrDefault(r => r.Port == db.Port && r.Network == "TCP");
                bool running = Postgres.MatchesEngine(db, listener);
                bool busy = listener != null;
                var pill = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                pill.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), Fill = ColorOf(running ? "#23704F" : busy ? "#B86B52" : "#A3998F") });
                var label = db.Type switch { "postgresql" => "PostgreSQL", "mysql" => "MySQL", "redis" => "Redis", _ => db.Type };
                pill.Children.Add(new TextBlock { Text = $"{label} :{db.Port}", FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });

                var toggle = new Button
                {
                    Content = running ? "Stop" : "Start",
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 0, 4, 0),
                    FontSize = 11.5,
                    IsEnabled = running || !busy
                };
                if (!running && !busy) toggle.Style = (Style)FindResource("Primary");
                toggle.Click += async (_, _) =>
                {
                    if (changing) return;
                    changing = true; toggle.IsEnabled = false; toggle.Content = "…";
                    try
                    {
                        if (running)
                        {
                            if (Confirm($"Stop {label} ({db.Name}) on :{db.Port}?")) await postgres.Stop(db, allowVerifiedExternal: true);
                        }
                        else
                        {
                            await postgres.Start(db);
                        }
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Stark Dev"); }
                    finally { changing = false; await LoadQuickServices(); if (page == "Databases") await LoadCenter(); }
                };
                pill.Children.Add(toggle);

                if (running)
                {
                    var tp = new Button { Content = "TablePlus ↗", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0), FontSize = 11.5, ToolTip = "Open in TablePlus" };
                    tp.Click += (_, _) => Safe(() => Commands.OpenTablePlus(db));
                    pill.Children.Add(tp);
                }

                QuickServices.Children.Add(new Border
                {
                    Background = ColorOf("#FFFDF9"),
                    BorderBrush = ColorOf(running ? "#C9DEC8" : "#E4DCD2"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 0, 8, 6),
                    Child = pill
                });
            }

            if (File.Exists(LocalMail.Binary))
            {
                var mp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                mp.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), Fill = ColorOf(mail.Ready ? "#23704F" : "#A3998F") });
                mp.Children.Add(new TextBlock { Text = mail.Ready ? $"Mailpit :{mail.Smtp}" : "Mailpit", FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                var mBtn = new Button { Content = mail.Active ? "Stop" : "Start", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 0), FontSize = 11.5 };
                if (!mail.Active) mBtn.Style = (Style)FindResource("Primary");
                mBtn.Click += async (_, _) =>
                {
                    if (changing) return;
                    changing = true; mBtn.IsEnabled = false; mBtn.Content = "…";
                    try
                    {
                        if (mail.Active) mail.Dispose();
                        else await mail.Start();
                    }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Stark Dev"); }
                    finally { changing = false; await LoadQuickServices(); if (page == "Mail") await LoadCenter(); }
                };
                mp.Children.Add(mBtn);
                if (mail.Ready)
                {
                    var inbox = new Button { Content = "Inbox ↗", Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0), FontSize = 11.5 };
                    inbox.Click += (_, _) => Safe(() => Shell(mail.Url));
                    mp.Children.Add(inbox);
                }
                QuickServices.Children.Add(new Border
                {
                    Background = ColorOf("#FFFDF9"),
                    BorderBrush = ColorOf(mail.Ready ? "#C9DEC8" : "#E4DCD2"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 0, 8, 6),
                    Child = mp
                });
            }

            QuickServicesBorder.Visibility = !InCenter && QuickServices.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch { }
    }

    async Task LoadCenter()
    {
        int token = ++revision;
        Results.Children.Clear(); centerSummary = "Checking local resources…"; Update();
        try
        {
            var ports = page is "Ports" or "Databases" or "Diagnostics" ? await Listener.Read() : [];
            if (token != revision) return;
            switch (page)
            {
                case "Runtime":
                    centerSummary = "Manage PHP, Node.js, web servers & toolchains · set defaults or assign directly to projects";
                    var tools = await Task.Run(Inventory.Scan);
                    if (token != revision) return;
                    var groups = new (string Header, string[] Names)[]
                    {
                        ("PHP", ["PHP", "Composer", "Laravel"]),
                        ("Node.js & Package Managers", ["Node.js", "npm", "pnpm", "Yarn", "Bun"]),
                        ("Web Servers", ["Nginx", "Apache", "Caddy"]),
                        ("Other Languages", ["Go", "Rust", "rustup", "Python", ".NET", "Java"]),
                        ("Database Engines & Tools", ["postgres", "mysqld", "mariadbd", "mongod", "redis-server", "valkey-server", "memcached", "TablePlus", "Warp", "Mailpit", "Git"])
                    };
                    foreach (var (header, names) in groups)
                    {
                        var matched = tools.Where(t => names.Contains(t.Name)).ToList();
                        if (matched.Count == 0) continue;
                        SectionHeader(header);
                        foreach (var t in matched)
                        {
                            bool canDefault = t.Name is "PHP" or "Node.js" or "Go" or "Rust" or "Python" or "Nginx" or "Apache" or "Caddy";
                            bool isDef = canDefault && settings.GetDefault(t.Name).Equals(t.Path, StringComparison.OrdinalIgnoreCase);
                            var title = t.Display + (isDef ? "   ★ Default" : "");
                            var row = Row(title, t.Path);
                            if (canDefault && !isDef)
                            {
                                ActionButton(row, "Set default", () =>
                                {
                                    settings.SetDefault(t.Name, t.Path);
                                    return Task.CompletedTask;
                                }, true);
                            }
                            if (t.Name == "PHP")
                            {
                                ActionButton(row, "php.ini", async () =>
                                {
                                    var (ini, _) = await Commands.InspectPhp(t.Path);
                                    if (string.IsNullOrEmpty(ini) || !File.Exists(ini)) throw new IOException("No loaded php.ini found for this PHP binary.");
                                    Shell(ini);
                                });
                                ActionButton(row, "Extensions", async () =>
                                {
                                    var (ini, mods) = await Commands.InspectPhp(t.Path);
                                    ShowTextDialog($"PHP {t.Version} ({t.Source})", $"Executable: {t.Path}\nLoaded php.ini: {(ini == "" ? "(none)" : ini)}\n\nLoaded Modules:\n{mods}");
                                });
                            }
                            if (canDefault && catalog.Items.Count > 0)
                            {
                                ActionButton(row, "Assign…", () => { AssignRuntimeToProject(t); return Task.CompletedTask; });
                            }
                            LinkButton(row, "Folder", System.IO.Path.GetDirectoryName(t.Path)!);
                        }
                    }
                    var missing = new[] { "PHP", "Node.js", "Go", "Rust", "Python", "Nginx", "Apache", "Caddy" }.Where(n => !tools.Any(t => t.Name == n)).ToList();
                    if (missing.Count > 0)
                    {
                        SectionHeader("Not Detected");
                        foreach (var name in missing) Row(name, "Not detected in known locations. See Packages for official download links.");
                    }
                    break;
                case "Packages":
                    centerSummary = "Official download pages · opening a page does not install software";
                    foreach (var (name, url) in new[] { ("PHP", "windows.php.net/download/"), ("Composer", "getcomposer.org/download/"), ("Node.js", "nodejs.org/en/download"), ("Go", "go.dev/dl/"), ("Rust", "rustup.rs/"), ("Python", "www.python.org/downloads/windows/"), ("TablePlus", "tableplus.com/download"), ("Mailpit", "github.com/axllent/mailpit/releases/tag/v1.35.1"), ("Warp", "www.warp.dev/download"), ("Caddy", "caddyserver.com/download"), ("Nginx", "nginx.org/en/download.html"), ("Apache", "httpd.apache.org/download.cgi") })
                        LinkButton(Row(name, url), "Download page ↗", "https://" + url);
                    break;
                case "Ports":
                    centerSummary = ports.Count + " TCP listeners and UDP endpoints · filter by port, process or PID";
                    foreach (var r in ports) Row(r.Network + "   " + r.Address + "    ·    " + r.Owner + "    PID " + r.Pid, r.Image == "" ? "Executable path unavailable" : r.Image);
                    break;
                case "Databases":
                    centerSummary = "DBngin databases · Start/Stop PostgreSQL, MySQL & Redis · Open directly in TablePlus or CLI";
                    var instances = Inventory.Databases();
                    if (instances.Count == 0) Row("No DBngin instances", "No local engines registered in DBEngines.json.");
                    foreach (var db in instances) DatabaseRow(db, ports);
                    break;
                case "Mail":
                    centerSummary = "Temporary loopback capture · no SMTP relay · stopping clears messages";
                    var capture = Row(mail.Ready ? "Listening   ·   127.0.0.1:" + mail.Smtp : "Mailpit   ·   " + (mail.Active ? "Starting" : "Stopped"), mail.Ready ? mail.Url : LocalMail.Binary);
                    if (mail.Active)
                    {
                        ActionButton(capture, "Stop capture", () => { if (Confirm("Stop Mailpit and clear the temporary inbox?")) mail.Dispose(); return Task.CompletedTask; }, true);
                        if (!mail.Ready) break;
                        ActionButton(capture, "Send local test", mail.Test, true); LinkButton(capture, "Open inbox ↗", mail.Url);
                        ActionButton(capture, "Copy SMTP settings", () => { Clipboard.SetText("MAIL_HOST=127.0.0.1\nMAIL_PORT=" + mail.Smtp); return Task.CompletedTask; });
                        var subjects = await mail.Inbox();
                        if (token != revision) return;
                        if (subjects.Length == 0) Row("Inbox is empty", "Point your development SMTP client at the listener above.");
                        foreach (var s in subjects) Row(s, "Captured locally");
                    }
                    else if (File.Exists(LocalMail.Binary)) ActionButton(capture, "Start capture", mail.Start, true);
                    else Row("Install Mailpit 1.35.1 x64", "Extract the verified Windows binary to the path above.");
                    break;
                case "DNS & HTTPS":
                    bool caTrusted = LocalCa.IsTrusted();
                    centerSummary = caTrusted ? "Local Dev CA trusted · HTTPS certificates are trusted by Chrome & Edge" : "Loopback routing · install Local Dev CA for trusted HTTPS or use self-signed preview";
                    var tlsStatus = proxy.Certificate is { } cert
                        ? (proxy.TrustedTls ? "Trusted HTTPS :" : "Self-signed HTTPS :") + proxy.SecurePort + "   ·   expires " + cert.NotAfter.ToString("yyyy-MM-dd HH:mm") + "\nSHA-256   " + cert.GetCertHashString(HashAlgorithmName.SHA256)
                        : (caTrusted ? "HTTPS is off. Local Dev CA is trusted — click Enable HTTPS to start." : "HTTPS is off. Install Local Dev CA for trusted browser HTTPS, or enable self-signed preview.");
                    var tls = Row(network, tlsStatus);
                    if (proxy.Certificate == null) ActionButton(tls, "Enable HTTPS", () => proxy.EnableTls(Enumerable.Range(18443, 20).First(p => !Inventory.PortBusy(p)), catalog.Items), true);
                    else ActionButton(tls, "Disable HTTPS", proxy.DisableTls, true);

                    if (!caTrusted)
                    {
                        ActionButton(tls, "Trust Local CA", () =>
                        {
                            if (Confirm("Create a local 'Stark Dev Local CA' and add it to your CurrentUser Trusted Root store?\n\nWindows will ask for confirmation. You can remove it anytime from this page."))
                            {
                                LocalCa.Install();
                                MessageBox.Show(this, "Local Dev CA installed. Restart HTTPS (if enabled) so new sites use trusted certificates.", "Stark Dev");
                            }
                            return Task.CompletedTask;
                        }, true);
                    }
                    else
                    {
                        ActionButton(tls, "Remove Local CA", () =>
                        {
                            if (Confirm("Remove 'Stark Dev Local CA' from your CurrentUser Trusted Root store and delete local CA keys?"))
                                LocalCa.Remove();
                            return Task.CompletedTask;
                        }, true);
                    }

                    ActionButton(tls, "Sync .test to hosts", async () =>
                    {
                        var domains = catalog.Items.Select(s => s.Domain).Distinct().OrderBy(x => x).ToList();
                        if (domains.Count == 0) throw new IOException("Register projects first.");
                        if (Confirm("Back up hosts and sync these local .test entries to 127.0.0.1?\nWindows may ask for Administrator approval.\n\n" + string.Join("\n", domains.Select(d => "127.0.0.1 " + d))))
                        {
                            await LocalCa.SyncHosts(catalog.Items);
                            await Task.WhenAll(catalog.Items.Select(ResolveAddress));
                            MessageBox.Show(this, "Synced " + domains.Count + " .test domain(s) to hosts.", "Stark Dev");
                        }
                    }, true);
                    ActionButton(tls, "View hosts", () => { Process.Start(Commands.Info(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), Inventory.Hosts)); return Task.CompletedTask; });
                    await Task.WhenAll(catalog.Items.Select(p => p.SelectAddress(proxyPort)));
                    if (token != revision) return;
                    foreach (var site in catalog.Items)
                    {
                        var r = Row(site.Domain + "   ·   " + site.State, site.BrowserAddress + (site.BrowserAddress.StartsWith(site.Domain) ? "   ·   resolved to loopback" : "   ·   fallback"));
                        if (site.Run?.Ready == true && proxy.Certificate != null)
                        {
                            var host = site.BrowserAddress.StartsWith(site.Domain) && proxy.Certificate.MatchesHostname(site.Domain) ? site.Domain : site.LocalAlias;
                            if (proxy.Certificate.MatchesHostname(host))
                                LinkButton(r, "HTTPS ↗", "https://" + host + ":" + proxy.SecurePort + "/");
                        }
                    }
                    break;
                case "Backups":
                    centerSummary = "Local configuration snapshots · database files and private keys excluded";
                    ActionButton(Row("Save configuration", "Project catalog, settings, hosts, DBngin inventory and Herd settings when present."), "Create snapshot", async () => { await Task.Run(Inventory.Backup); }, true);
                    foreach (var dir in Inventory.Folders(System.IO.Path.Combine(Inventory.Home, "Backups")).OrderDescending())
                    {
                        var row = Row(System.IO.Path.GetFileName(dir), string.Join("   ·   ", Directory.GetFiles(dir).Select(System.IO.Path.GetFileName)));
                        LinkButton(row, "Folder", dir);
                        if (File.Exists(System.IO.Path.Combine(dir, "projects.json"))) ActionButton(row, "Restore catalog", () => { RestoreCatalog(dir); return Task.CompletedTask; }, true);
                    }
                    break;
                case "Diagnostics":
                    centerSummary = "Read-only checks · external services are left running";
                    foreach (var port in new[] { 53, 80, 443, 1025, 3000, 3306, 5423, 5432, 6379, 8025 })
                    {
                        var found = ports.Where(r => r.Port == port).Select(r => r.Owner + " (" + r.Network + " PID " + r.Pid + ")").Distinct().ToArray();
                        Row("Port " + port, found.Length == 0 ? "No listener" : string.Join(", ", found));
                    }
                    foreach (var p in catalog.Items)
                    {
                        string note;
                        try { foreach (var s in Service.Plan(p)) LaunchPicker.CheckTools(s, p); note = "Launch checks passed"; }
                        catch (Exception ex) { note = ex.Message; }
                        Row(p.Name + "   ·   " + p.State, p.Run?.Ready == true ? p.Run.Ports : note);
                    }
                    var sites = System.IO.Path.Combine(Inventory.Herd, "config", "valet", "Sites");
                    foreach (var dir in Inventory.Folders(sites)) if (new DirectoryInfo(dir).LinkTarget is string dest && !Directory.Exists(System.IO.Path.GetFullPath(dest, sites))) Row("Missing Herd target", dir);
                    break;
            }
        }
        catch (Exception ex) { if (token == revision) Row("Check failed", ex.Message); }
        if (token == revision) { FilterCenter(this, null!); Update(); }
    }

    void ShowTextDialog(string title, string content)
    {
        var box = new TextBox { Text = content, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12), BorderThickness = new Thickness(0), Background = ColorOf("#FFFDF9") };
        var win = new Window { Owner = this, Title = title, Background = Background, Icon = Icon, Width = 620, Height = 460, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box };
        win.ShowDialog();
    }

    void AssignRuntimeToProject(Tool tool)
    {
        var panel = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window { Title = "Assign " + tool.Display, Owner = this, Background = Background, Foreground = Foreground, Icon = Icon, Width = 440, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        panel.Children.Add(new TextBlock { Text = "Choose a stopped project to use:\n" + tool.Path, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var combo = new ComboBox { ItemsSource = catalog.Items, DisplayMemberPath = "Name", SelectedIndex = 0, Padding = new Thickness(6) };
        panel.Children.Add(combo);
        var apply = new Button { Content = "Assign runtime", Style = (Style)FindResource("Primary"), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(12, 7, 12, 7) };
        panel.Children.Add(apply);
        apply.Click += (_, _) => Safe(() =>
        {
            if (combo.SelectedItem is not Project p) return;
            if (p.State is "Running" or "Starting" or "Stopping" or "Stop failed") throw new IOException("Stop " + p.Name + " before changing its runtime.");
            if (tool.Name == "Node.js") p.NodeFolder = System.IO.Path.GetDirectoryName(tool.Path) ?? "";
            else
            {
                if (tool.Name == "PHP" && p.Framework is not ("PHP" or "Laravel")) p.Framework = File.Exists(System.IO.Path.Combine(p.Folder, "artisan")) ? "Laravel" : "PHP";
                else if (tool.Name is "Nginx" or "Apache" or "Caddy") p.Framework = "Static";
                else if (tool.Name == "Python") p.Framework = "Django";
                else if (tool.Name is "Go" or "Rust") p.Framework = tool.Name;
                p.RuntimePath = tool.Path;
                if (p.Native) p.Script = "serve";
            }
            p.Check();
            catalog.Save();
            dialog.DialogResult = true;
            Refresh(p);
            MessageBox.Show(this, $"Assigned {tool.Display} to {p.Name}.", "Stark Dev");
        });
        dialog.ShowDialog();
    }

    void RestoreCatalog(string dir)
    {
        if (catalog.Items.Any(p => p.Run?.Reservations.Any() == true)) throw new IOException("Stop projects first.");
        var next = new Catalog(System.IO.Path.Combine(dir, "projects.json")).Items;
        if (next.Select(p => p.Domain).Distinct().Count() != next.Count || next.Any(p => !Regex.IsMatch(p.Domain, @"\A[a-z0-9][a-z0-9-]{0,62}\.test\z") || !System.IO.Path.IsPathFullyQualified(p.Folder))) throw new IOException("Invalid catalog.");
        if (!Confirm("Replace the project list with " + next.Count + " entries? A snapshot will be saved first. No projects will start.")) return;
        Inventory.Backup(); var previous = catalog.Items;
        catalog.Items = next;
        try { catalog.Save(); } catch { catalog.Items = previous; throw; }
        foreach (var p in previous) proxy.Remove(p);
        Refresh(); foreach (var p in next) _ = ResolveAddress(p);
    }

    void DatabaseRow(Database db, List<Listener> ports)
    {
        var listener = ports.FirstOrDefault(r => r.Port == db.Port && r.Network == "TCP" && r.Address.StartsWith("127.0.0.1:")) ?? ports.FirstOrDefault(r => r.Port == db.Port && r.Network == "TCP");
        bool verified = Postgres.MatchesEngine(db, listener);
        string state = listener == null ? "Stopped" : (verified ? "Running (Verified)" : "Port busy (External)") + " · " + listener.Owner + " PID " + listener.Pid;
        var row = Row(db.Name + "   ·   " + db.Type + " " + db.Version + "   ·   :" + db.Port, state + "\n" + db.ConnectionUri);

        if (db.Supported && listener == null)
        {
            ActionButton(row, "Start", async () =>
            {
                if (Confirm($"Start {db.Type} ({db.Name}) on {db.Address}?\nClose DBngin first to avoid dual management.\n{db.DBPath}"))
                    await postgres.Start(db);
            }, true);
        }
        if (db.Supported && verified)
        {
            ActionButton(row, "Restart", async () =>
            {
                if (Confirm($"Restart {db.Type} ({db.Name}) on :{db.Port}?"))
                {
                    await postgres.Stop(db, allowVerifiedExternal: true);
                    await postgres.Start(db);
                }
            }, true);
            ActionButton(row, "Stop", async () =>
            {
                if (Confirm($"Gracefully stop {db.Type} ({db.Name}) on :{db.Port}?"))
                    await postgres.Stop(db, allowVerifiedExternal: true);
            }, true);
        }

        if (verified)
        {
            ActionButton(row, "TablePlus ↗", () => { Commands.OpenTablePlus(db); return Task.CompletedTask; });
            var cliLabel = db.Type switch { "postgresql" => "psql", "mysql" => "mysql CLI", "redis" => "redis-cli", _ => "CLI" };
            ActionButton(row, cliLabel, () => { Commands.OpenDatabaseCli(db); return Task.CompletedTask; });
        }

        ActionButton(row, "Copy URL", () => { Clipboard.SetText(db.ConnectionUri); return Task.CompletedTask; });
        if (File.Exists(db.ConfigFile)) LinkButton(row, "Config", db.ConfigFile);
        if (Directory.Exists(db.DBPath) && Inventory.Inside(db.DBPath, Inventory.DB)) LinkButton(row, "Data folder", db.DBPath);

        if (!db.ValidPostgres || !verified) return;
        ActionButton(row, "Restore copy", async () =>
        {
            var select = new OpenFileDialog { InitialDirectory = System.IO.Path.Combine(Inventory.Home, "Backups"), Filter = "Stark PostgreSQL backup|*.dump" };
            if (select.ShowDialog(this) != true || !Confirm("Restore this trusted dump into a NEW database on " + db.Address + "? Dumps can execute arbitrary SQL. Roles and grants are skipped.\n" + select.FileName)) return;
            var restored = await Postgres.Restore(db, select.FileName);
            MessageBox.Show(this, "Restored to " + restored, "PostgreSQL");
        });
        ActionButton(row, "List databases", async () =>
        {
            var names = await Postgres.List(db);
            var list = new ComboBox { ItemsSource = names.Split('\n').Select(s => s.Trim()).ToArray(), MinWidth = 140, SelectedIndex = 0, Margin = new Thickness(0, 10, 6, 0) };
            row.Children.Add(list);
            ActionButton(row, "Back up", async () => { if (Confirm("Save a private local dump of " + list.Text + "?")) Shell(await Postgres.Dump(db, list.Text)); });
        });
    }
}
