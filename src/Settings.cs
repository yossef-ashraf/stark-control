using System.Text.Json;
namespace Stark;

sealed class AppSettings
{
    public int PhpBasePort { get; set; }
    public string Theme { get; set; } = "System";
    public string Language { get; set; } = "en";
    public bool MinimizeToTray { get; set; } = false;
    public string PhpMyAdminPath { get; set; } = "";
    static string FilePath => Path.Combine(Inventory.Home, "settings.json");
    string destination = FilePath;
    public Dictionary<string, string> DefaultRuntimes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [System.Text.Json.Serialization.JsonIgnore] public string? ReadError { get; private set; }
    public static AppSettings Load() => Read(FilePath);
    internal static AppSettings Read(string path)
    {
        try
        {
            var value = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? throw new JsonException("Empty settings");
            if (value.Theme == null || value.Language == null || value.DefaultRuntimes == null) throw new JsonException("Incomplete settings");
            value.destination = path;
            return value;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new() { destination = path }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        { return new() { ReadError = $"Settings unavailable. Review {path} and its .bak before restarting. {e.Message}" }; }
    }

    public void Save()
    {
        if (ReadError != null) throw new IOException(ReadError);
        var FilePath = destination;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        if (File.Exists(FilePath)) File.Replace(FilePath + ".new", FilePath, FilePath + ".bak");
        else File.Move(FilePath + ".new", FilePath);
    }

    public string GetDefault(string runtimeName) =>
        DefaultRuntimes.TryGetValue(runtimeName, out var path) && File.Exists(path) ? path : PortableTools.Current?.Find(runtimeName) ?? "";

    public void SetDefault(string runtimeName, string path)
    {
        var previous = new Dictionary<string,string>(DefaultRuntimes, StringComparer.OrdinalIgnoreCase);
        if (runtimeName is "Nginx" or "Caddy" or "Apache")
        {
            if (path != "") DefaultRuntimes["Static"] = path;
            else if (DefaultRuntimes.GetValueOrDefault("Static") == DefaultRuntimes.GetValueOrDefault(runtimeName)) DefaultRuntimes.Remove("Static");
        }
        if (string.IsNullOrWhiteSpace(path)) DefaultRuntimes.Remove(runtimeName);
        else DefaultRuntimes[runtimeName] = path;
        try { Save(); } catch { DefaultRuntimes = previous; throw; }
    }
}
