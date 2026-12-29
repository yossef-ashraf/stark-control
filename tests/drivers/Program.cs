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
    ["CodeIgniter"] = ("composer.json", "{\"require\":{\"codeigniter4/framework\":\"*\"}}"),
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
    var mixed = Path.Combine(root, "mixed");
    Put(mixed, "composer.json", "{\"description\":\"symfony/framework-bundle\"}");
    Put(mixed, "deno.json", "{}");
    Put(mixed, "index.ts", "Bun.serve({})");
    var choices = Drivers.Candidates(mixed).ToArray();
    if (!choices.Contains("Deno") || !choices.Contains("Bun") || choices.Contains("Symfony")) throw new Exception("Mixed folder");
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
        var provider = row.Value.GetProperty("Provider").GetString()!;
        var generated = ComposeTemplates.BuildDockerFiles(provider, key, "sample", 0, false, false, false, false, false);
        if (!generated.Dockerfile.StartsWith("FROM ") || generated.Dockerfile.Contains("tail -f") ||
            generated.Dockerfile.Contains("http.server") || !generated.Compose.Contains("127.0.0.1:") ||
            !generated.Compose.Contains("HOST=0.0.0.0")) throw new Exception("Container contract " + key);
        if (Environment.GetEnvironmentVariable("STARK_CHECK_NATIVE") == "1" && key is ("PHP" or "Go" or ".NET Native"))
        {
            var created = Path.Combine(root, "created" + provider.Replace(".", ""));
            Drivers.Scaffold(created, Drivers.Current.Adapters[key], "sample");
            var project = Project.Read(created);
            if (project.Framework != key) throw new Exception("Scaffold detection " + key);
            var run = new Runner(project);
            try
            {
                run.Start([project]);
                for (int i = 0; i < 600 && run.State == "Starting"; i++) { await Task.Delay(200); run.Poll(); }
                if (!run.Ready) throw new Exception(run.Log);
                using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
                var body = await http.GetStringAsync("http://127.0.0.1:" + project.Port + "/");
                if (body.Trim() != (key == "PHP" ? "Stark Control" : "Ready")) throw new Exception("Unexpected response " + key);
            }
            finally { if (!await run.StopAsync()) throw new Exception(run.Log); }
            Console.WriteLine(key + " detection=PASS template=PASS create=PASS native=PASS http=PASS stop=PASS container=SKIPPED (separate suite)");
            continue;
        }
        Console.WriteLine(key + " detection=PASS template=PASS create/native/container/http/stop=SKIPPED (fixture only, see integration checks)");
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
    finally { if (!await runner.StopAsync()) throw new Exception(runner.Log); }
}

static class Commands
{
    public static string NativeArgsIfApplicable(this Project p) => p.Native ? p.NativeArgs(4123) : p.Command;
}