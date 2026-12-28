using Stark;
using System.Text.Json;

var root = Directory.CreateTempSubdirectory("stark-drivers-").FullName;
void Put(string folder, string name, string body)
{
    var path = Path.Combine(folder, name);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, body);
}
var samples = new Dictionary<string, (string, string)>
{
    ["CodeIgniter"] = ("composer.json", "codeigniter4/framework"),
    ["Blazor"] = ("Components/App.razor", ""),
    ["ASP.NET Core"] = ("Program.cs", "WebApplication.CreateBuilder(args)"),
    ["Spring Boot"] = ("pom.xml", "spring-boot"),
    ["Laravel Go"] = ("go.mod", "module app\nrequire go.laravel.com v0.7.0"),
    ["Laravel Rust"] = ("Cargo.toml", "[dependencies]\nlaravel-rust = \"0.7\""),
    ["Rails"] = ("Gemfile", "gem 'rails'"),
    ["Hanami"] = ("Gemfile", "gem 'hanami'"),
    ["Symfony"] = ("composer.json", "{\"require\":{\"symfony/framework-bundle\":\"*\"}}"),
    ["Laravel"] = ("artisan", ""),
    ["Django"] = ("manage.py", "")
};
try
{
    using var json = JsonDocument.Parse(typeof(Project).Assembly.GetManifestResourceStream("StarkControl.Drivers.json")!);
    foreach (var row in json.RootElement.GetProperty("Adapters").EnumerateObject())
    {
        var key = row.Name;
        var folder = Path.Combine(root, key.Replace('/', '_'));
        if (samples.TryGetValue(key, out var pair)) Put(folder, pair.Item1, pair.Item2);
        if (key is "Symfony" or "Laravel") Put(folder, "public/index.php", "");
        if (key.StartsWith("Laravel ")) Put(folder, "package.json", "{}");
        if (row.Value.GetProperty("Provider").GetString() == "Node.js")
            Put(folder, "package.json", "{\"dependencies\":{\"" + key + "\":\"*\"},\"scripts\":{\"dev\":\"example\"}}");
        foreach (var file in row.Value.GetProperty("Files").EnumerateObject())
            Put(folder, file.Name, file.Value.GetString()!.Replace("{name}", "sample"));
        var p = Project.Read(folder);
        if (!Project.Supported(folder) || p.Framework != key || p.NativeArgsIfApplicable().Contains("{port}"))
            throw new Exception(key + " detected as " + p.Framework);
        Console.WriteLine(key + " OK");
    }
}
finally { Directory.Delete(root, true); }

// Optional arguments must point to trusted local projects.
foreach (var path in args)
{
    var p = Project.Read(Path.GetFullPath(path));
    var runner = new Runner(p);
    try
    {
        runner.Start([p]);
        for (int i = 0; i < (p.Runtime == "Rust" ? 9000 : 600) && runner.State == "Starting"; i++) { await Task.Delay(200); runner.Poll(); }
        if (!runner.Ready) throw new Exception(runner.Log);
        using var client = new HttpClient();
        var response = await client.GetAsync("http://127.0.0.1:" + p.Port + (p.Framework.StartsWith("Laravel ") ? "/up" : "/"));
        Console.WriteLine(p.Framework + " " + response.StatusCode);
        response.EnsureSuccessStatusCode();
        if (Environment.GetEnvironmentVariable("STARK_CHECK_ROOT")=="1")
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,"http://127.0.0.1:"+p.Port+"/");
            req.Headers.Host=p.Domain;
            var home = await client.SendAsync(req);
            Console.WriteLine(p.Framework+" "+p.Domain+" / "+home.StatusCode);
            home.EnsureSuccessStatusCode();
        }
    }
    finally { await runner.StopAsync(); }
}

static class Commands
{
    public static string NativeArgsIfApplicable(this Project p) => p.Native ? p.NativeArgs(4123) : p.Command;
}