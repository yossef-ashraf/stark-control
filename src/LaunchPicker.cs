using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Stark;

internal sealed class LaunchPicker : Window
{
    readonly List<(Project Project, Service[] Plan, CheckBox Check)> rows = [];
    public IEnumerable<(Project Project, Service[] Plan)> Selected => rows.Where(row => row.Check.IsChecked == true).Select(row => (row.Project, row.Plan));

    public LaunchPicker(Desktop owner, List<Project> projects, bool group)
    {
        Title = group ? "Start projects" : "Start project";
        Owner = owner; Icon = owner.Icon; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 660; Height = group ? 620 : 380; MinWidth = 500; MinHeight = 320;
        Background = owner.Background; FontFamily = owner.FontFamily;
        var layout = new DockPanel { Margin = new Thickness(22) };
        Content = layout;
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = Title, FontSize = 23, FontWeight = FontWeights.Bold });
        header.Children.Add(new TextBlock { Text = group ? "Choose trusted projects. Your selection is saved for next time." : "Review the scripts and their working folders before starting.", Margin = new Thickness(0, 5, 0, 14) });
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var action = new Button { Style = (Style)owner.FindResource("Primary"), Padding = new Thickness(18, 9, 18, 9) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var controls = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(action, Dock.Right); controls.Children.Add(action);
        DockPanel.SetDock(cancel, Dock.Right); controls.Children.Add(cancel);
        if (group)
        {
            var all = new Button { Content = "Select all" };
            var none = new Button { Content = "Clear" };
            all.Click += (_, _) => rows.ForEach(x => x.Check.IsChecked = true);
            none.Click += (_, _) => rows.ForEach(x => x.Check.IsChecked = false);
            controls.Children.Add(all); controls.Children.Add(none);
        }
        footer.Children.Add(new TextBlock { Text = "Package scripts and their hooks run with your Windows permissions.", Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.DimGray });
        footer.Children.Add(controls);
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var stack = new StackPanel();
        layout.Children.Add(new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Count() { int n = Selected.Count(); action.IsEnabled = n > 0; action.Content = n == 1 ? "Start project" : $"Start {n} projects"; }
        foreach (var project in projects)
        {
            var card = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(13) };
            var body = new StackPanel();
            card.Child = body; stack.Children.Add(card);
            var check = new CheckBox { Content = project.Name, FontWeight = FontWeights.SemiBold, FontSize = 14 };
            body.Children.Add(check);
            try
            {
                var services = Service.Plan(project);
                foreach (var service in services)
                {
                    CheckTools(service, project);
                    body.Children.Add(new TextBlock { Text = service.Description, Margin = new Thickness(18, 4, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, FontSize = 12 });
                }
                rows.Add((project, services, check));
                check.IsChecked = !group || project.InGroup;
                check.Checked += (_, _) => Count(); check.Unchecked += (_, _) => Count();
            }
            catch (Exception ex)
            {
                check.IsEnabled = false;
                body.Children.Add(new TextBlock { Text = ex.Message, Foreground = Brushes.Sienna, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 5, 0, 0) });
            }
        }
        Count();
        action.Click += (_, _) =>
        {
            if (group) foreach (var row in rows) row.Project.InGroup = row.Check.IsChecked == true;
            DialogResult = true;
        };
    }

    static void CheckTools(Service service, Project root)
    {
        var pkg = service.Package;
        var tool = pkg.Framework switch { "next" => "next", "vite" => "vite", "@nestjs/core" => "nest", _ => null };
        if (tool == null) return;
        bool Installed(string directory) => File.Exists(Path.Combine(directory, "node_modules", ".bin", tool + ".cmd"));
        if (!Installed(pkg.Folder) && !Installed(root.Folder) && !File.Exists(Path.Combine(pkg.Folder, ".pnp.cjs")))
            throw new Exception($"Missing {tool} in {pkg.Folder}. Install dependencies first.");
        if (tool != "next") return;
        var path = Path.Combine(pkg.Folder, ".next", "dev", "lock");
        if (!File.Exists(path)) return;
        try { using var probe = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); }
        catch (IOException) { throw new Exception("Next.js already has an active dev lock. Close that instance to manage it here."); }
    }
}
