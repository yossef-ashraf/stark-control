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
    public Dictionary<string, string> DefaultRuntimes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Inventory.Home);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        if (File.Exists(FilePath)) File.Replace(FilePath + ".new", FilePath, FilePath + ".bak");
        else File.Move(FilePath + ".new", FilePath);
    }

    public string GetDefault(string runtimeName) =>
        DefaultRuntimes.TryGetValue(runtimeName, out var path) && File.Exists(path) ? path : PortableTools.Current?.Find(runtimeName) ?? "";

    public void SetDefault(string runtimeName, string path)
    {
        if (string.IsNullOrWhiteSpace(path)) DefaultRuntimes.Remove(runtimeName);
        else DefaultRuntimes[runtimeName] = path;
        Save();
    }
}
