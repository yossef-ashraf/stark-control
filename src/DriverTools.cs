using static Stark.ComposeTemplates;
using System.Text;
using System.Windows;
using System.Windows.Controls;
namespace Stark;

partial class Desktop
{
    internal static void ApplyCreatedRuntime(Project item, string chosenExe)
    {
        if (chosenExe == "System PATH")
        {
            if (!item.Native) item.NodeFolder = "";
            else if (item.Runtime != "Python" || !File.Exists(Path.Combine(item.Folder, ".venv","Scripts","python.exe")))
                item.RuntimePath = Runner.Find(item.Binary) ?? "";
            return;
        }
        if (!File.Exists(chosenExe)) throw new IOException("Runtime missing: " + chosenExe);
        if (!item.Native) item.NodeFolder = Path.GetDirectoryName(chosenExe) ?? "";
        else
        {
            var venv = Path.Combine(item.Folder, ".venv", "Scripts", "python.exe");
            item.RuntimePath = item.Runtime == "Python" && File.Exists(venv) ? venv : chosenExe;
        }
    }

    void DriverTools(object sender, RoutedEventArgs args) => Discover(async () =>
    {
        var tools = await Task.Run(Inventory.Scan);
        if (!closing) ShowDriverTools(tools, sender);
    });

    void ShowDriverTools(List<Tool> allTools, object sender)
    {
        var registry = Drivers.Current;
        var project = Selected;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var window = new Window
        {
            Owner = this,
            Title = "Runtime drivers",
            Width = 700,
            Height = 700,
            MinWidth = 560,
            MinHeight = 520,
            MaxHeight = SystemParameters.WorkArea.Height - 24,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        void Label(string text) => panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 5) });
        Button ActionButton(string caption, bool primary = false)
        {
            var button = new Button { Content = caption, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 10, 6, 0) };
            if (primary) button.Style = (Style)FindResource("Primary");
            return button;
        }
        if (registry.Error != null) Label("Custom drivers disabled • " + registry.Error);

        // 1. Language / Runtime + Framework
        Label("Runtime");
        var language = new ComboBox { ItemsSource = registry.Adapters.Values.Select(a => a.Provider).Distinct().Order().ToArray(), Padding = new Thickness(7) };
        panel.Children.Add(language);
        var group = new ComboBox { ItemsSource = new[] { "Frontend", "Backend", "Full Stack", "All" }, SelectedIndex = 3, Padding = new Thickness(7), Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(group);

        Label("Framework / template");
        var stack = new ComboBox { ItemsSource = registry.Adapters.Keys.ToArray(), Padding = new Thickness(7) };
        panel.Children.Add(stack);

        // 2. Installed Runtime Version Picker
        var verLabel = new TextBlock { Text = Local("Installed version / executable", "الإصدار المثبت / الملف التنفيذي"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 5) };
        panel.Children.Add(verLabel);
        var versionBox = new ComboBox { IsEditable = true, Padding = new Thickness(7) };
        panel.Children.Add(versionBox);
        var verMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 3. Action (Create / Build / Test / ...)
        Label("Action");
        var action = new ComboBox { Padding = new Thickness(7) };
        panel.Children.Add(action);

        // 4. Project Name + Execution Mode (Without Docker vs With Docker!)
        var createPanel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(createPanel);
        createPanel.Children.Add(new TextBlock { Text = "Project name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 5) });
        var name = new TextBox { Text = "myapp", Padding = new Thickness(7), FlowDirection = FlowDirection.LeftToRight };
        createPanel.Children.Add(name);

        createPanel.Children.Add(new TextBlock { Text = Local("Environment mode", "بيئة التشغيل"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 5) });
        var modeBox = new ComboBox
        {
            ItemsSource = new[]
            {
                Local("Native (Without Docker — Local Runtime)", "محلي بدون Docker (بيئة التشغيل المثبتة)"),
                Local("Docker preview (local tools required, verify framework)", "Docker تجريبي (يتطلب أدوات محلية، تحقّق من توافق الإطار)")
            },
            SelectedIndex = 0,
            Padding = new Thickness(7)
        };
        createPanel.Children.Add(modeBox);

        var dockerServicesPanel = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 10, 0, 0),
            Visibility = Visibility.Collapsed
        };
        dockerServicesPanel.SetResourceReference(Border.BackgroundProperty, "BgSurfaceSubtle");
        dockerServicesPanel.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
        var dsStack = new StackPanel();
        dsStack.Children.Add(new TextBlock { Text = Local("Include Docker Compose services:", "إضافة خدمات Docker Compose:"), FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
        var dsChecks = new WrapPanel();
        var chkPg = new CheckBox { Content = "PostgreSQL 17", Margin = new Thickness(0, 0, 14, 6) };
        var chkMysql = new CheckBox { Content = "MySQL 8.4", Margin = new Thickness(0, 0, 14, 6) };
        var chkRedis = new CheckBox { Content = "Redis 7", Margin = new Thickness(0, 0, 14, 6) };
        var chkPma = new CheckBox { Content = "phpMyAdmin (:8081)", Margin = new Thickness(0, 0, 14, 6) };
        var chkMail = new CheckBox { Content = "Mailpit", Margin = new Thickness(0, 0, 14, 6) };
        var chkStartDocker = new CheckBox { Content = Local("Run docker compose up -d after creation", "تشغيل docker compose up -d بعد الإنشاء"), Margin = new Thickness(0, 6, 0, 0) };
        dsChecks.Children.Add(chkPg); dsChecks.Children.Add(chkMysql); dsChecks.Children.Add(chkRedis); dsChecks.Children.Add(chkPma); dsChecks.Children.Add(chkMail);
        dsStack.Children.Add(dsChecks);
        dsStack.Children.Add(chkStartDocker);
        dockerServicesPanel.Child = dsStack;
        createPanel.Children.Add(dockerServicesPanel);

        var git = new CheckBox { Content = "Initialize Git after creation", Margin = new Thickness(0, 10, 0, 0) };
        createPanel.Children.Add(git);

        var previewBorder = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 12, 0, 0) };
        previewBorder.SetResourceReference(Border.BackgroundProperty, "BgCard");
        previewBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");
        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 11.5 };
        previewBorder.Child = preview;
        panel.Children.Add(previewBorder);

        var btnBar = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var run = ActionButton("Run in terminal", true);
        var openFolder = ActionButton("Open driver folder");
        var editCustom = ActionButton("Edit custom drivers • restart to reload");
        btnBar.Children.Add(run); btnBar.Children.Add(openFolder); btnBar.Children.Add(editCustom);
        panel.Children.Add(btnBar);

        var commands = new Dictionary<string, string>();
        string Key() => (string)stack.SelectedItem;
        Adapter Definition() => registry.Adapters[Key()];
        bool Creating() => action.SelectedItem as string == "Create";
        bool UseDocker() => Creating() && modeBox.SelectedIndex == 1;
        bool Matches() => project != null && project.Framework == Key();
        string Command() => Drivers.Expand(commands[(string)action.SelectedItem].Replace("{name}", name.Text),
            project?.Port ?? 0, project is { ValidDomains: true } ? project.Domain : "");
        string SelectedRuntimeExe()
        {
            var txt = versionBox.Text.Trim();
            return verMap.TryGetValue(txt, out var mapped) ? mapped : txt;
        }
        string Bin()
        {
            var chosen = SelectedRuntimeExe();
            return chosen == "System PATH" ? "" : Path.GetDirectoryName(chosen) ?? "";
        }
        void PopulateVersions(string provider)
        {
            verMap.Clear();
            var items = new List<string> { "System PATH" };
            var matches = allTools.Where(t => provider == "Static" ? t.Name is "Nginx" or "Caddy" or "Apache" : t.Name.Equals(provider, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var t in matches)
            {
                var lbl = $"{t.Display}  —  {t.Path}";
                if (verMap.TryAdd(lbl, t.Path)) items.Add(lbl);
            }
            versionBox.ItemsSource = items;
            var def = project?.Runtime == provider && sender != CreateProject && sender != HeaderNewProject
                ? project.Native ? project.RuntimePath : Path.Combine(project.NodeFolder, "node.exe")
                : settings.GetDefault(provider);
            var defLbl = verMap.FirstOrDefault(kv => kv.Value.Equals(def, StringComparison.OrdinalIgnoreCase)).Key;
            versionBox.Text = defLbl ?? items.First();
        }
        void RefreshPreview()
        {
            if (action.SelectedItem == null) return;
            createPanel.Visibility = Creating() ? Visibility.Visible : Visibility.Collapsed;
            dockerServicesPanel.Visibility = UseDocker() ? Visibility.Visible : Visibility.Collapsed;
            var scope = Creating() ? "Choose parent folder after clicking Run" : Matches() ? project!.Folder : "Choose working folder after clicking Run";
            var extraFiles = Definition().Files.Keys.ToList();
            if (UseDocker()) { extraFiles.Add("Dockerfile"); extraFiles.Add("docker-compose.yml"); }
            preview.Text = scope + "\nRuntime: " + (Bin() == "" ? "System PATH" : Bin()) + "\nMode: " + (UseDocker() ? "Docker Compose" : "Native (Local)") +
                "\n\n" + Command() + (Creating() && extraFiles.Count > 0 ? "\nFiles: " + string.Join(", ", extraFiles) : "");
        }
        stack.SelectionChanged += (_, _) =>
        {
            if (stack.SelectedItem == null) return;
            var a = Definition();
            commands = new(registry.Providers[a.Provider].Actions);
            if (a.Provider == "Node.js" && Matches() && project!.Manager is "pnpm" or "yarn" or "bun")
                foreach (var key in new[]{"Dependencies","Build","Test"}) commands[key] = commands[key].Replace("npm ", project.Manager + " ");
            foreach (var pair in a.Actions) commands[pair.Key] = pair.Value;
            if (a.Create != "") commands["Create"] = a.Create;
            action.ItemsSource = commands.Keys.ToArray();
            action.SelectedItem = commands.ContainsKey("Create") && (!Matches() || sender == CreateProject || sender == HeaderNewProject) ? "Create" : commands.Keys.First();
        };
        action.SelectionChanged += (_, _) => RefreshPreview();
        modeBox.SelectionChanged += (_, _) => RefreshPreview();
        versionBox.SelectionChanged += (_, _) => RefreshPreview();
        name.TextChanged += (_, _) => RefreshPreview();
        void Filter()
        {
            var lang = (string)language.SelectedItem;
            PopulateVersions(lang);
            group.Visibility = lang == "Node.js" ? Visibility.Visible : Visibility.Collapsed;
            string Group(string key) => key switch
            {
                "express" or "@nestjs/core" or "fastify" or "@adonisjs/core" => "Backend",
                "next" or "nuxt" or "@sveltejs/kit" => "Full Stack",
                _ => "Frontend"
            };
            var list = registry.Adapters.Where(x => x.Value.Provider == lang &&
                (group.Visibility != Visibility.Visible || group.SelectedIndex == 3 || Group(x.Key) == (string)group.SelectedItem)).Select(x => x.Key).ToList();
            stack.ItemsSource = list;
            stack.SelectedItem = project != null && list.Contains(project.Framework) ? project.Framework : list.First();
        }
        language.SelectionChanged += (_, _) => Filter();
        group.SelectionChanged += (_, _) => Filter();
        language.SelectedItem = project != null && registry.Adapters.TryGetValue(project.Framework, out var current) ? current.Provider : "Node.js";
        if (sender == CreateProject || sender == HeaderNewProject) action.SelectedItem = "Create";

        bool creationDone = false;
        run.Click += (_, _) => Safe(() =>
        {
            if (!Regex.IsMatch(name.Text, @"\A[a-zA-Z][a-zA-Z0-9_-]{0,62}\z"))
                throw new IOException("Use a simple project name starting with a letter.");
            var runtime = SelectedRuntimeExe();
            if (runtime != "System PATH" && (!Path.IsPathFullyQualified(runtime) || !File.Exists(runtime) ||
                !Path.GetFileName(runtime).Equals(registry.Providers[Definition().Provider].Exe, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Select an existing runtime executable for this provider.");
            var folder = !Creating() && Matches() ? project!.Folder : Pick();
            if (folder == null) return;
            if (!Confirm($"Run with your Windows permissions in {folder}? Runtime: {runtime}. Local creation commands run first, including in Docker mode.\n\n{Command()}")) return;
            string? created = null;
            bool wantDocker = UseDocker();
            var chosenExe = SelectedRuntimeExe();
            var chosenProvider = Definition().Provider;
            var chosenKey = Key();
            var chosenPort = Definition().Port;
            bool dPg = chkPg.IsChecked == true, dMy = chkMysql.IsChecked == true, dRd = chkRedis.IsChecked == true, dPma = chkPma.IsChecked == true, dMail = chkMail.IsChecked == true, dUp = chkStartDocker.IsChecked == true;

            if (Creating())
            {
                var target = created = Drivers.Child(folder, name.Text);
                if (File.Exists(target + ".zip")) throw new IOException("An archive with this name already exists.");
                if (Directory.Exists(target) && Project.Supported(target))
                {
                    if (Confirm("A project exists here. Import it without rerunning creation?\n" + target)) Discover(() => ReviewFolder(target));
                    return;
                }
                if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Review existing folder before retrying: " + target);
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
            _ = FinishCreation(process, created, git.IsChecked == true, wantDocker, chosenProvider, chosenKey, name.Text, chosenPort, chosenExe, dPg, dMy, dRd, dPma, dMail, dUp);
        });

        async Task FinishCreation(Process process, string folder, bool init, bool withDocker, string provider, string fwKey, string projName, int defPort, string chosenExe, bool dPg, bool dMy, bool dRd, bool dPma, bool dMail, bool dUp)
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
                if (withDocker)
                {
                    Directory.CreateDirectory(folder);
                    var (df, compose) = BuildDockerFiles(provider, fwKey, projName.ToLowerInvariant(), defPort, dPg, dMy, dRd, dPma, dMail, provider == "Node.js" ? Project.Read(folder) : null);
                    var dfPath = Path.Combine(folder, "Dockerfile");
                    var cpPath = Path.Combine(folder, "docker-compose.yml");
                    var ignore = Path.Combine(folder, ".dockerignore");
                    if (!File.Exists(ignore)) File.WriteAllText(ignore, IgnorePatterns);
                    else if (!Confirm("An existing .dockerignore will be preserved. Review it for private files before building. Continue?")) return;
                    if (File.Exists(dfPath) || File.Exists(cpPath)) throw new IOException("Docker files already exist. Review them before starting Compose.");
                    File.WriteAllText(dfPath, df);
                    if (!File.Exists(cpPath)) File.WriteAllText(cpPath, compose);
                    if (dPg || dMy) ComposeKey(folder);
                    if (dUp && Confirm("Build and start these loopback mappings?\n" + string.Join("\n", compose.Split('\n').Where(line => line.Contains("127.0.0.1:")))))
                    {
                        preview.Text = "Starting Docker Compose stack…";
                        await ComposeCommand(cpPath, "up", "-d", "--build");
                    }
                }
                if (init) await Commands.Run(Runner.Find("git.exe") ?? throw new IOException("Git not found."), "-C", folder, "init");
                var item = await Task.Run(() => Project.Read(folder));
                item.ComposeMode = withDocker;
                ApplyCreatedRuntime(item, chosenExe);
                if (!window.IsVisible) return;
                creationDone = true;
                window.Close();
                Configure(item, allTools, created: true);
            }
            catch (Exception ex) { if (window.IsVisible) Notice.Error(window, ex.Message + "\nReview files in " + folder + ". Use Add project to import a completed folder. No files were deleted."); }
            finally { panel.IsEnabled = true; RefreshPreview(); }
        }

        openFolder.Click += (_, _) => Safe(() =>
        {
            Directory.CreateDirectory(Inventory.Home);
            Process.Start(new ProcessStartInfo(Inventory.Home) { UseShellExecute = true });
        });
        editCustom.Click += (_, _) => Safe(() =>
        {
            Directory.CreateDirectory(Inventory.Home);
            if (!File.Exists(Drivers.Custom)) File.WriteAllText(Drivers.Custom, "{\n  \"Providers\": {},\n  \"Adapters\": {}\n}");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { ArgumentList = { Drivers.Custom } });
        });
        window.Closing += (_, e) =>
        {
            if (!panel.IsEnabled && !creationDone)
            {
                e.Cancel = true;
                Notice.Show(window, "Creation is running. Finish or interrupt the creation command in its terminal before closing.");
            }
        };
        window.ShowDialog();
    }
}
