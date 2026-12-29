global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Text.RegularExpressions;
global using System.Threading.Tasks;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Stark;

public sealed class Project
{
    public string Folder { get; set; } = "";
    public string Name { get; set; } = "";
    public string Framework { get; set; } = "Node.js";
    public string Manager { get; set; } = "npm";
    public string Script { get; set; } = "dev";
    public string Domain { get; set; } = "";
    public string[] Aliases { get; set; } = [];
    [JsonIgnore] public IEnumerable<string> Domains => Aliases.Prepend(Domain);
    [JsonIgnore] public IEnumerable<string> Hostnames => Domains.SelectMany(d => new[] { d, d[..^5] + ".localhost" });
    public static bool ValidDomain(string domain) => domain.Length <= 248 && Regex.IsMatch(domain, @"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+test\z");
    [JsonIgnore] public bool ValidDomains => Domains.All(ValidDomain) && Domains.Distinct().Count() == Aliases.Length + 1;
    public Dictionary<string, string> ProtectedEnvironment { get; set; } = new();
    public bool ComposeMode { get; set; }
    [JsonIgnore] public string ComposeStatus { get; set; } = "";
    public bool UseRootScript { get; set; }
    public bool ForceVite { get; set; }
    public int StartupSeconds { get; set; }
    public Dictionary<string,string> VariableScopes { get; set; } = new();
    [JsonIgnore] public int HttpPort { get; set; }
    [JsonIgnore] public int HttpsPort { get; set; }
    internal bool Allows(string key, string label) =>
        label == "App" || !VariableScopes.TryGetValue(key, out var scope) || scope == "All" || scope == label;
    public string Category { get; set; } = "";
    public string RuntimePath { get; set; } = "";
    [JsonIgnore] internal Adapter? Driver => Drivers.For(Framework);
    [JsonIgnore] public bool Native => Driver != null || Framework is "PHP" or "Laravel" or "Static" or "Django" or "Go" or "Rust";
    [JsonIgnore] public string Runtime => Driver?.Provider ?? Framework switch { "Static" => Path.GetFileName(RuntimePath).ToLowerInvariant() switch { "caddy.exe" => "Caddy", "httpd.exe" => "Apache", _ => "Nginx" }, "Laravel" => "PHP", "Django" => "Python", _ => Native ? Framework : "Node.js" };
    [JsonIgnore] public string Binary => Driver != null ? Drivers.Current.Providers[Runtime].Exe : Runtime switch { "Caddy" => "caddy.exe", "Apache" => "httpd.exe", "Nginx" => "nginx.exe", "PHP" => "php.exe", "Python" => "python.exe", "Rust" => "cargo.exe", "Go" => "go.exe", _ => "node.exe" };
    public int? MemoryMb { get; set; }
    public int? UploadMb { get; set; }
    public int? ExecutionSeconds { get; set; }
    string PhpOptions => (MemoryMb is int m ? $"-d memory_limit={m}" + (m == -1 ? " " : "M ") : "") +
        (UploadMb is int u ? $"-d upload_max_filesize={u}M -d post_max_size={u + 1}M " : "") +
        (ExecutionSeconds is int t ? $"-d max_execution_time={t} " : "");
    public string NativeArgs(int port) => (Runtime == "PHP" ? PhpOptions : "") + Arguments(port);
    string Arguments(int port) => Driver != null ? Drivers.Expand(Driver.Run, port, Domain) : Runtime switch
    {
        "Nginx" => "-c stark.conf",
        "Caddy" => "run --config stark.conf --adapter caddyfile",
        "Apache" => "-X -d . -f stark.conf",
        "PHP" => Directory.Exists(Path.Combine(Folder, "public")) ? $"-S 127.0.0.1:{port} -t public" : $"-S 127.0.0.1:{port} -t .",
        "Python" => $"manage.py runserver 127.0.0.1:{port} --noreload",
        "Go" => "run .",
        "Rust" => "run --offline",
        _ => throw new InvalidOperationException()
    };
    public string NodeFolder { get; set; } = "";
    public bool InGroup { get; set; }
    [JsonPropertyName("Port")] public int PreferredPort { get; set; }
    [JsonIgnore] internal int BoundPort { get; set; }
    [JsonIgnore] public int Port { get => BoundPort > 0 ? BoundPort : PreferredPort; set { PreferredPort = value; BoundPort = 0; } }
    public string[] Scripts { get; set; } = [];
    [JsonIgnore] public Runner? Run { get; set; }
    [JsonIgnore] public string DisplayState => Appearance.T(State);
    [JsonIgnore] public string State => Run?.State ?? "Stopped";
    [JsonIgnore] public string ResolutionNote { get; private set; } = "Awaiting DNS";
    [JsonIgnore] public string BrowserAddress { get; private set; } = "";
    [JsonIgnore] public string LocalAlias => Domain.EndsWith(".test", StringComparison.Ordinal) ? Domain[..^5] + ".localhost" : "";
    public async Task SelectAddress(int proxyPort)
    {
        if (proxyPort == 0) { ResolutionNote = "Proxy unavailable. Using loopback."; BrowserAddress = Port == 0 ? "Direct link" : $"127.0.0.1:{Port}"; return; }
        var host = LocalAlias;
        ResolutionNote = "DNS is not exclusively 127.0.0.1. Using localhost.";
        try
        {
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
            var ips = await System.Net.Dns.GetHostAddressesAsync(Domain, timeout.Token);
            if (ips.Length > 0 && ips.All(ip => ip.Equals(System.Net.IPAddress.Loopback))) { host = Domain; ResolutionNote = "DNS resolved to loopback"; }
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or OperationCanceledException or ArgumentException) { ResolutionNote = e is OperationCanceledException ? "DNS timed out" : e.Message; }
        BrowserAddress = host + (proxyPort == 80 ? "" : ":" + proxyPort);
    }
    [JsonIgnore] public string Address => Port == 0 ? "Auto" : $":{Port}";
    [JsonIgnore] public string Command => Native ? Binary + " " + NativeArgs(Port).Replace("127.0.0.1:0", "127.0.0.1:<auto>") : $"{Manager} run {Script}";
    [JsonIgnore] public string Detail => (Category == "" ? "" : Category + "   /   ") + Platform + "   /   " + Command;
    [JsonIgnore] public string Platform => Framework switch { "next" => "Next.js", "vite" => "Vite", "@nestjs/core" => "NestJS", "react" => "React", "nuxt" => "Nuxt", _ => Framework };
    [JsonIgnore]
    public string Initial
    {
        get
        {
            var words = Regex.Matches(Name, @"[\p{L}\p{N}]+").Take(2).Select(x => x.Value).ToArray();
            if (words.Length == 0) return "?";
            return (words.Length == 1 ? words[0][..Math.Min(2, words[0].Length)] : string.Concat(words.Select(w => w[0]))).ToUpperInvariant();
        }
    }
    [JsonIgnore] public string Tint => Framework switch { "next" => "#282421", "vite" => "#F7DFD1", "@nestjs/core" => "#F7E5E0", "PHP" or "Laravel" => "#E6E4F5", "Go" => "#DCF0F5", "Rust" => "#F5E4DC", "Django" => "#E0EFE6", _ => "#E4EDDF" };
    [JsonIgnore] public string Ink => Framework switch { "next" => "#FAF7F2", "vite" => "#9F523B", "@nestjs/core" => "#9F3E37", "PHP" or "Laravel" => "#4A438A", "Go" => "#1B6B82", "Rust" => "#9A4226", "Django" => "#1F6B48", _ => "#406143" };
    public static bool Supported(string folder) => Drivers.Detect(folder) != "" || new[] { "package.json", "index.html", "index.php", "public/index.php", "manage.py", "go.mod", "Cargo.toml" }.Any(f => File.Exists(Path.Combine(folder, f)));
    public static Project Read(string folder)
    {
        var file = Path.Combine(folder, "package.json");
        var settings = AppSettings.Load();
        bool Exists(string f) => File.Exists(Path.Combine(folder, f));
        var detected = Drivers.Detect(folder);
        string kind = detected != "" ? detected : Exists("public/index.php") || Exists("index.php") ? (Exists("artisan") ? "Laravel" : "PHP") : Exists("manage.py") ? "Django" : Exists("go.mod") ? "Go" : Exists("Cargo.toml") ? "Rust" : !Exists("package.json") && Exists("index.html") ? "Static" : "";
        if (kind != "")
        {
            var name = new DirectoryInfo(folder).Name;
            var site = new Project { Folder = Path.GetFullPath(folder), Name = name, Domain = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-') + ".test", Framework = kind, Manager = kind, Scripts = ["serve"], Script = "serve" };
            if (site.Driver is { } adapter) { site.Port = adapter.Port; site.Domain = adapter.Domain.Replace("{name}", site.Domain[..^5]); }
            var preferred = settings.GetDefault(site.Framework == "Static" ? "Static" : site.Runtime);
            if (site.Runtime == "PHP" && site.Port == 0) site.Port = settings.PhpBasePort;
            site.RuntimePath = site.Runtime == "Python" && Exists(".venv/Scripts/python.exe") ? Path.Combine(folder, ".venv", "Scripts", "python.exe")
                : preferred != "" ? preferred
                : Inventory.Scan().FirstOrDefault(t => site.Framework == "Static" ? t.Name is "Nginx" or "Caddy" or "Apache" : t.Name == site.Runtime)?.Path ?? Runner.Find(site.Binary) ?? "";
            if (Exists("package.json"))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
                if (doc.RootElement.TryGetProperty("scripts", out var scripts)) site.Scripts = scripts.EnumerateObject().Select(x => x.Name).Where(ValidScript).ToArray();
            }
            return site;
        }
        if (!File.Exists(file)) throw new Exception("Choose a project with index.html, package.json, index.php, public/index.php, manage.py, go.mod or Cargo.toml.");
        using var pkgDoc = JsonDocument.Parse(File.ReadAllBytes(file));
        var root = pkgDoc.RootElement;
        var p = new Project { Folder = Path.GetFullPath(folder) };
        p.Name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : Path.GetFileName(folder);
        p.Domain = Regex.Replace(p.Name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-') + ".test";
        bool Has(string f) => File.Exists(Path.Combine(folder, f));
        p.Manager = root.TryGetProperty("packageManager", out var m) ? m.GetString()!.Split('@')[0] :
        Has("pnpm-lock.yaml") ? "pnpm" : Has("yarn.lock") ? "yarn" : Has("bun.lock") || Has("bun.lockb") ? "bun" : "npm";
        if (root.TryGetProperty("scripts", out var pkgScripts)) p.Scripts = pkgScripts.EnumerateObject().Select(x => x.Name).Where(ValidScript).ToArray();
        p.Script = new[] { "dev", "start:dev", "dev:frontend", "serve", "start", "preview", "dev:platform", "dev:web", "dev:server", "dev:backend" }.FirstOrDefault(p.Scripts.Contains) ?? "";
        bool Uses(string dep) => new[] { "dependencies", "devDependencies" }.Any(key => root.TryGetProperty(key, out var deps) && deps.TryGetProperty(dep, out _));
        p.Framework = new[] { "next", "nuxt", "@adonisjs/core", "astro", "@sveltejs/kit", "@angular/core", "@nestjs/core", "@remix-run/dev", "vite", "express", "fastify", "hono", "koa", "react", "vue", "svelte" }.FirstOrDefault(Uses) ?? "Node.js";
        if (p.Framework == "vite") p.Framework = new[] { "react", "vue", "svelte" }.FirstOrDefault(Uses) ?? "vite";
        var defaultNode = settings.GetDefault("Node.js");
        if (defaultNode != "") p.NodeFolder = Path.GetDirectoryName(defaultNode) ?? "";
        return p;
    }
    internal bool UsesVite(string script)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, "package.json")));
        return ForceVite || doc.RootElement.GetProperty("scripts").TryGetProperty(script, out var value) &&
            Regex.IsMatch(value.GetString() ?? "", @"^\s*vite(?:\s|$)");
    }
    public static bool IsServerScript(string name) => name is "dev" or "start" or "serve" or "start:dev" or "dev:frontend" or "dev:web" or "dev:server" or "dev:backend" or "dev:platform" or "preview";
    public void RepairLegacyChoice()
    {
        if (Script != "keys:generate" && !(Script == "start" && Framework == "@nestjs/core")) return;
        try
        {
            var detected = Read(Folder);
            if (Script == "keys:generate" || detected.Script == "start:dev") Script = detected.Script;
        }
        catch (IOException) { }
    }
    static bool ValidScript(string s) => Regex.IsMatch(s, @"\A[a-zA-Z0-9_][a-zA-Z0-9_:.-]*\z");
    public void Check()
    {
        if (StartupSeconds is < 0 or > 86400) throw new IOException("Startup timeout must be 0–86400 seconds.");
        if (!ValidDomains) throw new Exception("Use a unique name like sample.test (maximum 248 characters including .test)");
        if (Port != 0 && Port is < 1024 or > 65535) throw new Exception("Port must be 0 (Auto) or between 1024 and 65535.");
        if (Native)
        {
            if (Script == "") Script = "serve";
            if (!Path.IsPathFullyQualified(RuntimePath) || !File.Exists(RuntimePath) || !Path.GetFileName(RuntimePath).Equals(Binary, StringComparison.OrdinalIgnoreCase)) throw new IOException("Select " + Binary + " in Settings.");
            if (!Directory.Exists(Folder)) throw new IOException("Project folder unavailable.");
            if (Framework == "Django" && !File.Exists(Path.Combine(Folder, "manage.py"))) throw new IOException("Missing manage.py.");
            if (Runtime == "PHP" && (MemoryMb is 0 or < -1 or > 1000000 || UploadMb is < 1 or > 1000000 || ExecutionSeconds is < 0 or > 1000000)) throw new IOException("Invalid PHP limits.");
            var pub = Path.Combine(Folder, "public");
            if (Runtime == "PHP" && Directory.Exists(pub) && (File.GetAttributes(pub).HasFlag(FileAttributes.ReparsePoint) || File.Exists(Path.Combine(pub, ".env")))) throw new IOException("Use a public folder without secrets or redirection.");
            return;
        }
        if (!File.Exists(Path.Combine(Folder, "package.json"))) throw new Exception("Node.js mode requires package.json in the project folder.");
        if (!IsServerScript(Script)) throw new Exception("Choose a development server script in Settings. Maintenance scripts cannot be started.");
        if (Manager is not ("npm" or "pnpm" or "yarn" or "bun") || !ValidScript(Script)) throw new Exception("Choose an existing package script and a supported manager.");
        using (var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, "package.json"))))
        {
            if (!doc.RootElement.TryGetProperty("scripts", out var sc) || !sc.TryGetProperty(Script, out _))
                throw new Exception("Choose an existing package script in package.json.");
        }
        if (NodeFolder != "" && !File.Exists(Path.Combine(NodeFolder, "node.exe"))) throw new Exception("Choose a directory containing node.exe.");
    }
}
class Catalog(string file)
{
    public List<Project> Items = ReadItems(file);
    static List<Project> ReadItems(string path)
    {
        if (!File.Exists(path)) return [];
        var items = JsonSerializer.Deserialize<List<Project>>(File.ReadAllText(path)) ?? throw new JsonException("Invalid project list");
        if (items.Any(p => p == null || string.IsNullOrWhiteSpace(p.Folder) || p.Aliases == null || p.Domain == null || p.Name == null || p.ProtectedEnvironment == null)) throw new JsonException("Incomplete project entry");
        if (items.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Folder))).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
            throw new JsonException("Duplicate folders.");
        return items;
    }
    public static Catalog Open(string path, Func<int,bool>? consent = null)
    {
        try { return new Catalog(path); }
        catch (JsonException) when (File.Exists(path + ".bak"))
        {
            var previous = ReadItems(path + ".bak");
            if (consent != null ? !consent(previous.Count) : System.Windows.MessageBox.Show("Project catalog is invalid. Restore the previous " + previous.Count + " entries and retain the damaged file?", "Stark Control", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No) != System.Windows.MessageBoxResult.Yes) throw;
            var tmp = path + "." + Guid.NewGuid().ToString("N");
            File.Copy(path + ".bak", tmp);
            File.Replace(tmp, path, tmp + ".damaged");
            return new Catalog(path);
        }
    }
    public Project Assign(Project original, Tool tool)
    {
        if (original.State is "Running" or "Starting" or "Stopping" or "Stop failed") throw new IOException("Stop the project first.");
        if (tool.Name != original.Runtime && !(original.Framework == "Static" && tool.Name is "Nginx" or "Caddy" or "Apache"))
            throw new IOException("Choose a compatible project. Change the stack in Project settings first.");
        var updated = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(original))!;
        if (tool.Name == "Node.js") updated.NodeFolder = Path.GetDirectoryName(tool.Path) ?? "";
        else updated.RuntimePath = tool.Path;
        updated.Check();
        var index = Items.IndexOf(original);
        Items[index] = updated;
        try { Save(); } catch { Items[index] = original; throw; }
        return updated;
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(Items));
        if (File.Exists(file)) File.Replace(file + ".new", file, file + ".bak"); else File.Move(file + ".new", file);
    }
}
