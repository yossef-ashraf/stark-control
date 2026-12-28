using System.Text;
using System.Windows;
using System.Windows.Controls;
namespace Stark;

partial class Desktop
{
    static (string Dockerfile, string Compose) BuildDockerFiles(string provider, string framework, string name, int appPort, bool addPg, bool addMysql, bool addRedis, bool addPma, bool addMailpit)
    {
        var dockerfile = provider switch
        {
            "PHP" => """
                FROM php:8.4-cli
                RUN docker-php-ext-install pdo pdo_mysql pdo_pgsql 2>/dev/null || true
                COPY --from=composer:2 /usr/bin/composer /usr/bin/composer
                WORKDIR /app
                COPY . .
                EXPOSE 8000
                CMD ["php", "-S", "0.0.0.0:8000", "-t", "public"]
                """,
            "Python" => """
                FROM python:3.13-slim
                WORKDIR /app
                COPY requirements.txt* pyproject.toml* ./
                RUN if [ -f requirements.txt ]; then pip install --no-cache-dir -r requirements.txt; fi
                COPY . .
                EXPOSE 8000
                CMD ["python", "-m", "http.server", "8000"]
                """,
            "Go" => """
                FROM golang:1.24-alpine
                WORKDIR /app
                COPY go.mod* go.sum* ./
                RUN if [ -f go.mod ]; then go mod download; fi
                COPY . .
                EXPOSE 8080
                CMD ["go", "run", "."]
                """,
            "Rust" => """
                FROM rust:1.85-slim
                WORKDIR /app
                COPY . .
                EXPOSE 8080
                CMD ["cargo", "run"]
                """,
            "Ruby" => """
                FROM ruby:3.4-slim
                WORKDIR /app
                COPY Gemfile* ./
                RUN if [ -f Gemfile ]; then bundle install; fi
                COPY . .
                EXPOSE 3000
                CMD ["ruby", "-run", "-e", "httpd", ".", "-p", "3000"]
                """,
            ".NET" => """
                FROM mcr.microsoft.com/dotnet/sdk:8.0
                WORKDIR /app
                COPY . .
                EXPOSE 5000
                CMD ["dotnet", "run", "--urls", "http://0.0.0.0:5000"]
                """,
            "Java" => """
                FROM eclipse-temurin:21-jdk-alpine
                WORKDIR /app
                COPY . .
                EXPOSE 8080
                CMD ["sh", "-c", "java -version && tail -f /dev/null"]
                """,
            "Deno" => """
                FROM denoland/deno:latest
                WORKDIR /app
                COPY . .
                EXPOSE 8000
                CMD ["deno", "run", "--allow-net", "--allow-env", "main.ts"]
                """,
            "Bun" => """
                FROM oven/bun:1-alpine
                WORKDIR /app
                COPY package.json* bun.lock* ./
                RUN if [ -f package.json ]; then bun install; fi
                COPY . .
                EXPOSE 3000
                CMD ["bun", "run", "dev"]
                """,
            "Static" => """
                FROM nginx:stable-alpine
                COPY . /usr/share/nginx/html
                EXPOSE 80
                """,
            _ => """
                FROM node:22-alpine
                WORKDIR /app
                COPY package*.json ./
                RUN if [ -f package.json ]; then npm install; fi
                COPY . .
                EXPOSE 3000
                CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0"]
                """
        };

        int containerPort = provider switch
        {
            "PHP" or "Python" or "Deno" => 8000,
            "Go" or "Rust" or "Java" => 8080,
            ".NET" => 5000,
            "Static" => 80,
            _ => 3000
        };
        if (appPort is < 1024 or > 65535) appPort = containerPort < 1024 ? 8080 : containerPort;

        var sb = new StringBuilder();
        sb.AppendLine("services:");
        sb.AppendLine($"  app:");
        sb.AppendLine("    build: .");
        sb.AppendLine($"    container_name: stark-{name}-app");
        sb.AppendLine("    ports:");
        sb.AppendLine($"      - \"127.0.0.1:{appPort}:{containerPort}\"");
        sb.AppendLine("    volumes:");
        sb.AppendLine("      - .:/app");
        sb.AppendLine("    environment:");
        sb.AppendLine($"      - HOST=0.0.0.0");
        sb.AppendLine($"      - PORT={containerPort}");
        if (addPg) sb.AppendLine("      - DATABASE_URL=postgres://postgres:starkdev1234@postgres:5432/app");
        if (addMysql) sb.AppendLine("      - MYSQL_URL=mysql://root:starkdev1234@mysql:3306/app");
        if (addRedis) sb.AppendLine("      - REDIS_URL=redis://redis:6379");
        if (addMailpit) sb.AppendLine("      - MAIL_HOST=mailpit\n      - MAIL_PORT=1025");

        var volumes = new List<string>();
        if (addPg)
        {
            sb.AppendLine("  postgres:");
            sb.AppendLine("    image: postgres:17");
            sb.AppendLine($"    container_name: stark-{name}-pg");
            sb.AppendLine("    environment:");
            sb.AppendLine("      POSTGRES_PASSWORD: starkdev1234");
            sb.AppendLine("      POSTGRES_DB: app");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:5432:5432\"");
            sb.AppendLine("    volumes:");
            sb.AppendLine("      - pg_data:/var/lib/postgresql/data");
            volumes.Add("pg_data");
        }
        if (addMysql)
        {
            sb.AppendLine("  mysql:");
            sb.AppendLine("    image: mysql:8.4");
            sb.AppendLine($"    container_name: stark-{name}-mysql");
            sb.AppendLine("    environment:");
            sb.AppendLine("      MYSQL_ROOT_PASSWORD: starkdev1234");
            sb.AppendLine("      MYSQL_DATABASE: app");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:3306:3306\"");
            sb.AppendLine("    volumes:");
            sb.AppendLine("      - mysql_data:/var/lib/mysql");
            volumes.Add("mysql_data");
        }
        if (addRedis)
        {
            sb.AppendLine("  redis:");
            sb.AppendLine("    image: redis:7-alpine");
            sb.AppendLine($"    container_name: stark-{name}-redis");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:6379:6379\"");
        }
        if (addPma)
        {
            sb.AppendLine("  phpmyadmin:");
            sb.AppendLine("    image: phpmyadmin:latest");
            sb.AppendLine($"    container_name: stark-{name}-pma");
            sb.AppendLine("    extra_hosts:");
            sb.AppendLine("      - \"host.docker.internal:host-gateway\"");
            sb.AppendLine("    environment:");
            sb.AppendLine("      PMA_ARBITRARY: 1");
            sb.AppendLine(addMysql ? "      PMA_HOST: mysql" : "      PMA_HOST: host.docker.internal");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:8081:80\"");
        }
        if (addMailpit)
        {
            sb.AppendLine("  mailpit:");
            sb.AppendLine("    image: axllent/mailpit:latest");
            sb.AppendLine($"    container_name: stark-{name}-mailpit");
            sb.AppendLine("    ports:");
            sb.AppendLine("      - \"127.0.0.1:1025:1025\"");
            sb.AppendLine("      - \"127.0.0.1:8025:8025\"");
        }
        if (volumes.Count > 0)
        {
            sb.AppendLine("volumes:");
            foreach (var v in volumes) sb.AppendLine($"  {v}:");
        }
        return (dockerfile.Trim() + "\n", sb.ToString());
    }

    void DriverTools(object sender, RoutedEventArgs args) => Safe(() =>
    {
        var registry = Drivers.Current;
        var project = Selected;
        var allTools = Inventory.Scan();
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
                Local("With Docker (Generate Dockerfile + docker-compose.yml)", "مع Docker (توليد Dockerfile وdocker-compose.yml)")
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
            if (!string.IsNullOrEmpty(chosen) && File.Exists(chosen)) return Path.GetDirectoryName(chosen) ?? "";
            if (Matches()) return project!.Native ? Path.GetDirectoryName(project.RuntimePath) ?? "" : project.NodeFolder;
            var preferred = settings.GetDefault(Definition().Provider);
            return preferred == "" ? "" : Path.GetDirectoryName(preferred) ?? "";
        }
        void PopulateVersions(string provider)
        {
            verMap.Clear();
            var items = new List<string> { "Default / System PATH" };
            var matches = allTools.Where(t => provider == "Static" ? t.Name is "Nginx" or "Caddy" or "Apache" : t.Name.Equals(provider, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var t in matches)
            {
                var lbl = $"{t.Display}  —  {t.Path}";
                if (verMap.TryAdd(lbl, t.Path)) items.Add(lbl);
            }
            versionBox.ItemsSource = items;
            var def = settings.GetDefault(provider);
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

        run.Click += (_, _) => Safe(() =>
        {
            if (!Regex.IsMatch(name.Text, @"\A[a-zA-Z][a-zA-Z0-9_-]{0,62}\z"))
                throw new IOException("Use a simple project name starting with a letter.");
            var folder = !Creating() && Matches() ? project!.Folder : Pick();
            if (folder == null) return;
            if (!Confirm($"Run with your Windows permissions in {folder}?\n\n{Command()}")) return;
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
                    var (df, compose) = BuildDockerFiles(provider, fwKey, projName.ToLowerInvariant(), defPort, dPg, dMy, dRd, dPma, dMail);
                    var dfPath = Path.Combine(folder, "Dockerfile");
                    var cpPath = Path.Combine(folder, "docker-compose.yml");
                    if (!File.Exists(dfPath)) File.WriteAllText(dfPath, df);
                    if (!File.Exists(cpPath)) File.WriteAllText(cpPath, compose);
                    if (dUp)
                    {
                        preview.Text = "Starting Docker Compose stack…";
                        await ContainerEngine.Invoke(["compose", "-f", cpPath, "up", "-d", "--build"]);
                    }
                }
                if (init) await Commands.Run(Runner.Find("git.exe") ?? throw new IOException("Git not found."), "-C", folder, "init");
                var item = await Task.Run(() => Project.Read(folder));
                if (!string.IsNullOrEmpty(chosenExe) && File.Exists(chosenExe))
                {
                    if (item.Native) item.RuntimePath = chosenExe;
                    else item.NodeFolder = Path.GetDirectoryName(chosenExe) ?? "";
                }
                if (!window.IsVisible) return;
                window.Close();
                Configure(item);
            }
            catch (Exception ex) { if (window.IsVisible) Notice.Error(window, ex.Message); }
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
        window.ShowDialog();
    });
}
