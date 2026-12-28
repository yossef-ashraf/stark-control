using System.Windows;
using System.Windows.Controls;
namespace Stark;

partial class Desktop
{
    void DriverTools(object sender, RoutedEventArgs args) => Safe(() =>
    {
        var registry = Drivers.Current;
        var project = Selected;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var window = new Window
        {
            Owner = this,
            Title = "Runtime drivers",
            Width = 650,
            Height = 610,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        void Label(string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 5) });
        Button ActionButton(string caption)
        {
            var button = new Button { Content = caption, Padding = new Thickness(10), Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(button);
            return button;
        }
        if (registry.Error != null) Label("Custom drivers disabled • " + registry.Error);
        Label("Runtime");
        var language = new ComboBox { ItemsSource = registry.Adapters.Values.Select(a => a.Provider).Distinct().Order().ToArray(), Padding = new Thickness(7) };
        panel.Children.Add(language);
        var group = new ComboBox { ItemsSource = new[] { "Frontend", "Backend", "Full Stack", "All" }, SelectedIndex = 3, Padding = new Thickness(7) };
        panel.Children.Add(group);
        Label("Framework / template");
        var stack = new ComboBox { ItemsSource = registry.Adapters.Keys.ToArray(), Padding = new Thickness(7) };
        panel.Children.Add(stack);
        Label("Action");
        var action = new ComboBox { Padding = new Thickness(7) };
        panel.Children.Add(action);
        var name = new TextBox { Text = "myapp", Padding = new Thickness(7) };
        panel.Children.Add(name);
        var git = new CheckBox { Content = "Initialize Git after creation", Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(git);
        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(preview);
        var run = ActionButton("Run in terminal");
        var commands = new Dictionary<string, string>();
        string Key() => (string)stack.SelectedItem;
        Adapter Definition() => registry.Adapters[Key()];
        bool Creating() => action.SelectedItem as string == "Create";
        bool Matches() => project != null && project.Framework == Key();
        string Command() => Drivers.Expand(commands[(string)action.SelectedItem].Replace("{name}", name.Text),
            project?.Port ?? 0, project is { ValidDomains: true } ? project.Domain : "");
        string Bin()
        {
            if (Matches()) return project!.Native ? Path.GetDirectoryName(project.RuntimePath) ?? "" : project.NodeFolder;
            var preferred = settings.GetDefault(Definition().Provider);
            return preferred == "" ? "" : Path.GetDirectoryName(preferred) ?? "";
        }
        void RefreshPreview()
        {
            if (action.SelectedItem == null) return;
            git.Visibility = name.Visibility = Creating() ? Visibility.Visible : Visibility.Collapsed;
            var scope = Creating() ? "Choose a parent folder after clicking Run" : Matches() ? project!.Folder : "Choose a working folder after clicking Run";
            preview.Text = scope + "\n" + (Bin() == "" ? "System PATH" : Bin()) + "\n\n" + Command() +
                (Creating() ? "\nFiles • " + string.Join(", ", Definition().Files.Keys) : "");
        }
        stack.SelectionChanged += (_, _) =>
        {
            if (stack.SelectedItem == null) return;
            var a = Definition();
            commands = new(registry.Providers[a.Provider].Actions);
            foreach (var pair in a.Actions) commands[pair.Key] = pair.Value;
            if (a.Create != "") commands["Create"] = a.Create;
            action.ItemsSource = commands.Keys.ToArray();
            action.SelectedItem = commands.ContainsKey("Create") && !Matches() ? "Create" : commands.Keys.First();
        };
        action.SelectionChanged += (_, _) => RefreshPreview();
        name.TextChanged += (_, _) => RefreshPreview();
        void Filter()
        {
            group.Visibility = (string)language.SelectedItem == "Node.js" ? Visibility.Visible : Visibility.Collapsed;
            string Group(string key) => key switch
            {
                "express" or "@nestjs/core" or "fastify" or "@adonisjs/core" => "Backend",
                "next" or "nuxt" or "@sveltejs/kit" => "Full Stack",
                _ => "Frontend"
            };
            var list = registry.Adapters.Where(x => x.Value.Provider == (string)language.SelectedItem &&
                (group.Visibility != Visibility.Visible || group.SelectedIndex == 3 || Group(x.Key) == (string)group.SelectedItem)).Select(x => x.Key).ToList();
            stack.ItemsSource = list;
            stack.SelectedItem = project != null && list.Contains(project.Framework) ? project.Framework : list.First();
        }
        language.SelectionChanged += (_, _) => Filter();
        group.SelectionChanged += (_, _) => Filter();
        language.SelectedItem = project != null && registry.Adapters.TryGetValue(project.Framework, out var current) ? current.Provider : "Node.js";
        if (sender == CreateProject) action.SelectedItem = "Create";
        run.Click += (_, _) => Safe(() =>
        {
            if (!Regex.IsMatch(name.Text, @"\A[a-zA-Z][a-zA-Z0-9_-]{0,62}\z"))
                throw new IOException("Use a simple project name starting with a letter.");
            var folder = !Creating() && Matches() ? project!.Folder : Pick();
            if (folder == null) return;
            if (!Confirm($"Run with your Windows permissions in {folder}?\n\n{Command()}")) return;
            string? created = null;
            if (Creating())
            {
                var target = created = Drivers.Child(folder, name.Text);
                if (File.Exists(target + ".zip")) throw new IOException("An archive with this name already exists.");
                if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Choose an unused name.");
                if (Definition().Files.Count > 0)
                {
                    Drivers.Scaffold(target, Definition(), name.Text);
                    folder = target;
                }
            }
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), (Creating() ? "/D /C " : "/D /K ") + Command())
            { WorkingDirectory = folder, UseShellExecute = false };
            PortableTools.SetPath(info, Bin());
            var process = Process.Start(info) ?? throw new IOException("Cannot start command");
            if (created == null) { process.Dispose(); return; }
            _ = FinishCreation(process, created, git.IsChecked == true);
        });
        async Task FinishCreation(Process process, string folder, bool init)
        {
            panel.IsEnabled = false;
            preview.Text = "Creating project… See terminal for progress.";
            try
            {
                using (process)
                {
                    await process.WaitForExitAsync();
                    if (process.ExitCode != 0) throw new IOException("Creation exited with code " + process.ExitCode + ". Check the terminal and project files before retrying.");
                }
                if (init) await Commands.Run(Runner.Find("git.exe") ?? throw new IOException("Git not found."), "-C", folder, "init");
                var item = await Task.Run(() => Project.Read(folder));
                if (!window.IsVisible) return;
                window.Close();
                Configure(item);
            }
            catch (Exception ex) { if (window.IsVisible) Notice.Error(window, ex.Message); }
            finally { panel.IsEnabled = true; RefreshPreview(); }
        }
        ActionButton("Open driver folder").Click += (_, _) => Safe(() =>
        {
            Directory.CreateDirectory(Inventory.Home);
            Process.Start(new ProcessStartInfo(Inventory.Home) { UseShellExecute = true });
        });
        Label("Use trusted folders and drivers only. Commands can install software or change data. Review project settings after creation. Start servers from the project list for managed ports, HTTPS and logs.");
        ActionButton("Edit custom drivers • restart to reload").Click += (_, _) => Safe(() =>
        {
            Directory.CreateDirectory(Inventory.Home);
            if (!File.Exists(Drivers.Custom)) File.WriteAllText(Drivers.Custom, "{\n  \"Providers\": {},\n  \"Adapters\": {}\n}");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { ArgumentList = { Drivers.Custom } });
        });
        window.ShowDialog();
    });
}