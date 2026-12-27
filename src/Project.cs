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
    public string NodeFolder { get; set; } = "";
    public bool InGroup { get; set; }
    public int Port { get; set; }
    public string[] Scripts { get; set; } = [];
    [JsonIgnore] public Runner? Run { get; set; }
    [JsonIgnore] public string State => Run?.State ?? "Stopped";
    [JsonIgnore] public string BrowserAddress { get; private set; } = "";
    [JsonIgnore] public string LocalAlias => Domain.EndsWith(".test", StringComparison.Ordinal) ? Domain[..^5] + ".localhost" : "";
    public async Task SelectAddress(int proxyPort)
    {
        if (proxyPort == 0) { BrowserAddress = Port == 0 ? "Direct link" : $"127.0.0.1:{Port}"; return; }
        var host = LocalAlias;
        try
        {
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
            var ips = await System.Net.Dns.GetHostAddressesAsync(Domain, timeout.Token);
            if (ips.Length > 0 && ips.All(ip => ip.Equals(System.Net.IPAddress.Loopback))) host = Domain;
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or OperationCanceledException or ArgumentException) { }
        BrowserAddress = host + (proxyPort == 80 ? "" : ":" + proxyPort);
    }
    [JsonIgnore] public string Address => Port == 0 ? "Auto" : $":{Port}";
    [JsonIgnore] public string Command => $"{Manager} run {Script}";
    [JsonIgnore] public string Detail => $"{Framework}   /   {Command}";
    [JsonIgnore] public string Platform => Framework switch { "next" => "Next.js", "vite" => "Vite", "@nestjs/core" => "NestJS", _ => Framework };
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
    [JsonIgnore] public string Tint => Framework switch { "next" => "#282421", "vite" => "#F7DFD1", "@nestjs/core" => "#F7E5E0", _ => "#E4EDDF" };
    [JsonIgnore] public string Ink => Framework switch { "next" => "#FAF7F2", "vite" => "#9F523B", "@nestjs/core" => "#9F3E37", _ => "#406143" };
    public static Project Read(string folder)
    {
        var file = Path.Combine(folder, "package.json");
        if (!File.Exists(file)) throw new Exception("Choose a folder containing package.json.");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        var root = doc.RootElement;
        var p = new Project { Folder = Path.GetFullPath(folder) };
        p.Name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : Path.GetFileName(folder);
        p.Domain = Regex.Replace(p.Name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-') + ".test";
        bool Has(string f) => File.Exists(Path.Combine(folder, f));
        p.Manager = root.TryGetProperty("packageManager", out var m) ? m.GetString()!.Split('@')[0] :
        Has("pnpm-lock.yaml") ? "pnpm" : Has("yarn.lock") ? "yarn" : Has("bun.lock") || Has("bun.lockb") ? "bun" : "npm";
        if (root.TryGetProperty("scripts", out var scripts)) p.Scripts = scripts.EnumerateObject().Select(x => x.Name).Where(ValidScript).ToArray();
        p.Script = new[] { "dev", "start:dev", "dev:frontend", "serve", "start" }.FirstOrDefault(p.Scripts.Contains) ?? "";
        bool Uses(string dep) => new[] { "dependencies", "devDependencies" }.Any(key => root.TryGetProperty(key, out var deps) && deps.TryGetProperty(dep, out _));
        p.Framework = new[] { "next", "nuxt", "astro", "@sveltejs/kit", "@angular/core", "@nestjs/core", "@remix-run/dev", "vite", "express", "fastify", "hono", "koa", "react", "vue", "svelte" }.FirstOrDefault(Uses) ?? "Node.js";
        return p;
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
        if (!IsServerScript(Script)) throw new Exception("Choose a development server script in Settings. Maintenance scripts cannot be started.");
        if (Manager is not ("npm" or "pnpm" or "yarn" or "bun") || !ValidScript(Script) || !Read(Folder).Scripts.Contains(Script)) throw new Exception("Choose an existing package script and a supported manager.");
        if (!Regex.IsMatch(Domain, @"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.test\z")) throw new Exception("Use a unique name like sample.test");
        if (NodeFolder != "" && !File.Exists(Path.Combine(NodeFolder, "node.exe"))) throw new Exception("Choose a directory containing node.exe.");
    }
}
class Catalog(string file)
{
    public List<Project> Items = File.Exists(file) ? JsonSerializer.Deserialize<List<Project>>(File.ReadAllText(file)) ?? [] : [];
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(Items));
        if (File.Exists(file)) File.Replace(file + ".new", file, file + ".bak"); else File.Move(file + ".new", file);
    }
}
