using System.Text.Json;
namespace Stark;

// Paths come from the user's own app configuration, never a project manifest.
sealed record PortableTools(string RubyBin, string RustBin, string Msys)
{
    public static readonly PortableTools? Current = Load();
    static PortableTools? Load()
    {
        var file = Path.Combine(Inventory.Home, "portable.json");
        if (!File.Exists(file)) return null;
        try
        {
            var paths = JsonSerializer.Deserialize<PortableTools>(File.ReadAllText(file));
            if (paths == null || new[] { paths.RubyBin, paths.RustBin, paths.Msys }.Any(p => string.IsNullOrWhiteSpace(p) || !Path.IsPathFullyQualified(p) || p.Contains(';'))) return null;
            return paths;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
    public string Find(string provider)
    {
        var path = provider switch { "Ruby" => Path.Combine(RubyBin, "ruby.exe"), "Rust" => Path.Combine(RustBin, "cargo.exe"), _ => "" };
        return File.Exists(path) ? path : "";
    }
    public static void SetPath(ProcessStartInfo info, string bin)
    {
        if (bin == "") return;
        var parts = new List<string> { bin };
        var tools = Current;
        if (tools != null && Directory.Exists(tools.Msys))
        {
            string ucrt = Path.Combine(tools.Msys, "ucrt64", "bin");
            if (bin.Equals(tools.RustBin, StringComparison.OrdinalIgnoreCase))
            {
                parts.Insert(0, ucrt);
                info.Environment["RUSTC"] = Path.Combine(bin, "rustc.exe");
                info.Environment["RUSTDOC"] = Path.Combine(bin, "rustdoc.exe");
            }
            if (bin.Equals(tools.RubyBin, StringComparison.OrdinalIgnoreCase))
            {
                info.Environment["RI_DEVKIT"] = tools.Msys;
                info.Environment["MSYSTEM"] = "UCRT64";
                parts.Add(ucrt);
                parts.Add(Path.Combine(tools.Msys, "usr", "bin"));
            }
        }
        info.Environment["PATH"] = string.Join(";", parts) + ";" + info.Environment["PATH"];
    }
}