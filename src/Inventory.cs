using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
namespace Stark;

record Tool(string Name, string Path, string Source, string Version)
{
    public string Display => string.IsNullOrWhiteSpace(Version) ? $"{Name} · {Source}" : $"{Name} {Version} · {Source}";
}

record Database(string Name, string Type, string Version, int Port, string BinPath, string DBPath, string ConfigPath)
{
    public string Exe(string name) => Path.Combine(BinPath, "bin", name + ".exe");
    public string FindExe(string name)
    {
        var inBin = Path.Combine(BinPath, "bin", name + ".exe");
        if (File.Exists(inBin)) return inBin;
        var inRoot = Path.Combine(BinPath, name + ".exe");
        return File.Exists(inRoot) ? inRoot : inBin;
    }
    public string Address => "127.0.0.1:" + Port;
    public string ConnectionUri => Type switch
    {
        "postgresql" => $"postgresql://postgres@127.0.0.1:{Port}/postgres",
        "mysql" => $"mysql://root@127.0.0.1:{Port}",
        "redis" => $"redis://127.0.0.1:{Port}",
        _ => $"127.0.0.1:{Port}"
    };
    public string ConfigFile => Type switch
    {
        "postgresql" => Path.Combine(DBPath, "postgresql.conf"),
        "mysql" => Path.Combine(DBPath, "mysql.cnf"),
        "redis" => Path.Combine(DBPath, "redis.conf"),
        _ => ConfigPath
    };
    public bool ValidPostgres => Type == "postgresql" && Port is > 1023 and <= 65535 &&
        Inventory.Inside(BinPath, Path.Combine(Inventory.DB, "Binaries", "postgresql")) &&
        (Inventory.Inside(DBPath, Path.Combine(Inventory.DB, "Engines", "postgresql")) || Inventory.Inside(DBPath, Path.Combine(Inventory.Home, "Clusters"))) &&
        File.Exists(Exe("pg_ctl")) && File.Exists(Path.Combine(DBPath, "PG_VERSION")) &&
        File.ReadAllText(Path.Combine(DBPath, "PG_VERSION")).Trim() == Version.Split('.')[0];

    public bool ValidMysql => Type == "mysql" && Port is > 1023 and <= 65535 &&
        Inventory.Inside(BinPath, Path.Combine(Inventory.DB, "Binaries", "mysql")) &&
        Inventory.Inside(DBPath, Path.Combine(Inventory.DB, "Engines", "mysql")) &&
        File.Exists(FindExe("mysqld")) && Directory.Exists(DBPath);

    public bool ValidRedis => Type == "redis" && Port is > 1023 and <= 65535 &&
        Inventory.Inside(BinPath, Path.Combine(Inventory.DB, "Binaries", "redis")) &&
        Inventory.Inside(DBPath, Path.Combine(Inventory.DB, "Engines", "redis")) &&
        File.Exists(FindExe("redis-server")) && Directory.Exists(DBPath);

    public string StopClient => Type switch { "mysql" => "mysqladmin", "redis" => "redis-cli", _ => "pg_ctl" };
    public bool Available(params string[] tools) => tools.All(t => File.Exists(Type == "postgresql" ? Exe(t) : FindExe(t)));
    public bool Supported => ValidPostgres || ValidMysql || ValidRedis;
}

static class Inventory
{
    public static readonly string User = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    // Existing installations keep their data in place, including absolute database and tool paths.
    public static readonly string Home = ChooseHome(Local);
    internal static string ChooseHome(string root)
    {
        var legacy = Path.Combine(root,"StarkDev");
        var current = Path.Combine(root,"StarkControl");
        if (File.Exists(Path.Combine(current, "projects.json"))) return current;
        if (File.Exists(Path.Combine(legacy, "projects.json"))) return legacy;
        return Directory.Exists(current) || !Directory.Exists(legacy) ? current : legacy;
    }
    public static readonly string Herd = Path.Combine(User, ".config", "herd");
    public static readonly string DB = Path.Combine(Local, "com.tinyapp.DBngin");
    public static readonly string Hosts = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
    public static bool Inside(string path, string root) => Path.IsPathFullyQualified(path) && Path.GetFullPath(path).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public static string[] Folders(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return [];
        try { return Directory.GetDirectories(path); } catch (IOException) { return []; } catch (UnauthorizedAccessException) { return []; }
    }
    public static string? TablePlusPath()
    {
        foreach (var p in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TablePlus", "TablePlus.exe"),
            Path.Combine(Local, "Programs", "TablePlus", "TablePlus.exe"),
            Runner.Find("TablePlus.exe") ?? ""
        })
        {
            if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
        }
        return null;
    }
    public static List<Database> Databases()
    {
        var path = Path.Combine(DB, "Data", "DBEngines.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<List<Database>>(File.ReadAllText(path), new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString }) ?? [] : [];
    }
    internal static Version VersionKey(string value)
    {
        string number = Regex.Match(value, @"\d+(?:\.\d+){0,3}").Value;
        return Version.TryParse(number.Contains('.') ? number : number + ".0", out var parsed) ? parsed : new Version(0, 0);
    }
    public static List<Tool> Scan()
    {
        var result = new List<Tool>();
        if (PortableTools.Current is { } portable)
            foreach (var name in new[] { "Rust", "Ruby" }) Add(name, portable.Find(name), "Stark Control • portable");
        foreach (var dir in Folders(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "uv", "python")))
            Add("Python", Path.Combine(dir, "python.exe"), "uv");
        foreach (var dir in Folders(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java")))
            Add("Java", Path.Combine(dir, "bin", "java.exe"), "JDK");
        foreach (var (name, provider) in Drivers.Current.Providers)
            if (Runner.Find(provider.Exe) is string exePath && !exePath.Contains(@"\Microsoft\WindowsApps\", StringComparison.OrdinalIgnoreCase))
                Add(name, exePath, "PATH");
        foreach (var root in new[] { Path.GetPathRoot(User)!, User, Path.Combine(Local, "Programs"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            foreach (var dir in Folders(root).Where(d => Path.GetFileName(d).StartsWith("Ruby", StringComparison.OrdinalIgnoreCase)))
                Add("Ruby", Path.Combine(dir, "bin", "ruby.exe"), "RubyInstaller");
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(Path.IsPathFullyQualified))
            Add("Ruby", Path.Combine(dir, "ruby.exe"), "PATH");
        Add("Go", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Go", "bin", "go.exe"), "Windows");
        void Add(string name, string? path, string source, string version = "")
        {
            if (!File.Exists(path) || result.Any(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            try { if (version == "") version = FileVersionInfo.GetVersionInfo(path).FileVersion ?? ""; } catch (IOException) { }
            result.Add(new(name, path, source, version));
        }
        var bin = Path.Combine(Herd, "bin");
        foreach (var dir in Folders(bin).Where(d => Regex.IsMatch(Path.GetFileName(d), "^php[0-9]+$"))) Add("PHP", Path.Combine(dir, "php.exe"), "Herd");
        foreach (var dir in Folders(Path.Combine(bin, "nvm"))) Add("Node.js", Path.Combine(dir, "node.exe"), "Herd / nvm", Path.GetFileName(dir));
        foreach (var dir in Folders(@"C:\ServBay\packages\php").Where(d => Path.GetFileName(d) != "current")) Add("PHP", Path.Combine(dir, "php.exe"), "ServBay");
        Add("Composer", Path.Combine(bin, "composer.phar"), "Herd");
        Add("Laravel", Path.Combine(bin, "laravel.bat"), "Herd");
        Add("Nginx", @"C:\Program Files\Herd\resources\app.asar.unpacked\resources\bin\nginx\nginx.exe", "Herd");
        Add("Nginx", @"C:\ServBay\packages\nginx\nginx.exe", "ServBay");
        Add("Warp", @"C:\Program Files\Warp\warp.exe", "Windows");
        if (TablePlusPath() is string tp) Add("TablePlus", tp, "Windows");
        Add("Mailpit", LocalMail.Binary, "Stark Control");
        foreach (var dir in Folders(Path.Combine(User, ".rustup", "toolchains"))) Add("Rust", Path.Combine(dir, "bin", "cargo.exe"), "rustup", Path.GetFileName(dir));
        foreach (var dir in Folders(Path.Combine(Local, "Programs", "Python"))) Add("Python", Path.Combine(dir, "python.exe"), "Windows");
        foreach (var dir in Folders(Path.Combine(DB, "Binaries"))) foreach (var v in Folders(dir))
                foreach (var exe in new[] { "postgres", "mysqld", "mariadbd", "mongod", "redis-server", "valkey-server", "memcached" })
                    foreach (var sub in new[] { "bin", "" }) Add(exe, Path.Combine(v, sub, exe + ".exe"), "DBngin", Path.GetFileName(v));
        foreach (var (name, exe) in new[] { ("Node.js", "node"), ("PHP", "php"), ("Go", "go"), ("Python", "python"), ("Rust", "cargo"), ("rustup", "rustup"), ("Nginx", "nginx"), ("Apache", "httpd"), ("Caddy", "caddy"), ("Mailpit", "mailpit"), ("npm", "npm"), ("pnpm", "pnpm"), ("Yarn", "yarn"), ("Bun", "bun"), ("Composer", "composer"), (".NET", "dotnet"), ("Java", "java"), ("uv", "uv"), ("Poetry", "poetry"), ("Docker", "docker"), ("Podman", "podman"), ("Git", "git") })
        {
            var path = Runner.Find(exe + ".exe") ?? Runner.Find(exe + ".cmd") ?? Runner.Find(exe + ".bat");
            if (path != null && !path.Contains(@"\Microsoft\WindowsApps\", StringComparison.OrdinalIgnoreCase)) Add(name, path, "PATH");
        }
        return result.OrderBy(t => t.Name).ThenByDescending(t => VersionKey(t.Version)).ToList();
    }
    public static bool PortBusy(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == port);
    public static string Backup()
    {
        var to = Path.Combine(Home, "Backups", DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(to);
        foreach (var f in new[] { Path.Combine(Home, "projects.json"), Path.Combine(Home, "settings.json"), Drivers.Custom, Path.Combine(Home, "services.json"), Hosts, Path.Combine(DB, "Data", "DBEngines.json"), Path.Combine(Herd, "config", "valet", "config.json") })
            if (File.Exists(f)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        return to;
    }
}
