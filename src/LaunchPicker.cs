using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
namespace Stark;

internal partial class LaunchPicker : Window
{
    readonly List<(Project Project, Service[] Plan, CheckBox Check)> rows = [];
    readonly bool group;
    public IEnumerable<(Project Project, Service[] Plan)> Selected => rows.Where(row => row.Check.IsChecked == true).Select(row => (row.Project, row.Plan));
    static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    public LaunchPicker(Desktop owner, List<Project> projects, bool group)
    {
        InitializeComponent();
        Owner = owner; this.group = group;
        Title = group ? "Start projects" : "Start project";
        Subtitle.Text = group ? "Choose projects to run together. Stark Control remembers your selection." : "Review the command before starting this project.";
        Height = Math.Min(SystemParameters.WorkArea.Height - 40, group ? 680 : 390);
        Toolbar.Visibility = group ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in new[] { SelectButton, ClearButton, CancelButton }) button.Style = (Style)owner.FindResource(typeof(Button));
        ActionButton.Style = (Style)owner.FindResource("Primary");
        foreach (var p in projects.OrderByDescending(p => p.InGroup))
        {
            Service[] plan = [];
            string? issue = null;
            try { plan = Service.Plan(p); foreach (var service in plan) CheckTools(service, p); }
            catch (Exception e) { issue = e.Message; }
            var item = new CheckBox { Style = (Style)FindResource("Option"), IsEnabled = issue == null, Tag = p };
            AutomationProperties.SetName(item, p.Name);
            var content = new DockPanel();
            item.Content = content;
            var pill = new Border { Background = Paint(issue == null ? p.Tint : "#F6EFE4"), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 5, 9, 5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            pill.Child = new TextBlock { Text = issue != null ? "Unavailable" : plan.Length > 1 ? "Web + API" : p.Platform, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Paint(issue == null ? p.Ink : "#865D27") };
            DockPanel.SetDock(pill, Dock.Right); content.Children.Add(pill);
            var label = new StackPanel();
            content.Children.Add(label);
            label.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint(issue == null ? "#26211D" : "#645D55") });
            var commands = string.Join("    +    ", plan.Select(s => s.Package.Native ? s.Package.Command + "   ·   " + s.Package.RuntimePath : s.Package.Command));
            label.Children.Add(new TextBlock { Text = issue ?? commands, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint(issue == null ? "#695F57" : "#89552D"), FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
            item.ToolTip = issue == null ? string.Join("\n", plan.Select(s => s.Description)) : p.Folder + "\n" + issue;
            ToolTipService.SetShowOnDisabled(item, true);
            ToolTipService.SetInitialShowDelay(item, 250);
            (issue == null ? Ready : Blocked).Children.Add(item);
            if (issue != null) continue;
            rows.Add((p, plan, item)); item.IsChecked = !group || p.InGroup;
            item.Checked += (_, _) => Count(); item.Unchecked += (_, _) => Count();
        }
        Refresh();
    }
    void Filter(object sender, TextChangedEventArgs e) { if (IsLoaded) Refresh(); }
    void Refresh()
    {
        var query = Query.Text.Trim();
        Placeholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        int Show(StackPanel panel)
        {
            int n = 0;
            foreach (CheckBox box in panel.Children)
            {
                var p = (Project)box.Tag;
                bool match = (p.Name + " " + p.Framework + " " + p.Platform + " " + p.Domain).Contains(query, StringComparison.OrdinalIgnoreCase);
                box.Visibility = match ? Visibility.Visible : Visibility.Collapsed; if (match) n++;
            }
            return n;
        }
        int enabled = Show(Ready), blocked = Show(Blocked);
        ReadyHeading.Text = Appearance.Rtl ? $"جاهز للتشغيل · {enabled}" : $"Ready to start   ·   {enabled}";
        BlockedHeading.Text = Appearance.Rtl ? $"يحتاج مراجعة · {blocked}" : $"Needs attention   ·   {blocked}";
        ReadyCard.Visibility = ReadyHeading.Visibility = enabled > 0 ? Visibility.Visible : Visibility.Collapsed;
        BlockedCard.Visibility = BlockedHeading.Visibility = blocked > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoResults.Visibility = enabled + blocked == 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectButton.Content = Appearance.T(query.Length > 0 ? "Select visible" : "Select all");
        SelectButton.IsEnabled = enabled > 0;
        Viewport.ScrollToTop(); Count();
    }
    void Count()
    {
        int n = Selected.Count();
        CountLabel.Text = n == 1 ? "1 project selected" : $"{n} projects selected";
        int hidden = rows.Count(row => row.Check.IsChecked == true && row.Check.Visibility != Visibility.Visible);
        if (hidden > 0) CountLabel.Text += $" · {hidden} hidden";
        ActionButton.IsEnabled = ClearButton.IsEnabled = n > 0;
        ActionButton.Content = n < 2 ? "Start project" : $"Start {n} projects";
        if (Appearance.Rtl)
        {
            CountLabel.Text = $"المشاريع المحددة · {n}" + (hidden > 0 ? $" · المخفية {hidden}" : "");
            ActionButton.Content = n == 1 ? "تشغيل المشروع" : $"تشغيل المشاريع ({n})";
        }
    }
    void SelectAll(object sender, RoutedEventArgs e) { foreach (var row in rows.Where(x => x.Check.Visibility == Visibility.Visible)) row.Check.IsChecked = true; }
    void Clear(object sender, RoutedEventArgs e) { foreach (var row in rows) row.Check.IsChecked = false; }
    void Launch(object sender, RoutedEventArgs e)
    {
        if (group) foreach (var row in rows) row.Project.InGroup = row.Check.IsChecked == true;
        DialogResult = true;
    }
    internal static void CheckTools(Service service, Project root, bool ownRestart = false)
    {
        var pkg = service.Package;
        if (!pkg.Native && Runner.Find(pkg.Manager + ".cmd", pkg.NodeFolder) == null && Runner.Find(pkg.Manager + ".exe", pkg.NodeFolder) == null)
            throw new IOException("Cannot find " + pkg.Manager + " on PATH.");
        var tool = pkg.Framework switch { "next" => "next", "vite" => "vite", "react" or "vue" or "svelte" when pkg.UsesVite(service.Script) => "vite", "@nestjs/core" => "nest", _ => null };
        if (tool == null) return;
        bool Installed(string directory) => File.Exists(Path.Combine(directory, "node_modules", ".bin", tool + ".cmd"));
        if (!Installed(pkg.Folder) && !Installed(root.Folder) && !File.Exists(Path.Combine(pkg.Folder, ".pnp.cjs")))
            throw new Exception($"Install dependencies to use {tool}.");
        if (tool != "next" || ownRestart) return;
        var path = Path.Combine(pkg.Folder, ".next", "dev", "lock");
        if (!File.Exists(path)) return;
        try { using var probe = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); }
        catch (IOException) { throw new Exception("Close the other Next.js instance first."); }
    }
}
