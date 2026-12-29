using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
namespace Stark;

// A plan is resolved from manifests before confirmation. Each child gets a separate
// working directory, environment and reservation, but shares its project's job.
internal record Service(Project Package, string Script, string Label)
{
    public int Port { get; set; }
    public bool IsApi => Package.Framework == "@nestjs/core";
    public string Description => $"{Label}: {Package.Command}  ({Package.Folder})";
    public static Service[] Plan(Project root)
    {
        root.Check();
        bool Has(string name) => File.Exists(Path.Combine(root.Folder, name, "package.json"));
        Service Child(string name, string script, string label)
        {
            var child = Project.Read(Path.Combine(root.Folder, name));
            child.Manager = root.Manager; child.NodeFolder = root.NodeFolder; child.Script = script;
            child.Check();
            return new(child, script, label);
        }
        if (!root.UseRootScript && root.Script == "dev" && root.Scripts.Contains("dev:web") && root.Scripts.Contains("dev:server") && Has("console-web") && Has("console-server"))
            return [Child("console-web", "dev", "Web"), Child("console-server", "start:dev", "API")];
        if (!root.UseRootScript && root.Script == "dev:frontend" && root.Scripts.Contains("dev:backend") && Has("apps/frontend") && Has("apps/backend"))
            return [Child("apps/frontend", "dev", "Web"), Child("apps/backend", "start:dev", "API")];
        return [new(root, root.Script, "App")];
    }

    public static void Reserve(Service[] plan, Project root, IEnumerable<Project> projects)
    {
        var taken = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(x => x.Port).ToHashSet();
        foreach (var other in projects.Where(x => x != root && x.Run != null))
            taken.UnionWith(other.Run!.Reservations);
        foreach (var service in plan)
        {
            int preferred = service == plan[0] ? root.PreferredPort : 4100;
            if (service.IsApi && (service != plan[0] || preferred == 0))
            {
                foreach (var name in new[] { ".env.local", ".env" })
                {
                    var file = Path.Combine(service.Package.Folder, name);
                    if (!File.Exists(file)) continue;
                    var line = File.ReadLines(file).FirstOrDefault(x => Regex.IsMatch(x, @"^PORT=\d{4,5}\s*$"));
                    if (line != null) { preferred = int.Parse(line[5..]); break; }
                }
            }
            var range = Enumerable.Range(service.IsApi ? 4000 : 3000, 1000);
            service.Port = range.Prepend(preferred).Where(n => n >= 1024 && n <= 65535 && !taken.Contains(n)).FirstOrDefault(n =>
            {
                try { using var probe = new TcpListener(IPAddress.Loopback, n); probe.ExclusiveAddressUse = true; probe.Start(); return true; }
                catch (SocketException) { return false; }
            });
            if (service.Port == 0) throw new Exception("No free port for " + service.Label);
            taken.Add(service.Port);
        }
        root.BoundPort = plan[0].Port;
    }

    // Nest's listen(PORT) defaults to all interfaces. Restrict only the assigned
    // listener in these child processes; leave IPC, other ports and project files alone.
    static string BindModule()
    {
        const string source = """
        const net = require('node:net');
        const listen = net.Server.prototype.listen;
        net.Server.prototype.listen = function (...args) {
          const opts = args[0];
          if (Number(opts?.port ?? opts) === Number(process.env.STARK_LISTEN_PORT)) {
            if (typeof opts === 'object') args[0] = {...opts, host:'127.0.0.1'};
            else if (typeof args[1] === 'string') args[1]='127.0.0.1';
            else args.splice(1,0,'127.0.0.1');
          }
          return listen.apply(this,args);
        };
        """;
        var dir = Path.Combine(Inventory.Home, "runtime");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "loopback-v1.cjs");
        if (!File.Exists(file) || File.ReadAllText(file) != source) File.WriteAllText(file, source);
        return file.Replace('\\', '/');
    }
    public void Configure(ProcessStartInfo info, Service[] plan, Project root)
    {
        var env = info.Environment;
        env["PORT"] = Port.ToString(); env["HOST"] = "127.0.0.1";
        if (IsApi || Package.Framework is "express" or "fastify")
        {
            env["STARK_LISTEN_PORT"] = Port.ToString();
            env.TryGetValue("NODE_OPTIONS", out var options);
            env["NODE_OPTIONS"] = (options + " --require \"" + BindModule() + "\"").Trim();
        }
        if (plan.Length != 2) return;
        if (this == plan[0] && Path.GetFileName(plan[0].Package.Folder) == "console-web")
        {
            string origin = "http://127.0.0.1:" + plan[1].Port;
            env.TryAdd("CONSOLE_BACKEND_ORIGIN", origin);
            env.TryAdd("CONSOLE_BACKEND_URL", origin);
            env.TryAdd("NEXT_PUBLIC_CONSOLE_API_URL", "/console-api");
        }
        else if (this == plan[1] && !env.ContainsKey("CORS_ORIGINS"))
        {
            var origins = new HashSet<string> { $"http://127.0.0.1:{root.Port}", $"http://localhost:{root.Port}" };
            foreach (var name in root.Hostnames)
            {
                if (root.HttpPort > 0) origins.Add("http://" + name + (root.HttpPort == 80 ? "" : ":" + root.HttpPort));
                if (root.HttpsPort > 0) origins.Add("https://" + name + ":" + root.HttpsPort);
            }
            env["CORS_ORIGINS"] = string.Join(",", origins);
        }
    }
}
