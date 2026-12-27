using System.Windows;
using System.Windows.Controls;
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
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "check-ui.txt"), report);
        Close();
    }
#endif
    readonly LocalMail mail = new();
    readonly Postgres postgres = new();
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
    void FilterCenter(object sender, TextChangedEventArgs e)
    {
        if (Results == null) return;
        CenterHint.Visibility = CenterSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (Border group in Results.Children)
            group.Visibility = ((string)group.Tag).Contains(CenterSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
    }
    WrapPanel Row(string title, string description)
    {
        var content = new DockPanel();
        var card = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        card.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        card.Children.Add(new TextBlock { Text = description, Foreground = ColorOf("#655B53"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var buttons = new WrapPanel { MaxWidth = 345, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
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
            finally { changing = false; b.IsEnabled = true; b.Content = label; if (primary && InCenter && !closing) await LoadCenter(); }
        }; row.Children.Add(b);
    }
    void LinkButton(WrapPanel row, string label, string path) => ActionButton(row, label, () => { Shell(path); return Task.CompletedTask; });
    bool Confirm(string message) => MessageBox.Show(this, message, "Stark Dev", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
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
                    centerSummary = "Select an executable in project settings. Global PATH stays unchanged.";
                    var tools = await Task.Run(Inventory.Scan);
                    if (token != revision) return;
                    foreach (var t in tools) LinkButton(Row(t.Name + "   " + t.Version + "   ·   " + t.Source, t.Path), "Folder", Path.GetDirectoryName(t.Path)!);
                    foreach (var name in new[] { "PHP", "Node.js", "Go", "Rust", "Python", "Nginx", "Apache", "Caddy" })
                        if (!tools.Any(t => t.Name == name)) Row(name, "Not detected in known locations. See Packages for optional downloads.");
                    break;
                case "Packages":
                    centerSummary = "Official download pages · opening a page does not install software";
                    foreach (var (name, url) in new[] { ("PHP", "windows.php.net/download/"), ("Composer", "getcomposer.org/download/"), ("Node.js", "nodejs.org/en/download"), ("Go", "go.dev/dl/"), ("Rust", "rustup.rs/"), ("Python", "www.python.org/downloads/windows/"), ("Mailpit", "github.com/axllent/mailpit/releases/tag/v1.35.1"), ("Warp", "www.warp.dev/download"), ("Caddy", "caddyserver.com/download"), ("Nginx", "nginx.org/en/download.html"), ("Apache", "httpd.apache.org/download.cgi") })
                        LinkButton(Row(name, url), "Download page ↗", "https://" + url);
                    break;
                case "Ports":
                    centerSummary = ports.Count + " TCP listeners and UDP endpoints · filter by port, process or PID";
                    foreach (var r in ports) Row(r.Network + "   " + r.Address + "    ·    " + r.Owner + "    PID " + r.Pid, r.Image == "" ? "Executable path unavailable" : r.Image);
                    break;
                case "Databases":
                    centerSummary = "DBngin inventory · only PostgreSQL started here can be stopped here";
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
                    centerSummary = "Loopback only · temporary certificates · no changes to Windows trust";
                    var tls = Row(network, proxy.Certificate is { } cert ? "HTTPS :" + proxy.SecurePort + "   ·   expires " + cert.NotAfter + "\nSHA-256   " + cert.GetCertHashString(HashAlgorithmName.SHA256) : "HTTPS is off. Preview uses a one-day self-signed certificate. Browsers will warn.");
                    if (proxy.Certificate == null) ActionButton(tls, "Enable HTTPS preview", () => proxy.EnableTls(Enumerable.Range(18443, 20).First(p => !Inventory.PortBusy(p)), catalog.Items), true);
                    else ActionButton(tls, "Disable HTTPS", proxy.DisableTls, true);
                    ActionButton(tls, "View hosts", () => { Process.Start(Commands.Info(Path.Combine(Environment.SystemDirectory, "notepad.exe"), Inventory.Hosts)); return Task.CompletedTask; });
                    await Task.WhenAll(catalog.Items.Select(p => p.SelectAddress(proxyPort)));
                    if (token != revision) return;
                    foreach (var site in catalog.Items)
                    {
                        var r = Row(site.Domain + "   ·   " + site.State, site.BrowserAddress + (site.BrowserAddress.StartsWith(site.Domain) ? "   ·   resolved to loopback" : "   ·   fallback"));
                        if (site.Run?.Ready == true && proxy.Certificate != null && proxy.Certificate.MatchesHostname(site.LocalAlias))
                            LinkButton(r, "HTTPS preview ↗", "https://" + site.LocalAlias + ":" + proxy.SecurePort + "/");
                    }
                    break;
                case "Backups":
                    centerSummary = "Local configuration snapshots · database files and private keys excluded";
                    ActionButton(Row("Save configuration", "Project catalog, hosts, DBngin inventory and Herd settings when present."), "Create snapshot", async () => { await Task.Run(Inventory.Backup); }, true);
                    foreach (var dir in Inventory.Folders(Path.Combine(Inventory.Home, "Backups")).OrderDescending())
                    {
                        var row = Row(Path.GetFileName(dir), string.Join("   ·   ", Directory.GetFiles(dir).Select(Path.GetFileName)));
                        LinkButton(row, "Folder", dir);
                        if (File.Exists(Path.Combine(dir, "projects.json"))) ActionButton(row, "Restore catalog", () => { RestoreCatalog(dir); return Task.CompletedTask; }, true);
                    }
                    break;
                case "Diagnostics":
                    centerSummary = "Read-only checks · external services are left running";
                    foreach (var port in new[] { 53, 80, 443, 1025, 3000, 3306, 5432, 6379, 8025 })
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
                    var sites = Path.Combine(Inventory.Herd, "config", "valet", "Sites");
                    foreach (var dir in Inventory.Folders(sites)) if (new DirectoryInfo(dir).LinkTarget is string dest && !Directory.Exists(Path.GetFullPath(dest, sites))) Row("Missing Herd target", dir);
                    break;
            }
        }
        catch (Exception ex) { if (token == revision) Row("Check failed", ex.Message); }
        if (token == revision) { FilterCenter(this, null!); Update(); }
    }
    void RestoreCatalog(string dir)
    {
        if (catalog.Items.Any(p => p.Run?.Reservations.Any() == true)) throw new IOException("Stop projects first.");
        var next = new Catalog(Path.Combine(dir, "projects.json")).Items;
        if (next.Select(p => p.Domain).Distinct().Count() != next.Count || next.Any(p => !Regex.IsMatch(p.Domain, @"\A[a-z0-9][a-z0-9-]{0,62}\.test\z") || !Path.IsPathFullyQualified(p.Folder))) throw new IOException("Invalid catalog.");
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
        bool pg = Postgres.Matches(db, listener);
        string state = listener == null ? "No listener" : (pg ? "Verified" : "Unverified") + " · " + listener.Owner + " PID " + listener.Pid;
        var row = Row(db.Name + "   ·   " + db.Type + " " + db.Version + "   ·   :" + db.Port, state + "\n" + db.DBPath);
        if (Directory.Exists(db.DBPath) && Inventory.Inside(db.DBPath, Inventory.DB)) LinkButton(row, "Data folder", db.DBPath);
        if (!db.ValidPostgres) return;
        if (listener == null) ActionButton(row, "Start PostgreSQL", async () =>
        {
            if (Confirm("Start this existing cluster on " + db.Address + "? Close DBngin first. The server stays running when Stark Dev exits.\n" + db.Exe("pg_ctl") + "\n" + db.DBPath)) await postgres.Start(db);
        }, true);
        if (!pg) return;
        if (postgres.Owned(db, listener!))
        {
            ActionButton(row, "Restart", async () => { if (Confirm("Stop and start " + db.Name + "?")) { await postgres.Stop(db); await postgres.Start(db); } }, true);
            ActionButton(row, "Stop", async () => { if (Confirm("Gracefully stop " + db.Name + "?")) await postgres.Stop(db); }, true);
        }
        ActionButton(row, "psql", async () => { Process.Start(Commands.Info(db.Exe("psql"), [.. await Postgres.Connection(db), "-X", "-d", "postgres"])); });
        ActionButton(row, "Restore copy", async () =>
        {
            var select = new OpenFileDialog { InitialDirectory = Path.Combine(Inventory.Home, "Backups"), Filter = "Stark PostgreSQL backup|*.dump" };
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
