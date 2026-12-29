using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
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
            LayoutNavigation(true, false);
            if (SidebarColumn.Width.Value != 0 || NavigationToggle.Visibility != Visibility.Visible) throw new IOException("Compact navigation");
            ToggleNavigation(this, new());
            if (SidebarColumn.Width.Value != 216 || InspectorColumn.Width.Value != 0) throw new IOException("Open navigation");
            LayoutNavigation(false, false);
            foreach (var name in new[] { "Runtime", "Databases", "Ports", "DNS & HTTPS", "Mail", "Settings", "Packages", "Diagnostics", "Backups" })
            {
                SetPage(name);
                await centerLoad;
                UpdateLayout();
                if (Results.Children.Count == 0 || Results.Children.OfType<Border>().Any(r => (r.Tag as string)?.StartsWith("Check failed") == true)) throw new IOException("Check " + name);
                CenterSearch.Text = "NoMatchingEntryForThisCheck";
                if (name == "Ports" && portsGrid?.Items.Count != 0) throw new IOException("Port filter failed");
                if (Results.Children.OfType<Border>().Any(r => r.Tag is string s && s.Length > 0 && r.Visibility == Visibility.Visible)) throw new IOException("Filter " + name);
                CenterSearch.Clear(); report.Add(name + " passed");
            }
            SetPage("All");
            void CheckDialog(Action show, string title)
            {
                string actual = "";
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var w = OwnedWindows.OfType<Window>().LastOrDefault(x => x.IsVisible);
                    if (w == null) return;
                    actual = w.Title;
                    w.Close();
                }));
                show();
                if (!actual.Contains(title)) throw new IOException("Unexpected dialog " + actual);
                report.Add(title + " passed");
            }
            if (Environment.GetEnvironmentVariable("STARK_UI_FORCE_FAILURE") == "1") throw new IOException("Intentional UI test failure");
            var original = AppSettings.Load();
            Appearance.Apply(new AppSettings { Theme = "Dark", Language = "ar" });
            SetPage("All");
            if (!Appearance.Dark || FlowDirection != FlowDirection.RightToLeft || Heading.Text != "التطبيقات") throw new IOException("Arabic dark switch");
            var fixture = new Project { Name="UI fixture", Folder=System.IO.Path.GetTempPath(), Domain="fixture.test" };
            if (fixture.DisplayState != "متوقف") throw new IOException("State localization");
            var picker = new LaunchPicker(this, [fixture], true);
            picker.Query.Text = "اختبار";
            if (picker.Query.Foreground.ToString() == "#FFFFFFFF") throw new IOException("Invalid picker foreground");
            picker.Close();
            CheckDialog(() => Overview(this, new RoutedEventArgs()), "لوحة التحكم");
            CheckDialog(() => Containers(this, new RoutedEventArgs()), "الحاويات");
            Appearance.Apply(new AppSettings { Theme = "Light", Language = "en" });
            SetPage("All");
            if (fixture.DisplayState != "Stopped") throw new IOException("State language reset");
            if (Appearance.Dark || FlowDirection != FlowDirection.LeftToRight || Heading.Text != "Applications") throw new IOException("English light switch");
            report.Add("Arabic RTL / English LTR / Dark / Light passed");
            var tools = await Task.Run(Inventory.Scan);
            CheckDialog(() => ShowDriverTools(tools, CreateProject), "Runtime drivers");
            CheckDialog(() => Containers(this, new RoutedEventArgs()), "Services");
            CheckDialog(() => Overview(this, new RoutedEventArgs()), "Dashboard");
            CheckDialog(() => Appearance.Choose(this, settings), "Appearance");
            CheckDialog(() => Confirm("Test confirmation"), "Stark Control");
            Appearance.Apply(original);
            report.Add("PASS");
        }
        catch (Exception ex) { report.Add(ex.Message); Environment.ExitCode = 1; }
        File.WriteAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "check-ui.txt"), report);
        Close();
    }
#endif
    readonly LocalMail mail = new();
    readonly Postgres postgres = new();
    readonly AppSettings settings = AppSettings.Load();
    Process? localPma;
    readonly Job pmaJob = new();
    Database? pmaTarget;
    internal static bool LocalAdminOwned(Database requested, Database? selected, int pid, IEnumerable<Listener> listeners)
    {
        var rows = listeners.Where(x => x.Network == "TCP" && x.Port == 8081 &&
            x.Address is "127.0.0.1:8081" or "0.0.0.0:8081").ToArray();
        return selected == requested && pid > 0 && rows.Length == 1 && rows[0].Pid == pid &&
            rows[0].Address == "127.0.0.1:8081";
    }
    internal static bool AdminContainer(string mapping, string env, int port)
    {
        var entries = env.Split('\n', StringSplitOptions.TrimEntries);
        return mapping == "127.0.0.1:8081" && entries.Contains("PMA_PORT=" + port)
            && entries.Contains("PMA_HOST=host.docker.internal");
    }
    bool InCenter => page is not ("All" or "Live" or "Output");
    string centerSummary = "";
    int revision;
    bool changing;
    List<Listener> lastPorts = [];
    DataGrid? portsGrid;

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
        var q = CenterSearch.Text.Trim();
        CenterHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (page == "Ports" && portsGrid != null)
        {
            portsGrid.ItemsSource = string.IsNullOrEmpty(q)
                ? lastPorts
                : lastPorts.Where(r => (r.Network + " " + r.Port + " " + r.Address + " " + r.Owner + " " + r.Pid + " " + r.Image).Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return;
        }
        foreach (var child in Results.Children)
        {
            if (child is Border group && group.Tag is string tag && tag.Length > 0)
                group.Visibility = tag.Contains(q, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            else if (child is TextBlock header)
                header.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    Border Pill(string text, string bg, string fg, string? dot = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (dot != null)
            sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = ColorOf(dot), Margin = new Thickness(0, 0, 5, 0) });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = ColorOf(fg), VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Background = ColorOf(bg),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0, 2, 6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = sp
        };
    }

    Border Badge(string code, string bg, string fg) => new()
    {
        Width = 42,
        Height = 42,
        CornerRadius = new CornerRadius(10),
        Background = ColorOf(bg),
        Margin = new Thickness(0, 0, 14, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = code, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = ColorOf(fg), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    };

    void SectionHeader(string title)
    {
        Results.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = ColorOf("#82756A"),
            Margin = new Thickness(2, Results.Children.Count == 0 ? 2 : 16, 0, 8)
        });
    }

    Border BannerCard(UIElement content, string bg = "#F7F2EC")
    {
        var b = new Border
        {
            Background = ColorOf(bg),
            BorderBrush = ColorOf("#E4DCD2"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 0, 14),
            Child = content
        };
        Results.Children.Add(b);
        return b;
    }

    (WrapPanel Primary, WrapPanel Footer) ServiceCardWithFooter(string badgeCode, string badgeBg, string badgeFg, string title, string subtitle, string? tooltipPath, IEnumerable<Border> pills, string searchTag, bool activeBorder = false)
    {
        var outer = new StackPanel();
        var topDock = new DockPanel();
        var buttons = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right);
        topDock.Children.Add(buttons);

        var left = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Badge(badgeCode, badgeBg, badgeFg);
        DockPanel.SetDock(icon, Dock.Left);
        left.Children.Add(icon);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var topLine = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        topLine.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        foreach (var pill in pills) topLine.Children.Add(pill);
        info.Children.Add(topLine);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            info.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = ColorOf("#6F655C"),
                FontSize = 12,
                FontFamily = subtitle.Contains("://") || subtitle.Contains(":\\") ? new FontFamily("Consolas") : FontFamily,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = tooltipPath ?? subtitle,
                Margin = new Thickness(0, 3, 10, 0)
            });
        }
        left.Children.Add(info);
        topDock.Children.Add(left);
        outer.Children.Add(topDock);

        var footer = new WrapPanel { Margin = new Thickness(56, 8, 0, 0) };
        var footerBorder = new Border { BorderBrush = ColorOf("#F1EBE3"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(0, 2, 0, 0), Child = footer };
        outer.Children.Add(footerBorder);

        Results.Children.Add(new Border
        {
            Tag = searchTag,
            Background = ColorOf("#FFFFFF"),
            CornerRadius = new CornerRadius(10),
            BorderBrush = ColorOf(activeBorder ? "#B9D7BE" : "#E6DFD6"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 9),
            Padding = new Thickness(15, 12, 15, 10),
            Child = outer
        });
        return (buttons, footer);
    }

    Button GhostAction(WrapPanel row, string label, Func<Task> action)
    {
        var b = new Button { Content = label, Style = (Style)FindResource("Ghost"), Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(8, 3, 8, 3), FontSize = 12 };
        b.Click += async (_, _) =>
        {
            if (changing) { Notice.Show(this, Local("Another operation is running. Wait for completion.", "في عملية شغالة. انتظر اكتمالها.")); return; }
            changing = true; b.IsEnabled = false;
            try { await action(); }
            catch (Exception ex) { Notice.Error(this, ex.Message); }
            finally { changing = false; b.IsEnabled = true; }
        };
        row.Children.Add(b);
        return b;
    }

    WrapPanel ServiceCard(string badgeCode, string badgeBg, string badgeFg, string title, string subtitle, string? tooltipPath, IEnumerable<Border> pills, string searchTag, bool activeBorder = false)
    {
        var outer = new DockPanel();
        var buttons = new WrapPanel { MaxWidth = 440, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right);
        outer.Children.Add(buttons);

        var left = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var icon = Badge(badgeCode, badgeBg, badgeFg);
        DockPanel.SetDock(icon, Dock.Left);
        left.Children.Add(icon);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var topLine = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        topLine.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var pill in pills) topLine.Children.Add(pill);
        info.Children.Add(topLine);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            info.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = ColorOf("#6F655C"),
                FontSize = 12,
                FontFamily = subtitle.Contains("://") || subtitle.Contains(":\\") ? new FontFamily("Consolas") : FontFamily,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = tooltipPath ?? subtitle,
                Margin = new Thickness(0, 4, 10, 0)
            });
        }
        left.Children.Add(info);
        outer.Children.Add(left);

        Results.Children.Add(new Border
        {
            Tag = searchTag,
            Background = ColorOf("#FFFFFF"),
            CornerRadius = new CornerRadius(11),
            BorderBrush = ColorOf(activeBorder ? "#B9D7BE" : "#E5DED6"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 9),
            Padding = new Thickness(15, 12, 15, 12),
            Child = outer
        });
        return buttons;
    }

    WrapPanel Row(string title, string description)
    {
        var content = new DockPanel();
        var card = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        card.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        card.Children.Add(new TextBlock { Text = description, Foreground = ColorOf("#655B53"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var buttons = new WrapPanel { MaxWidth = 420, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Right); content.Children.Add(buttons); content.Children.Add(card);
        Results.Children.Add(new Border { Tag = title + " " + description, Background = ColorOf("#FFFFFF"), CornerRadius = new CornerRadius(10), BorderBrush = ColorOf("#E5DED6"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(16, 12, 16, 12), Child = content });
        return buttons;
    }

    Button ActionButton(WrapPanel row, string label, Func<Task> action, bool primary = false, string? bg = null, string? fg = null, string? border = null)
    {
        var b = new Button { Content = label, Margin = new Thickness(6, 3, 0, 3), Padding = new Thickness(11, 5, 11, 5), FontSize = 12.5 };
        if (primary) b.Style = (Style)FindResource("Primary");
        if (bg != null) b.Background = ColorOf(bg);
        if (fg != null) b.Foreground = ColorOf(fg);
        if (border != null) b.BorderBrush = ColorOf(border);
        b.Click += async (_, _) =>
        {
            if (changing) { Notice.Show(this, Local("Another operation is running. Wait for completion.", "في عملية شغالة. انتظر اكتمالها.")); return; }
            changing = true; b.IsEnabled = false; b.Content = "Working…";
            try { await action(); }
            catch (Exception ex) { Notice.Error(this, ex.Message); }
            finally
            {
                changing = false; b.IsEnabled = true; b.Content = Appearance.T(label);
                if (primary && !closing)
                {
                    if (InCenter) await LoadCenter();
                    await LoadQuickServices();
                }
            }
        };
        row.Children.Add(b);
        return b;
    }

    void LinkButton(WrapPanel row, string label, string path) => ActionButton(row, label, () => { Shell(path); return Task.CompletedTask; });
    bool Confirm(string message) => Notice.Show(this, message, "Stark Control", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    int quickRevision;
    async Task LoadQuickServices()
    {
        if (QuickServices == null || closing) return;
        int load = ++quickRevision;
        try
        {
            var instances = Inventory.Databases().Where(d => d.Supported).ToList();
            var ports = await Listener.Read();
            if (closing || load != quickRevision) return;
            QuickServices.Children.Clear();
            QuickServices.ToolTip = DateTime.Now.ToString("T");
            foreach (var db in instances)
            {
                var listener = Postgres.Endpoint(db, ports);
                bool running = Postgres.MatchesEngine(db, listener);
                bool busy = ports.Any(r => r.Network == "TCP" && r.Port == db.Port);
                var pill = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                pill.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 7, 0), Fill = ColorOf(running ? "#23704F" : busy ? "#B86B52" : "#B5ABA2") });
                var label = db.Type switch { "postgresql" => "PostgreSQL", "mysql" => "MySQL", "redis" => "Redis", _ => db.Type };
                pill.Children.Add(new TextBlock { Text = $"{label}", FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
                pill.Children.Add(new TextBlock { Text = $":{db.Port}", FontFamily = new FontFamily("Consolas"), Foreground = ColorOf("#70655C"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });

                var toggle = new Button
                {
                    Content = running ? "Stop" : "Start",
                    Padding = new Thickness(9, 2, 9, 2),
                    Margin = new Thickness(0, 0, 4, 0),
                    FontSize = 11.5,
                    IsEnabled = running ? db.Available(db.StopClient) && (postgres.Owned(db, listener!) || db.ValidPostgres) : !busy && !postgres.Starting(db)
                };
                if (!running && !busy) { toggle.Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6E, 0x4A)); toggle.Foreground = Brushes.White; toggle.BorderBrush = new SolidColorBrush(Color.FromRgb(0x1B, 0x5E, 0x3F)); }
                else if (running) { toggle.Background = ColorOf("#FCECEB"); toggle.Foreground = ColorOf("#B13932"); toggle.BorderBrush = ColorOf("#EFC5C2"); }
                toggle.Click += async (_, _) =>
                {
                    if (changing) { Notice.Show(this, Local("Another operation is running. Wait for completion.", "في عملية شغالة. انتظر اكتمالها.")); return; }
                    changing = true; toggle.IsEnabled = false; toggle.Content = "…";
                    try
                    {
                        if (running)
                        {
                            if (Confirm($"Stop {label} ({db.Name}) on :{db.Port}?")) await postgres.Stop(db, allowVerifiedExternal: true);
                        }
                        else await postgres.Start(db);
                    }
                    catch (Exception ex) { Notice.Error(this, ex.Message); }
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
                    Background = ColorOf("#FFFFFF"),
                    BorderBrush = ColorOf(running ? "#B9D7BE" : "#E5DED6"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 0, 8, 6),
                    Child = pill
                });
            }

            if (File.Exists(LocalMail.Binary))
            {
                var mp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                mp.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 7, 0), Fill = ColorOf(mail.Ready ? "#23704F" : "#B5ABA2") });
                mp.Children.Add(new TextBlock { Text = mail.Ready ? $"Mailpit :{mail.Smtp}" : "Mailpit", FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                var mBtn = new Button { Content = mail.Active ? "Stop" : "Start", Padding = new Thickness(9, 2, 9, 2), Margin = new Thickness(0, 0, 4, 0), FontSize = 11.5 };
                if (!mail.Active) { mBtn.Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6E, 0x4A)); mBtn.Foreground = Brushes.White; mBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x1B, 0x5E, 0x3F)); }
                else { mBtn.Background = ColorOf("#FCECEB"); mBtn.Foreground = ColorOf("#B13932"); mBtn.BorderBrush = ColorOf("#EFC5C2"); }
                mBtn.Click += async (_, _) =>
                {
                    if (changing) { Notice.Show(this, Local("Another operation is running. Wait for completion.", "في عملية شغالة. انتظر اكتمالها.")); return; }
                    changing = true; mBtn.IsEnabled = false; mBtn.Content = "…";
                    try { if (mail.Active) StopMail(); else await mail.Start(); }
                    catch (Exception ex) { Notice.Error(this, ex.Message); }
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
                    Background = ColorOf("#FFFFFF"),
                    BorderBrush = ColorOf(mail.Ready ? "#B9D7BE" : "#E5DED6"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 5, 10, 5),
                    Margin = new Thickness(0, 0, 8, 6),
                    Child = mp
                });
            }

            QuickServicesBorder.Visibility = !InCenter && QuickServices.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Appearance.Refresh(QuickServices);
        }
        catch (Exception ex)
        {
            if (closing || load != quickRevision) return;
            QuickServices.Children.Clear();
            QuickServices.Children.Add(new TextBlock { Text = "Service refresh failed. Retry.", ToolTip = ex.Message });
            QuickServicesBorder.Visibility = InCenter ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    async Task LoadCenter()
    {
        int token = ++revision;
        Results.Children.Clear();
        portsGrid = null;
        centerSummary = "Checking local resources…";
        Update();
        try
        {
            var ports = page is "Ports" or "Databases" or "Diagnostics" ? await Listener.Read() : [];
            if (token != revision) return;
            switch (page)
            {
                case "Settings":
                    RenderSettingsPage();
                    break;
                case "Runtime":
                    await RenderRuntimesPage(token);
                    break;
                case "Databases":
                    RenderDatabasesPage(ports);
                    break;
                case "Ports":
                    RenderPortsPage(ports);
                    break;
                case "DNS & HTTPS":
                    await RenderDnsHttpsPage(token);
                    break;
                case "Mail":
                    await RenderMailPage(token);
                    break;
                case "Packages":
                    centerSummary = "Official download pages · opening a page does not install software";
                    foreach (var (name, code, bg, fg, url) in new[]
                    {
                        ("PHP", "PHP", "#E6E4F5", "#4A438A", "windows.php.net/download/"),
                        ("Composer", "CMP", "#EFE5DC", "#6B4E37", "getcomposer.org/download/"),
                        ("Node.js", "JS", "#E0F0E4", "#23704F", "nodejs.org/en/download"),
                        ("Go", "GO", "#DCF0F5", "#1B6B82", "go.dev/dl/"),
                        ("Rust", "RS", "#F5E4DC", "#9A4226", "rustup.rs/"),
                        ("Python", "PY", "#E3ECF7", "#2A5885", "www.python.org/downloads/windows/"),
                        ("TablePlus", "TP", "#F8EAD8", "#9A5B13", "tableplus.com/download"),
                        ("Mailpit", "MP", "#F3E5F5", "#6A3287", "github.com/axllent/mailpit/releases/tag/v1.35.1"),
                        ("Warp", "WP", "#E5E7EB", "#282421", "www.warp.dev/download"),
                        ("Caddy", "CDY", "#E0F2FE", "#0369A1", "caddyserver.com/download"),
                        ("Nginx", "NGX", "#E2F2E8", "#1F6B48", "nginx.org/en/download.html"),
                        ("Apache", "HTD", "#FCE8E6", "#B13932", "httpd.apache.org/download.cgi")
                    })
                    {
                        var row = ServiceCard(code, bg, fg, name, "https://" + url, null, [Pill("Official", "#F3EFE9", "#655B53")], name + " " + url);
                        LinkButton(row, "Download ↗", "https://" + url);
                    }
                    break;
                case "Backups":
                    centerSummary = "Local configuration snapshots · database files and private keys excluded";
                    var snapRow = ServiceCard("BAK", "#F2E6DA", "#81582C", "Configuration Snapshot", "Backs up project catalog, default runtimes, hosts, DBngin inventory & Herd settings.", null, [], "Save configuration snapshot");
                    ActionButton(snapRow, "Create snapshot", async () => { await Task.Run(Inventory.Backup); }, true);
                    SectionHeader("Configuration, database dumps and editor originals · catalog restore only");
                    foreach (var dir in Inventory.Folders(System.IO.Path.Combine(Inventory.Home, "Backups")).OrderDescending())
                    {
                        var files = Directory.GetFiles(dir).Select(System.IO.Path.GetFileName).ToArray();
                        SectionHeader(files.Contains("projects.json") ? "Catalog snapshot" : files.Any(f => f!.EndsWith(".dump")) ? "Database dump" : files.Any(f => f!.EndsWith(".bak")) ? "Editor original" : "Other files");
                        var row = ServiceCard("ZIP", "#EEE8E0", "#57504A", System.IO.Path.GetFileName(dir), string.Join("  ·  ", files), dir, [Pill(files.Length + " files", "#F3EFE9", "#655B53")], System.IO.Path.GetFileName(dir) + " " + string.Join(" ", files));
                        LinkButton(row, "Folder", dir);
                        if (File.Exists(System.IO.Path.Combine(dir, "projects.json"))) ActionButton(row, "Restore catalog", () => { RestoreCatalog(dir); return Task.CompletedTask; }, true);
                    }
                    break;
                case "Diagnostics":
                    centerSummary = "Read-only system health · key local ports, project launch checks & Herd links";
                    foreach (var error in proxyErrors) Row("Proxy", error);
                    foreach (var project in catalog.Items) Row(project.Domain, project.ResolutionNote);
                    SectionHeader("Key Local Ports");
                    foreach (var port in new[] { 53, 80, 443, 1025, 3000, 3306, 5423, 5432, 6379, 8025 })
                    {
                        var found = ports.Where(r => r.Port == port).Select(r => r.Owner + " (PID " + r.Pid + ")").Distinct().ToArray();
                        bool active = found.Length > 0;
                        ServiceCard(":" + port, active ? "#E3F2E8" : "#F3EFE9", active ? "#23704F" : "#796F67", "Port " + port, active ? string.Join(", ", found) : "Available — no active listener", null, [Pill(active ? "Listening" : "Free", active ? "#E3F2E8" : "#F3EFE9", active ? "#23704F" : "#796F67", active ? "#23704F" : "#B5ABA2")], "Port " + port + " " + string.Join(" ", found), active);
                    }
                    SectionHeader("Registered Projects");
                    foreach (var p in catalog.Items)
                    {
                        string note; bool ok = true;
                        try { foreach (var s in Service.Plan(p)) LaunchPicker.CheckTools(s, p); note = "Ready to launch"; }
                        catch (Exception ex) { note = ex.Message; ok = false; }
                        ServiceCard(p.Initial, p.Tint, p.Ink, p.Name, p.Run?.Ready == true ? p.Run.Ports : note, p.Folder, [Pill(p.State, p.State == "Running" ? "#E3F2E8" : ok ? "#F3EFE9" : "#FCECEB", p.State == "Running" ? "#23704F" : ok ? "#655B53" : "#B13932")], p.Name + " " + p.State + " " + note, p.State == "Running");
                    }
                    var sites = System.IO.Path.Combine(Inventory.Herd, "config", "valet", "Sites");
                    var broken = Inventory.Folders(sites).Where(dir => new DirectoryInfo(dir).LinkTarget is string dest && !Directory.Exists(System.IO.Path.GetFullPath(dest, sites))).ToList();
                    if (broken.Count > 0)
                    {
                        SectionHeader("Stale Herd Links (" + broken.Count + ")");
                        foreach (var dir in broken) ServiceCard("!", "#FCECEB", "#B13932", System.IO.Path.GetFileName(dir), "Target directory no longer exists", dir, [Pill("Broken link", "#FCECEB", "#B13932")], "Missing Herd target " + dir);
                    }
                    break;
            }
        }
        catch (Exception ex) { if (token == revision) Row("Check failed", ex.Message); }
        if (token == revision) { Appearance.Refresh(Results); FilterCenter(this, null!); Update(); }
    }

    void RenderSettingsPage()
    {
        centerSummary = Local("Appearance, language, system health, snapshots & package downloads", "المظهر واللغة وحالة النظام والنسخ الاحتياطية وتحميل الحزم");

        // Inline Herd-style Appearance card (instant live switching — zero popup!)
        Row("Active data directory", Inventory.Home);
        if (settings.ReadError != null) Row("Settings recovery", settings.ReadError);
        var appearanceBox = new StackPanel();
        appearanceBox.Children.Add(new TextBlock { Text = Local("Appearance & Language", "المظهر واللغة"), FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 12) });

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        var themeBlock = new StackPanel { Margin = new Thickness(0, 0, 28, 6) };
        themeBlock.Children.Add(new TextBlock { Text = "Theme", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = ColorOf("#71717A"), Margin = new Thickness(0, 0, 0, 6) });
        var themeBtns = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var opt in new[] { "Light", "Dark", "System" })
        {
            var b = new Button { Content = opt, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 6, 0) };
            if (settings.Theme.Equals(opt, StringComparison.OrdinalIgnoreCase)) b.Style = (Style)FindResource("Primary");
            b.Click += (_, _) => Safe(() => { var old = settings.Theme; settings.Theme = opt; try { settings.Save(); } catch { settings.Theme = old; throw; } Appearance.Apply(settings); });
            themeBtns.Children.Add(b);
        }
        themeBlock.Children.Add(themeBtns);
        row.Children.Add(themeBlock);

        var langBlock = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        langBlock.Children.Add(new TextBlock { Text = "Language", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = ColorOf("#71717A"), Margin = new Thickness(0, 0, 0, 6) });
        var langBtns = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, label) in new[] { ("en", "English"), ("ar", "العربية") })
        {
            var b = new Button { Content = label, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 6, 0) };
            if (settings.Language.Equals(code, StringComparison.OrdinalIgnoreCase)) b.Style = (Style)FindResource("Primary");
            b.Click += (_, _) => Safe(() => { var old = settings.Language; settings.Language = code; try { settings.Save(); } catch { settings.Language = old; throw; } Appearance.Apply(settings); });
            langBtns.Children.Add(b);
        }
        langBlock.Children.Add(langBtns);
        row.Children.Add(langBlock);

        var trayBlock = new StackPanel { Margin = new Thickness(28, 0, 0, 6) };
        trayBlock.Children.Add(new TextBlock { Text = Local("Minimize Behavior", "سلوك التصغير"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = ColorOf("#71717A"), Margin = new Thickness(0, 0, 0, 6) });
        var trayBtns = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (toTray, label) in new[] { (false, Local("Taskbar", "شريط المهام")), (true, Local("System Tray", "أيقونة الساعة")) })
        {
            var b = new Button { Content = label, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
            if (settings.MinimizeToTray == toTray) b.Style = (Style)FindResource("Primary");
            b.Click += (_, _) => Safe(() => { var old = settings.MinimizeToTray; settings.MinimizeToTray = toTray; try { settings.Save(); } catch { settings.MinimizeToTray = old; throw; } _ = LoadCenter(); });
            trayBtns.Children.Add(b);
        }
        trayBlock.Children.Add(trayBtns);
        row.Children.Add(trayBlock);
        appearanceBox.Children.Add(row);
        BannerCard(appearanceBox);

        SectionHeader(Local("System Tools", "أدوات النظام"));
        var diag = ServiceCard("DX", "#E1ECF8", "#2B5E9E", "Diagnostics", Local("Check key local ports, project launch readiness, and Herd links.", "فحص المنافذ المحلية وجاهزية المشاريع وروابط Herd."), null, [], "Diagnostics");
        ActionButton(diag, "Open", () => { SetPage("Diagnostics"); return Task.CompletedTask; });

        var bak = ServiceCard("BK", "#FBF0DF", "#D97706", "Backups", Local("Snapshot settings and hosts. Only the project catalog can be restored here.", "نسخ الإعدادات وملف hosts. الاستعادة هنا لقائمة المشاريع فقط."), null, [], "Backups");
        ActionButton(bak, "Open", () => { SetPage("Backups"); return Task.CompletedTask; });

        var pkg = ServiceCard("PK", "#ECFDF5", "#059669", "Packages", Local("Official download links for PHP, Node.js, Go, Rust, Python, TablePlus & Mailpit.", "روابط التحميل الرسمية لأدوات PHP وNode.js وGo وRust وPython وTablePlus وMailpit."), null, [], "Packages");
        ActionButton(pkg, "Open", () => { SetPage("Packages"); return Task.CompletedTask; });

        var scan = ServiceCard("SC", "#F4F4F5", "#52525B", "Scan folder", Local("Discover and register multiple projects inside a workspace directory.", "اكتشاف وتسجيل عدة مشاريع داخل مجلد عمل واحد."), null, [], "Scan folder");
        ActionButton(scan, "Scan folder", () => { Scan(this, new RoutedEventArgs()); return Task.CompletedTask; });
    }

    void RenderDatabasesPage(List<Listener> ports)
    {
        var instances = Inventory.Databases();
        int runningCount = instances.Count(db => Postgres.MatchesEngine(db, Postgres.Endpoint(db, ports)));
        bool hasTp = Inventory.TablePlusPath() != null;
        centerSummary = $"{runningCount} of {instances.Count} database services running · {(hasTp ? "TablePlus ready" : "TablePlus not detected")}";

        var banner = new DockPanel();
        var bannerBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(bannerBtns, Dock.Right);
        banner.Children.Add(bannerBtns);

        var bannerText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var bannerTitle = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        bannerTitle.Children.Add(new TextBlock { Text = "Local Database Services", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 10, 0) });
        bannerTitle.Children.Add(Pill($"{runningCount} Running", runningCount > 0 ? "#E3F2E8" : "#EDE7DF", runningCount > 0 ? "#23704F" : "#655B53", runningCount > 0 ? "#23704F" : "#A3998F"));
        if (hasTp) bannerTitle.Children.Add(Pill("TablePlus Connected", "#F8EAD8", "#9A5B13"));
        bannerText.Children.Add(bannerTitle);
        bannerText.Children.Add(new TextBlock { Text = "Start or stop PostgreSQL, MySQL & Redis natively, open tables directly in TablePlus, or launch interactive CLI.", Foreground = ColorOf("#655B53"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
        banner.Children.Add(bannerText);

        var stopped = instances.Where(db => db.Supported && !ports.Any(r => r.Port == db.Port && r.Network == "TCP")).ToList();
        if (stopped.Count > 0)
        {
            ActionButton(bannerBtns, "Start All", async () =>
            {
                if (!Confirm($"Start {stopped.Count} stopped database service(s)? Close DBngin first.")) return;
                Notice.Show(this, await Postgres.Batch(stopped, postgres.Start));
            }, true, "#23704F", "#FFFFFF", "#1E6245");
        }
        var active = instances.Where(db => db.Supported && Postgres.MatchesEngine(db, Postgres.Endpoint(db, ports))).ToList();
        if (active.Count > 0)
        {
            ActionButton(bannerBtns, "Stop All", async () =>
            {
                if (!Confirm($"Gracefully stop {active.Count} running database service(s)?")) return;
                Notice.Show(this, await Postgres.Batch(active, db => postgres.Stop(db, allowVerifiedExternal: true)));
            }, true, "#FCECEB", "#B13932", "#EFC5C2");
        }
        BannerCard(banner);

        if (instances.Count == 0)
        {
            ServiceCard("DB", "#F3EFE9", "#655B53", "No database instances found", "Install PostgreSQL, MySQL or Redis via DBngin or see Packages.", null, [], "No DBngin instances");
            return;
        }

        foreach (var db in instances) DatabaseRow(db, ports);
    }

    async Task RenderRuntimesPage(int token)
    {
        var tools = await Task.Run(Inventory.Scan);
        if (token != revision) return;
        int phpCount = tools.Count(t => t.Name == "PHP");
        int nodeCount = tools.Count(t => t.Name == "Node.js");
        centerSummary = $"{phpCount} PHP · {nodeCount} Node.js · {tools.Count} total detected runtimes & tools";

        // Top Herd/ServBay-style Global Defaults Bar
        var defaultsPanel = new StackPanel();
        defaultsPanel.Children.Add(new TextBlock { Text = "Global Default Runtimes (used for new projects · global PATH stays clean)", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        var grid = new WrapPanel();
        foreach (var lang in Drivers.Current.Providers.Keys.Append("Nginx").Distinct())
        {
            var matches = tools.Where(t => t.Name == lang).ToList();
            if (matches.Count == 0) continue;
            var boxStack = new StackPanel { Margin = new Thickness(0, 0, 16, 4), Width = 245 };
            boxStack.Children.Add(new TextBlock { Text = lang, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = ColorOf("#776358"), Margin = new Thickness(0, 0, 0, 4) });
            var combo = new ComboBox { Padding = new Thickness(8, 5, 8, 5) };
            var items = matches.Select(m => m.Display + " · " + m.Path).Prepend("System / automatic").ToList();
            combo.ItemsSource = items;
            var cur = settings.GetDefault(lang);
            int idx = matches.FindIndex(m => m.Path.Equals(cur, StringComparison.OrdinalIgnoreCase));
            combo.SelectedIndex = idx + 1;
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex >= 0 && combo.SelectedIndex <= matches.Count)
                {
                    Safe(() => settings.SetDefault(lang, combo.SelectedIndex == 0 ? "" : matches[combo.SelectedIndex - 1].Path));
                    _ = LoadCenter();
                }
            };
            boxStack.Children.Add(combo);
            grid.Children.Add(boxStack);
        }
        defaultsPanel.Children.Add(grid);
        BannerCard(defaultsPanel);

        var groups = new (string Header, string[] Names)[]
        {
            ("PHP Versions & Tools", ["PHP", "Composer", "Laravel"]),
            ("Node.js & Package Managers", ["Node.js", "npm", "pnpm", "Yarn", "Bun"]),
            ("Web Servers", ["Nginx", "Apache", "Caddy"]),
            ("Other Languages", ["Ruby", "Go", "Rust", "rustup", "Python", ".NET", "Java", "Deno", "uv", "Poetry", "Docker", "Podman"]),
            ("Database Engines & Developer Tools", ["postgres", "mysqld", "mariadbd", "mongod", "redis-server", "valkey-server", "memcached", "TablePlus", "Warp", "Mailpit", "Git"])
        };

        (string Code, string Bg, string Fg) StyleFor(string name) => name switch
        {
            "PHP" or "Laravel" => ("PHP", "#E6E4F5", "#4A438A"),
            "Composer" => ("CMP", "#EFE5DC", "#6B4E37"),
            "Node.js" or "npm" or "pnpm" or "Yarn" or "Bun" => ("JS", "#E0F0E4", "#23704F"),
            "Nginx" => ("NGX", "#E2F2E8", "#1F6B48"),
            "Apache" => ("HTD", "#FCE8E6", "#B13932"),
            "Caddy" => ("CDY", "#E0F2FE", "#0369A1"),
            "Go" => ("GO", "#DCF0F5", "#1B6B82"),
            "Rust" or "rustup" => ("RS", "#F5E4DC", "#9A4226"),
            "Python" => ("PY", "#E3ECF7", "#2A5885"),
            "postgres" => ("PG", "#E1ECF8", "#2B5E9E"),
            "mysqld" or "mariadbd" => ("MY", "#F8EAD8", "#9A5B13"),
            "redis-server" or "valkey-server" => ("RD", "#FCE8E6", "#B13932"),
            "TablePlus" => ("TP", "#F8EAD8", "#9A5B13"),
            "Mailpit" => ("MP", "#F3E5F5", "#6A3287"),
            _ => (name.Length >= 2 ? name[..2].ToUpperInvariant() : name.ToUpperInvariant(), "#EDE7DF", "#57504A")
        };

        foreach (var (header, names) in groups)
        {
            var matched = tools.Where(t => names.Contains(t.Name))
                .OrderBy(t => Array.IndexOf(names, t.Name))
                .ThenByDescending(t => Inventory.VersionKey(t.Version))
                .ToList();
            if (matched.Count == 0) continue;
            SectionHeader(header);
            foreach (var t in matched)
            {
                bool canDefault = t.Name is "Ruby" or "PHP" or "Node.js" or "Go" or "Rust" or "Python" or "Nginx" or "Apache" or "Caddy";
                bool isDef = canDefault && settings.GetDefault(t.Name).Equals(t.Path, StringComparison.OrdinalIgnoreCase);
                var (code, bg, fg) = StyleFor(t.Name);
                var pills = new List<Border> { Pill(t.Source, "#F3EFE9", "#655B53") };
                if (isDef) pills.Add(Pill("★ Default", "#E6F4EC", "#1F6E4A"));
                var row = ServiceCard(code, bg, fg, $"{t.Name}  {t.Version}".Trim(), t.Path, t.Path, pills, $"{t.Name} {t.Version} {t.Source} {t.Path}", isDef);

                if (canDefault && !isDef)
                    ActionButton(row, "Set default", () => { settings.SetDefault(t.Name, t.Path); return Task.CompletedTask; }, true, "#FFFFFF", "#2F2925", "#DDD5CA");
                if (t.Name == "PHP")
                {
                    ActionButton(row, "Base port", () =>
                    {
                        var input = new TextBox { Text = settings.PhpBasePort.ToString(), Margin = new Thickness(10) };
                        var save = new Button { Content = "Save for new PHP sites (0 = auto)", Padding = new Thickness(10) };
                        var layout = new StackPanel { Margin = new Thickness(18) };
                        layout.Children.Add(input); layout.Children.Add(save);
                        var dialog = new Window { Title = "Preferred PHP port", Content = layout, Owner = this, Width = 380, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                        save.Click += (_, _) =>
                        {
                            if (!int.TryParse(input.Text, out int n) || (n != 0 && n is < 1024 or > 65535)) { Notice.Error(dialog, "Use 0 or 1024–65535."); return; }
                            try { settings.PhpBasePort = n; settings.Save(); dialog.Close(); } catch (Exception ex) { Notice.Error(dialog, ex.Message); }
                        };
                        dialog.ShowDialog();
                        return Task.CompletedTask;
                    });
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
                    ActionButton(row, "Assign…", () => { AssignRuntimeToProject(t); return Task.CompletedTask; });
                LinkButton(row, "Folder", System.IO.Path.GetDirectoryName(t.Path)!);
            }
        }
    }

    void RenderPortsPage(List<Listener> ports)
    {
        lastPorts = ports;
        centerSummary = $"{ports.Count} active TCP/UDP endpoints · filter by port, process name, or PID";
        portsGrid = new DataGrid
        {
            ItemsSource = ports,
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = ColorOf("#EFE9E2"),
            Background = ColorOf("#FFFFFF"),
            BorderBrush = ColorOf("#E5DED6"),
            BorderThickness = new Thickness(1),
            RowHeight = 34,
            FontSize = 12.5
        };
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "PROTO", Binding = new Binding("Network"), Width = 68 });
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "PORT", Binding = new Binding("Port"), Width = 78 });
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "ADDRESS", Binding = new Binding("Address"), Width = 175 });
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "PROCESS", Binding = new Binding("Owner"), Width = 155 });
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new Binding("Pid"), Width = 78 });
        portsGrid.Columns.Add(new DataGridTextColumn { Header = "EXECUTABLE", Binding = new Binding("Image"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        Results.Children.Add(new Border { CornerRadius = new CornerRadius(10), BorderBrush = ColorOf("#E6DFD6"), BorderThickness = new Thickness(1), ClipToBounds = true, Child = portsGrid });
    }

    async Task RenderDnsHttpsPage(int token)
    {
        bool caTrusted = LocalCa.IsTrusted();
        centerSummary = proxy.NeedsRefresh(catalog.Items) ? "Domains changed or certificate expired. Disable and enable HTTPS to refresh."
            : proxy.Certificate == null ? "HTTPS disabled" : caTrusted && proxy.TrustedTls ? "Active local CA certificate" : "Active certificate is not trusted. Review CA and restart HTTPS.";

        var banner = new StackPanel();
        var topRow = new DockPanel();
        var btns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(btns, Dock.Right);
        topRow.Children.Add(btns);

        var titleRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock { Text = "Local DNS & HTTPS", FontSize = 15, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        titleRow.Children.Add(Pill(network, "#E6F4EC", "#1F6E4A", "#1F6E4A"));
        titleRow.Children.Add(Pill(caTrusted ? "CA Trusted ✓" : LocalCa.HasFiles ? "CA requires review" : "CA Not Installed", caTrusted ? "#E6F4EC" : "#FBF0DF", caTrusted ? "#1F6E4A" : "#9A5B13"));
        if (proxy.Certificate != null)
            titleRow.Children.Add(Pill($"HTTPS :{proxy.SecurePort}", "#E1ECF8", "#2B5E9E", "#2B5E9E"));
        topRow.Children.Add(titleRow);
        banner.Children.Add(topRow);

        banner.Children.Add(new TextBlock
        {
            Text = proxy.Certificate is { } cert ? $"Active certificate expires {cert.NotAfter:yyyy-MM-dd HH:mm} · SHA-256 {cert.GetCertHashString(HashAlgorithmName.SHA256)[..16]}…" : "Sync .test domains to Windows hosts and enable trusted local HTTPS with one click.",
            Foreground = ColorOf("#655B53"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });

        if (proxy.NeedsRefresh(catalog.Items)) banner.Children.Add(new TextBlock { Text = centerSummary, TextWrapping = TextWrapping.Wrap });
        if (proxy.Certificate == null)
            ActionButton(btns, "Enable HTTPS", () => proxy.EnableTls(Enumerable.Range(18443, 20).First(p => !Inventory.PortBusy(p)), catalog.Items), true, "#1F6E4A", "#FFFFFF", "#1B5E3F");
        else
            ActionButton(btns, "Disable HTTPS", proxy.DisableTls, true, "#FCECEB", "#B13932", "#EFC5C2");

        if (LocalCa.LegacyKey)
            ActionButton(btns, "Protect legacy CA key", () =>
            {
                if (Confirm("Protect the existing CA key for this Windows account? The old PFX will be removed after verification. Trust settings stay unchanged."))
                    LocalCa.ProtectLegacyKey();
                return Task.CompletedTask;
            }, true);
        if (!LocalCa.HasFiles)
        {
            ActionButton(btns, "Trust Local CA", () =>
            {
                if (Confirm("Create a local 'Stark Control Local CA' and add it to your CurrentUser Trusted Root store?\n\nWindows will ask for confirmation. You can remove it anytime from this page."))
                {
                    LocalCa.Install();
                    Notice.Show(this, "Local Dev CA installed. Restart HTTPS (if enabled) so new sites use trusted certificates.", "Stark Control");
                }
                return Task.CompletedTask;
            }, true, "#FFFFFF", "#2F2925", "#DDD5CA");
        }
        else
        {
            ActionButton(btns, "Remove Local CA", () =>
            {
                if (proxy.Certificate != null) throw new IOException("Disable HTTPS first.");
                if (Confirm("Remove 'Stark Control Local CA' from your CurrentUser Trusted Root store and delete local CA keys?"))
                    LocalCa.Remove();
                return Task.CompletedTask;
            }, true, "#FFFFFF", "#B13932", "#EFC5C2");
        }

        ActionButton(btns, "Sync hosts", async () =>
        {
            var domains = catalog.Items.SelectMany(s => s.Domains).Distinct().OrderBy(x => x).ToList();
            var plan = LocalCa.PlanHosts(File.ReadAllBytes(Inventory.Hosts), domains);
            if (plan.Before.SequenceEqual(plan.After)) { Notice.Show(this, "Hosts already synchronized."); return; }
            if (Confirm("Back up hosts and apply these changes? Windows may request elevation.\n" + plan.Preview))
            {
                await LocalCa.SyncHosts(plan);
                await RefreshAddresses();
                Notice.Show(this, "Synced " + domains.Count + " .test domain(s) to hosts.", "Stark Control");
            }
        }, true, "#FFFFFF", "#2F2925", "#DDD5CA");
        ActionButton(btns, "View hosts", () => { Process.Start(Commands.Info(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), Inventory.Hosts)); return Task.CompletedTask; });
        BannerCard(banner);

        await Task.WhenAll(catalog.Items.Select(p => p.SelectAddress(proxyPort)));
        if (token != revision) return;
        SectionHeader("Registered Local Domains");
        foreach (var site in catalog.Items)
        {
            bool resolved = site.BrowserAddress.StartsWith(site.Domain, StringComparison.OrdinalIgnoreCase);
            var pills = new List<Border>
            {
                Pill(resolved ? "Resolved ✓" : "Fallback (.localhost)", resolved ? "#E3F2E8" : "#F8EAD8", resolved ? "#23704F" : "#9A5B13"),
                Pill(site.State, site.State == "Running" ? "#E3F2E8" : "#F3EFE9", site.State == "Running" ? "#23704F" : "#655B53")
            };
            var r = ServiceCard(site.Initial, site.Tint, site.Ink, site.Domain, "http://" + site.BrowserAddress, site.Folder, pills, site.Domain + " " + site.BrowserAddress + " " + site.State, site.State == "Running");
            if (site.Run?.Ready == true)
            {
                LinkButton(r, "HTTP ↗", "http://" + site.BrowserAddress + "/");
                if (proxy.Certificate != null)
                {
                    var host = resolved && proxy.Certificate.MatchesHostname(site.Domain) ? site.Domain : site.LocalAlias;
                    if (proxy.Certificate.MatchesHostname(host))
                        LinkButton(r, "HTTPS ↗", "https://" + host + ":" + proxy.SecurePort + "/");
                }
            }
        }
    }

    void StopMail() { if (Confirm("Stop Mailpit and clear the temporary inbox?")) mail.Dispose(); }
    async Task RenderMailPage(int token)
    {
        centerSummary = "Local SMTP mail catcher (Mailpit) · loopback only · stopping clears temporary inbox";
        var pills = new List<Border>
        {
            Pill(mail.Ready ? "Listening" : mail.Active ? "Starting" : "Stopped", mail.Ready ? "#E3F2E8" : "#F3EFE9", mail.Ready ? "#23704F" : "#655B53", mail.Ready ? "#23704F" : "#A3998F")
        };
        if (mail.Ready) pills.Add(Pill("SMTP :" + mail.Smtp, "#E1ECF8", "#2B5E9E"));
        var capture = ServiceCard("MP", "#F3E5F5", "#6A3287", "Mailpit Local Inbox", mail.Ready ? mail.Url : LocalMail.Binary, LocalMail.Binary, pills, "Mailpit " + mail.Url, mail.Ready);
        if (mail.Active)
        {
            ActionButton(capture, "Stop", () => { StopMail(); return Task.CompletedTask; }, true, "#FCECEB", "#B13932", "#EFC5C2");
            if (!mail.Ready) return;
            LinkButton(capture, "Open Inbox ↗", mail.Url);
            ActionButton(capture, "Send Test", mail.Test, true);
            ActionButton(capture, "Copy .env", () => { Clipboard.SetText("MAIL_HOST=127.0.0.1\nMAIL_PORT=" + mail.Smtp); return Task.CompletedTask; });
            var subjects = await mail.Inbox();
            if (token != revision) return;
            SectionHeader($"Recent Messages ({subjects.Length}, up to 50)");
            if (subjects.Length == 0) ServiceCard("✉", "#F3EFE9", "#796F67", "Inbox is empty", $"Point your app SMTP to 127.0.0.1:{mail.Smtp} or click Send Test.", null, [], "Inbox empty");
            foreach (var s in subjects) ServiceCard("✉", "#F3E5F5", "#6A3287", s, "Captured locally via Mailpit", null, [Pill("Local", "#F3EFE9", "#655B53")], s);
        }
        else if (File.Exists(LocalMail.Binary))
            ActionButton(capture, "Start Mailpit", mail.Start, true, "#23704F", "#FFFFFF", "#1E6245");
        else
            ServiceCard("!", "#F8EAD8", "#9A5B13", "Install Mailpit 1.35.1 x64", "Extract the verified Windows binary to " + LocalMail.Binary, null, [], "Install Mailpit");
    }

    void ShowTextDialog(string title, string content)
    {
        var box = new TextBox { Text = content, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12), BorderThickness = new Thickness(0), Background = ColorOf("#FFFDF9") };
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
            if (combo.SelectedItem is not Project original) return;
            var p = catalog.Assign(original, tool);
            proxy.Remove(original);
            _ = ResolveAddress(p);
            dialog.DialogResult = true;
            Refresh(p);
            Notice.Show(this, $"Assigned {tool.Display} to {p.Name}.", "Stark Control");
        });
        dialog.ShowDialog();
    }

    async Task RefreshAddresses()
    {
        await Task.WhenAll(catalog.Items.Select(p => p.SelectAddress(proxyPort)));
        if (!closing) Refresh(Selected);
    }
    void RestoreCatalog(string dir)
    {
        if (catalog.Items.Any(p => p.Run?.Reservations.Any() == true)) throw new IOException("Stop projects first.");
        var next = new Catalog(System.IO.Path.Combine(dir, "projects.json")).Items;
        if (next.Select(p => System.IO.Path.GetFullPath(p.Folder)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != next.Count) throw new IOException("Duplicate project folders.");
        foreach (var p in next) p.RepairLegacyChoice();
        if (next.SelectMany(p => p.Domains).Distinct().Count() != next.Sum(p => 1 + p.Aliases.Length) || next.Any(p => !p.ValidDomains || !System.IO.Path.IsPathFullyQualified(p.Folder))) throw new IOException("Invalid catalog.");
        if (!Confirm("Replace the project list with " + next.Count + " entries? A snapshot will be saved first. No projects will start.")) return;
        Inventory.Backup(); var previous = catalog.Items;
        catalog.Items = next;
        try { catalog.Save(); } catch { catalog.Items = previous; throw; }
        foreach (var p in previous) proxy.Remove(p);
        Discover(RefreshAddresses);
    }

    void DatabaseRow(Database db, List<Listener> ports)
    {
        var listener = Postgres.Endpoint(db, ports);
        bool verified = Postgres.MatchesEngine(db, listener);
        bool busy = ports.Any(r => r.Network == "TCP" && r.Port == db.Port);

        var (code, bg, fg, engineLabel) = db.Type switch
        {
            "postgresql" => ("PG", "#E1ECF8", "#2B5E9E", "PostgreSQL"),
            "mysql" => ("MY", "#F8EAD8", "#9A5B13", "MySQL"),
            "redis" => ("RD", "#FCE8E6", "#B13932", "Redis"),
            _ => ("DB", "#EDE7DF", "#57504A", db.Type)
        };

        var pills = new List<Border>
        {
            Pill($"{engineLabel} {db.Version}", bg, fg),
            Pill($":{db.Port}", "#F3EFE9", "#413933"),
            Pill(verified ? $"Running · PID {listener!.Pid}" : busy ? $"Busy · {listener?.Owner ?? "different interface or conflict"}" : "Stopped",
                verified ? "#E3F2E8" : busy ? "#F8EAD8" : "#F3EFE9",
                verified ? "#23704F" : busy ? "#9A5B13" : "#796F67",
                verified ? "#23704F" : busy ? "#B86B52" : "#B5ABA2")
        };

        var (row, footer) = ServiceCardWithFooter(code, bg, fg, db.Name, db.ConnectionUri, db.DBPath, pills, $"{db.Name} {db.Type} {db.Version} {db.Port} {db.ConnectionUri}", verified);

        if (postgres.Starting(db) && !verified) pills.Add(Pill("Startup pending", "#F8EAD8", "#9A5B13"));
        if (db.Supported && !busy && !postgres.Starting(db))
        {
            ActionButton(row, "▶ Start", async () => { await postgres.Start(db); }, true, "#1F6E4A", "#FFFFFF", "#1B5E3F");
        }
        if (db.Supported && verified && db.Available(db.StopClient) && (postgres.Owned(db, listener!) || db.ValidPostgres))
        {
            ActionButton(row, "■ Stop", async () =>
            {
                if (Confirm($"Gracefully stop {engineLabel} ({db.Name}) on :{db.Port}?"))
                    await postgres.Stop(db, allowVerifiedExternal: true);
            }, true, "#FCECEB", "#B13932", "#EFC5C2");
            ActionButton(row, "↻", async () =>
            {
                await Postgres.Restart(Confirm($"Restart {db.Name} on {db.Address}? Active connections will close."),
                    () => postgres.Stop(db, allowVerifiedExternal: true), () => postgres.Start(db));
            }, true, "#FFFFFF", "#2F2925", "#DDD5CA").ToolTip = "Restart " + db.Name;
        }

        if (verified)
        {
            ActionButton(row, "TablePlus ↗", () => { Commands.OpenTablePlus(db); return Task.CompletedTask; }, false, "#FBF0DF", "#9A5B13", "#E9CFA9");
            if (db.ValidMysql)
            {
                ActionButton(row, "phpMyAdmin ↗", async () => await OpenPhpMyAdmin(db), false, "#E1ECF8", "#2B5E9E", "#BFD7F2");
            }
            var cliLabel = db.Type switch { "postgresql" => "psql", "mysql" => "mysql", "redis" => "redis-cli", _ => "CLI" };
            if (db.Available(cliLabel)) ActionButton(row, cliLabel, () => { Commands.OpenDatabaseCli(db); return Task.CompletedTask; });
            else footer.Children.Add(new TextBlock { Text = "Missing " + cliLabel });
            if (!db.Available(db.StopClient)) footer.Children.Add(new TextBlock { Text = "Missing " + db.StopClient });
            else if (!db.ValidPostgres && !postgres.Owned(db, listener!)) footer.Children.Add(new TextBlock { Text = "External service. Stop in original manager." });
        }

        GhostAction(footer, "Copy URL", () => { Clipboard.SetText(db.ConnectionUri); return Task.CompletedTask; });
        if (File.Exists(db.ConfigFile)) GhostAction(footer, "Config", () => { Shell(db.ConfigFile); return Task.CompletedTask; });
        if (Directory.Exists(db.DBPath) && Inventory.Inside(db.DBPath, Inventory.DB)) GhostAction(footer, "Data folder", () => { Shell(db.DBPath); return Task.CompletedTask; });

        if (!db.ValidPostgres || !verified) return;
        if (!db.Available("psql","pg_dump","pg_restore","createdb"))
        {
            footer.Children.Add(new TextBlock { Text = "Missing " + string.Join(", ", new[]{"psql","pg_dump","pg_restore","createdb"}.Where(t => !db.Available(t))) });
            return;
        }
        int fixedControls = 0;
        GhostAction(footer, "Databases", async () =>
        {
            var names = await Postgres.List(db);
            while (footer.Children.Count > fixedControls) footer.Children.RemoveAt(fixedControls);
            var list = new ComboBox { ItemsSource = names.Split('\n').Select(s => s.Trim()).ToArray(), MinWidth = 140, SelectedIndex = 0, Margin = new Thickness(6, 0, 4, 0) };
            footer.Children.Add(list);
            GhostAction(footer, "Back up", async () => { if (Confirm("Save a private local dump of " + list.Text + "?")) Shell(await Postgres.Dump(db, list.Text)); });
        });
        GhostAction(footer, "Restore dump", async () =>
        {
            var select = new OpenFileDialog { InitialDirectory = System.IO.Path.Combine(Inventory.Home, "Backups"), Filter = "Stark PostgreSQL backup|*.dump" };
            if (select.ShowDialog(this) != true || !Confirm("Restore this trusted dump into a NEW database on " + db.Address + "? Dumps can execute arbitrary SQL. Roles and grants are skipped.\n" + select.FileName)) return;
            var restored = await Postgres.Restore(db, select.FileName);
            Notice.Show(this, "Restored to " + restored, "PostgreSQL");
        });
        fixedControls = footer.Children.Count;
    }

    async Task OpenPhpMyAdmin(Database db)
    {
        const int pmaPort = 8081;
        async Task CheckDocker(string id)
        {
            var mapping = await ContainerEngine.Invoke(["port", id, "80/tcp"]);
            var env = await ContainerEngine.Invoke(["inspect", "--format", "{{range .Config.Env}}{{println .}}{{end}}", id]);
            if (!AdminContainer(mapping, env, db.Port)) throw new IOException("Container must map 127.0.0.1:8081 and target " + db.Address);
        }
        async Task VerifyOwner(bool docker)
        {
            if (docker)
                await CheckDocker(await ContainerEngine.Owned("stark-phpmyadmin", default));
            else if (localPma is not { HasExited: false } || !pmaJob.Owns(pmaPort) ||
                !LocalAdminOwned(db, pmaTarget, localPma.Id, await Listener.Read()))
                throw new IOException("Port 8081 is not owned by the selected phpMyAdmin session.");
        }
        async Task OpenVerified(bool docker)
        {
            if (!docker && !Confirm($"Selected MySQL: {db.Address}. Local PHP uses its own server configuration. Confirm that you will select this address in phpMyAdmin.")) return;
            using var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(2) };
            const string url = "http://127.0.0.1:8081/";
            for (int i = 0; i < 40 && !closing; i++)
            {
                if (!docker && localPma is { HasExited: true }) throw new IOException("PHP exited with code " + localPma.ExitCode);
                if (!Inventory.PortBusy(pmaPort)) { await Task.Delay(300); continue; }
                await VerifyOwner(docker);
                try {
                    using var response = await client.GetAsync(url);
                    if (response.IsSuccessStatusCode && (await response.Content.ReadAsStringAsync()).Contains("phpMyAdmin", StringComparison.OrdinalIgnoreCase))
                    {
                        await VerifyOwner(docker);
                        if (!closing) Shell(url);
                        return;
                    }
                }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException) { }
                await Task.Delay(300);
            }
            throw new IOException("phpMyAdmin did not become ready.");
        }
        if (Inventory.PortBusy(pmaPort))
        {
            if (localPma is not { HasExited: false } && Runner.Find("docker.exe") == null) throw new IOException("Port 8081 is already in use.");
            await OpenVerified(localPma is not { HasExited: false });
            return;
        }

        // 1. Prefer local PHP phpMyAdmin installation (zero Docker needed!)
        string localDir = settings.PhpMyAdminPath;
        if (string.IsNullOrWhiteSpace(localDir) || !File.Exists(System.IO.Path.Combine(localDir, "index.php")))
        {
            var matches = catalog.Items.Where(p =>
                p.Name.Contains("phpmyadmin", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(System.IO.Path.Combine(p.Folder, "index.php"))).ToList();
            if (matches.Count > 0 || !string.IsNullOrWhiteSpace(localDir))
            {
                if (!Confirm("Choose a trusted local phpMyAdmin installation? Cancel this action to use Docker.")) localDir = "";
                else
                {
                    localDir = Pick() ?? "";
                    if (localDir == "") return;
                    if (!File.Exists(System.IO.Path.Combine(localDir, "index.php"))) throw new IOException("Missing index.php.");
                }
            }
        }
        if (!string.IsNullOrWhiteSpace(localDir) && File.Exists(System.IO.Path.Combine(localDir, "index.php")))
        {
            if (!Confirm($"Serve phpMyAdmin from {localDir}? Verify that its configuration points to {db.Address}.")) return;
            if (localDir != settings.PhpMyAdminPath) { settings.PhpMyAdminPath = localDir; settings.Save(); }
            var php = settings.GetDefault("PHP");
            if (string.IsNullOrEmpty(php) || !File.Exists(php))
                php = (await Task.Run(Inventory.Scan)).FirstOrDefault(t => t.Name == "PHP")?.Path ?? "";
            if (string.IsNullOrEmpty(php))
                throw new IOException("PHP executable not found. Configure PHP in Runtimes.");
            if (localPma is { HasExited: false })
            {
                await OpenVerified(false);
                return;
            }
            var si = Commands.Info(php, "-S", $"127.0.0.1:{pmaPort}", "-t", localDir);
            si.WorkingDirectory = localDir;
            si.CreateNoWindow = true;
            localPma?.Dispose();
            localPma = Process.Start(si) ?? throw new IOException("PHP could not start.");
            try { pmaJob.Attach(localPma); }
            catch { if (!localPma.HasExited) localPma.Kill(); throw; }
            pmaTarget = db;
            await OpenVerified(false);
            return;
        }

        // 2. Fallback to Docker phpMyAdmin container
        try
        {
            var state = await ContainerEngine.Invoke(["inspect", "--format", "{{.State.Status}}", "stark-phpmyadmin"]);
            if (state.Equals("running", StringComparison.OrdinalIgnoreCase))
            {
                await OpenVerified(localPma is not { HasExited: false });
                return;
            }
            if (Confirm(Local($"Start existing stark-phpmyadmin container on http://127.0.0.1:{pmaPort}/?", $"تشغيل حاوية stark-phpmyadmin الموجودة على http://127.0.0.1:{pmaPort}/؟")))
            {
                var owned = await ContainerEngine.Owned("stark-phpmyadmin", default);
                var configured = await ContainerEngine.Invoke(["inspect","--format","{{range .Config.Env}}{{println .}}{{end}}",owned]);
                var bindings = await ContainerEngine.Invoke(["inspect","--format","{{range index .HostConfig.PortBindings \"80/tcp\"}}{{println .HostIp .HostPort}}{{end}}", owned]);
                if (!AdminContainer(bindings.Replace(" ", ":"), configured, db.Port)) throw new IOException("Existing container settings do not match the selected instance.");
                await ContainerEngine.Invoke(["start", owned]);
                await OpenVerified(localPma is not { HasExited: false });
            }
            return;
        }
        catch (IOException ex) when (ex.Message.Contains("No such", StringComparison.OrdinalIgnoreCase)) { }

        if (!Confirm(Local(
            $"Launch phpMyAdmin (Docker) on http://127.0.0.1:{pmaPort}/ connected to MySQL :{db.Port}?\n\nMake sure Docker Desktop is running (or register a local phpMyAdmin folder).",
            $"تشغيل phpMyAdmin عبر Docker على http://127.0.0.1:{pmaPort}/ وربطه بـ MySQL على المنفذ {db.Port}؟\n\nتأكد من تشغيل Docker Desktop أولًا.")))
            return;

        await ContainerEngine.Invoke([
            "run", "-d", "--name", "stark-phpmyadmin", "--label", "stark.control=managed",
            "--add-host=host.docker.internal:host-gateway",
            "-e", "PMA_ARBITRARY=1",
            "-e", "PMA_HOST=host.docker.internal",
            "-e", "PMA_PORT=" + db.Port,
            "-p", $"127.0.0.1:{pmaPort}:80",
            "phpmyadmin:5.2.2"
        ]);
        await Task.Delay(300);
        await OpenVerified(localPma is not { HasExited: false });
    }
}
