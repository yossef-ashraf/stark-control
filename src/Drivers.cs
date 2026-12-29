using System.Text.Json;
namespace Stark;

sealed record Provider(string Exe, Dictionary<string, string> Actions);
sealed record Adapter(string Provider, string File, string Contains, string Run, string Create,
    Dictionary<string, string> Actions, Dictionary<string, string> Files, Dictionary<string, string> Env,
    int Port = 0, string Domain = "{name}.test")
{
    public bool Matches(string folder)
    {
        if (File == "") return false;
        var path = Drivers.Child(folder, File);
        if (!System.IO.File.Exists(path)) return false;
        if (Contains == "") return true;
        if (new FileInfo(path).Length > 2_000_000) return false;
        if (File == "composer.json")
        {
            try
            {
                using var json = JsonDocument.Parse(System.IO.File.ReadAllBytes(path));
                return json.RootElement.ValueKind == JsonValueKind.Object && new[] { "require", "require-dev" }.Any(section =>
                    json.RootElement.TryGetProperty(section, out var dependencies) && dependencies.ValueKind == JsonValueKind.Object &&
                    dependencies.TryGetProperty(Contains, out _));
            }
            catch (JsonException) { return false; }
        }
        return System.IO.File.ReadLines(path).Any(line => !line.TrimStart().StartsWith('#') &&
            line.Contains(Contains, StringComparison.OrdinalIgnoreCase));
    }
}
sealed record Drivers(Dictionary<string, Provider> Providers, Dictionary<string, Adapter> Adapters)
{
    public static readonly string Custom = Path.Combine(Inventory.Home, "drivers.json");
    public static readonly Drivers Current = Load();
    public string? Error { get; private set; }
    internal static Drivers Load(string? file = null)
    {
        using var stream = typeof(Drivers).Assembly.GetManifestResourceStream("StarkControl.Drivers.json")!;
        var defaults = JsonSerializer.Deserialize<Drivers>(stream)!;
        file ??= Custom;
        if (!File.Exists(file)) return defaults;
        try
        {
            var extra = JsonSerializer.Deserialize<Drivers>(File.ReadAllText(file))!;
            var merged = new Drivers(new(defaults.Providers), new(extra.Adapters));
            foreach (var (name, p) in extra.Providers)
            {
                if (!Regex.IsMatch(p.Exe, @"\A[\w.-]+\.exe\z") || p.Actions == null) throw new IOException(name);
                if (p.Actions.Count == 0 || p.Actions.Any(x => string.IsNullOrWhiteSpace(x.Value))) throw new IOException("Missing actions for " + name);
                merged.Providers[name] = p;
            }
            foreach (var (name, a) in extra.Adapters)
            {
                if (!merged.Providers.ContainsKey(a.Provider) || string.IsNullOrWhiteSpace(a.File) ||
                    string.IsNullOrWhiteSpace(a.Run) || a.Actions == null || a.Files == null || a.Env == null ||
                    a.Contains == null || a.Create == null || a.Domain == null || a.Run.IndexOfAny(['\r', '\n']) >= 0)
                    throw new IOException("Invalid adapter " + name);
                Child(Inventory.Home, a.File);
                foreach (var path in a.Files.Keys) Child(Inventory.Home, path);
                if (a.Port != 0 && a.Port is < 1024 or > 65535 || !Project.ValidDomain(a.Domain.Replace("{name}", "sample")) ||
                    a.Env.Any(x => x.Value == null || !Regex.IsMatch(x.Key, @"\A[A-Za-z_][A-Za-z0-9_]*\z")) ||
                    a.Actions.Any(x => string.IsNullOrWhiteSpace(x.Value)) || a.Files.Values.Any(x => x == null))
                    throw new IOException("Invalid template, port, environment or .test domain in " + name);
            }
            foreach (var pair in defaults.Adapters) merged.Adapters.TryAdd(pair.Key, pair.Value);
            return merged;
        }
        catch (Exception ex) { defaults.Error = ex.Message; return defaults; }
    }
    public static string Child(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Contains(':') || relative.Split('/', '\\').Any(s => s is "" or "." or ".."))
            throw new IOException("Invalid driver path");
        return Path.Combine(root, relative);
    }
    public static Adapter? For(string name) => Current.Adapters.GetValueOrDefault(name) is { Run.Length: > 0 } a ? a : null;
    public static IEnumerable<string> Candidates(string folder) => Current.Adapters.Where(x => x.Value.Matches(folder)).Select(x => x.Key);
    public static string Detect(string folder) => Candidates(folder).FirstOrDefault() ?? "";
    public static string Expand(string value, int port, string domain) =>
        value.Replace("{port}", port.ToString()).Replace("{domain}", domain).Replace("{host}", "127.0.0.1");

    public static void Scaffold(string folder, Adapter adapter, string name)
    {
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("Choose an unused folder.");
        Directory.CreateDirectory(folder);
        foreach (var (file, content) in adapter.Files)
        {
            var target = Child(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var writer = new StreamWriter(File.Open(target, FileMode.CreateNew));
            writer.Write(content.Replace("{name}", name));
        }
    }
}