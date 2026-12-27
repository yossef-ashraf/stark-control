using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
namespace Stark;

record Tool(string Name, string Path, string Source, string Version);
record Database(string Name, string Type, string Version, int Port, string BinPath, string DBPath, string ConfigPath)
{
    public string Exe(string name) => Path.Combine(BinPath, "bin", name + ".exe");
    public string Address => "127.0.0.1:" + Port;
    public bool ValidPostgres => Type == "postgresql" && Port is > 1023 and <= 65535 &&
        Inventory.Inside(BinPath, Path.Combine(Inventory.DB, "Binaries", "postgresql")) &&
        (Inventory.Inside(DBPath, Path.Combine(Inventory.DB, "Engines", "postgresql")) || Inventory.Inside(DBPath, Path.Combine(Inventory.Home, "Clusters"))) &&
        File.Exists(Exe("pg_ctl")) && File.Exists(Path.Combine(DBPath, "PG_VERSION")) &&
        File.ReadAllText(Path.Combine(DBPath, "PG_VERSION")).Trim() == Version.Split('.')[0];
}
static class Inventory
{
    public static readonly string User = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Home = Path.Combine(Local, "StarkDev");
    public static readonly string Herd = Path.Combine(User, ".config", "herd");
    public static readonly string DB = Path.Combine(Local, "com.tinyapp.DBngin");
    public static readonly string Hosts = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
    public static bool Inside(string path, string root) => Path.IsPathFullyQualified(path) && Path.GetFullPath(path).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public static string[] Folders(string path)
    {
        try { return Directory.GetDirectories(path); } catch (IOException) { return []; } catch (UnauthorizedAccessException) { return []; }
    }
    public static List<Database> Databases()
    {
        var path = Path.Combine(DB, "Data", "DBEngines.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<List<Database>>(File.ReadAllText(path), new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString }) ?? [] : [];
    }
    public static List<Tool> Scan()
    {
        var result = new List<Tool>();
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
        Add("Mailpit", LocalMail.Binary, "Stark Dev");
        foreach (var dir in Folders(Path.Combine(User, ".rustup", "toolchains"))) Add("Rust", Path.Combine(dir, "bin", "cargo.exe"), "rustup", Path.GetFileName(dir));
        foreach (var dir in Folders(Path.Combine(Local, "Programs", "Python"))) Add("Python", Path.Combine(dir, "python.exe"), "Windows");
        foreach (var dir in Folders(Path.Combine(DB, "Binaries"))) foreach (var v in Folders(dir))
                foreach (var exe in new[] { "postgres", "mysqld", "mariadbd", "mongod", "redis-server", "valkey-server", "memcached" })
                    foreach (var sub in new[] { "bin", "" }) Add(exe, Path.Combine(v, sub, exe + ".exe"), "DBngin", Path.GetFileName(v));
        foreach (var (name, exe) in new[] { ("Node.js", "node"), ("PHP", "php"), ("Go", "go"), ("Python", "python"), ("Rust", "cargo"), ("rustup", "rustup"), ("Nginx", "nginx"), ("Apache", "httpd"), ("Caddy", "caddy"), ("Mailpit", "mailpit"), ("npm", "npm"), ("pnpm", "pnpm"), ("Yarn", "yarn"), ("Bun", "bun"), ("Composer", "composer"), (".NET", "dotnet"), ("Java", "java"), ("Git", "git") })
        {
            var path = Runner.Find(exe + ".exe") ?? Runner.Find(exe + ".cmd") ?? Runner.Find(exe + ".bat");
            if (path != null && !path.Contains(@"\Microsoft\WindowsApps\", StringComparison.OrdinalIgnoreCase)) Add(name, path, "PATH");
        }
        return result.OrderBy(t => t.Name).ThenByDescending(t => t.Version).ToList();
    }
    public static bool PortBusy(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == port);
    public static string Backup()
    {
        var to = Path.Combine(Home, "Backups", DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(to);
        foreach (var f in new[] { Path.Combine(Home, "projects.json"), Hosts, Path.Combine(DB, "Data", "DBEngines.json"), Path.Combine(Herd, "config", "valet", "config.json") })
            if (File.Exists(f)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        return to;
    }
}
