using System.Windows;
using System.Threading;
using System.Net.Http;
namespace Stark;
class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if DEBUG
        if (args.SequenceEqual(new[] { "--preview" }) || args.SequenceEqual(new[] { "--check-ui" }))
        {
            var preview = LoadTheme(new Application());
            var window = new Desktop(new Catalog(Path.Combine(Path.GetTempPath(), "StarkPreview-" + Guid.NewGuid() + ".json"))) { Title = "Stark Control Preview" };
            if (args[0] == "--check-ui") window.ContentRendered += window.VerifyPanels;
            var code = preview.Run(window);
            return Environment.ExitCode != 0 ? Environment.ExitCode : code;
        }
        if (args.Length == 3 && args[0] == "--check") return Check(args[1], args[2]).GetAwaiter().GetResult();
#endif
        using var mutex = new Mutex(true, @"Local\StarkControl.Desktop.01", out var first);
        if (!first) { Activation.Request(); return 0; }
        try
        {
            using var signal = Activation.Listen();
            var app = LoadTheme(new Application());
            var desktop = new Desktop(Catalog.Open(Path.Combine(Inventory.Home, "projects.json")));
            var listener = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
                desktop.Dispatcher.InvokeAsync(desktop.Restore), null, Timeout.Infinite, false);
            try { return app.Run(desktop); }
            finally { listener.Unregister(null); }
        }
        catch (Exception e) { Notice.Show(e.Message, "Stark Control"); return 1; }
    }
    static Application LoadTheme(Application app)
    {
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml", UriKind.Absolute) });
        Appearance.Initialize(app);
        return app;
    }
#if DEBUG
    static async Task<int> Check(string path, string output)
    {
        var a = Project.Read(path); var b = Project.Read(path); b.Domain = "second.test";
        var proxy = new Proxy();
        using var busy = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
        try
        {
            busy.Start();
            var taken = ((System.Net.IPEndPoint)busy.LocalEndpoint).Port;
            a.Port = b.Port = taken;
            var snapshot = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var catalog = new Catalog(snapshot);
                catalog.Items.Add(a); catalog.Save();
                if (new Catalog(snapshot).Items.Single().Domain != a.Domain) throw new Exception("Persistence");
                a.Domain = "bad/input";
                bool rejected = false;
                try { a.Check(); } catch { rejected = true; }
                if (!rejected) throw new Exception("Validation");
                a.Domain = "first.test"; a.Aliases = ["api.first.test"];
            }
            finally { File.Delete(snapshot); }
            await proxy.Start(18891);
            foreach (var p in new[] { a, b }) { p.Run = new Runner(p); p.Run.Start([a, b]); proxy.Register(p); }
            async Task Wait(Project p)
            {
                for (int i = 0; i < 100 && !p.Run!.Ready; i++) { await Task.Delay(120); p.Run.Poll(); }
                if (!p.Run!.Ready) throw new Exception(p.State + " " + p.Run.Log);
            }
            await Wait(a); await Wait(b);
            if (a.PreferredPort != taken || b.PreferredPort != taken || System.Text.Json.JsonSerializer.Deserialize<Project>(System.Text.Json.JsonSerializer.Serialize(a))!.Port != taken) throw new Exception("Preferred port overwritten");
            var checks = await EnvironmentChecks.Run(proxy, a, path, Wait, Fetch);
            if (a.Port == b.Port || a.Port == taken || b.Port == taken || a.Port == 0 || b.Port == 0) throw new Exception("Port collision");
            async Task<string> Fetch(string domain)
            {
                using var msg = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:18891/");
                msg.Headers.Host = domain;
                using var response = await http.SendAsync(msg);
                return (int)response.StatusCode + " " + await response.Content.ReadAsStringAsync();
            }
            if (await Fetch("api.first.test") != "200 Stark fixture " + a.Port) throw new Exception("Alias routing");
            foreach (var p in new[] { a, b }) if (await Fetch(p.Domain) != "200 Stark fixture " + p.Port) throw new Exception("Routing");
            if (await Fetch("api.first.localhost") != "200 Stark fixture " + a.Port) throw new Exception("Local alias routing");
            foreach (var p in new[] { a, b }) if (await Fetch(p.LocalAlias) != "200 Stark fixture " + p.Port) throw new Exception("Alias");
            if (!(await Fetch("unknown.test")).StartsWith("404")) throw new Exception("unknown host");
            var pending = a.Run!.StopAsync();
            if (!await a.Run.StopAsync() || !await pending || a.State != "Stopped") throw new Exception(a.Run.Log);
            if (!b.Run!.Ready || !(await Fetch(a.Domain)).StartsWith("503")) throw new Exception("Isolation");
            proxy.Remove(a);
            if (!(await Fetch(a.Domain)).StartsWith("404")) throw new Exception("Stale route");
            proxy.Register(a);
            using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, a.Port); probe.Start(); probe.Stop();
            a.Run = new Runner(a); a.Run.Start([a, b]); await Wait(a);
            if (!await a.Run.StopAsync()) throw new Exception(a.Run.Log);
            a.Run = new Runner(a); a.Run.Start([a, b]);
            if (a.State != "Starting" || !await a.Run.StopAsync() || !b.Run.Ready) throw new Exception("Stop during start");
            var maintenance = Project.Read(Path.Combine(path, "maintenance"));
            if (maintenance.Script != "" || Project.IsServerScript("keys:generate")) throw new Exception("Unsafe script selection");
            var pair = Project.Read(Path.Combine(path, "pair"));
            pair.Run = new Runner(pair);
            try
            {
                pair.Run.Start([a, b, pair]); await Wait(pair);
                var ports = pair.Run.Reservations.ToArray();
                if (ports.Length != 2 || ports.Append(b.Port).Distinct().Count() != 3) throw new Exception("Shared port");
                foreach (var port in ports)
                    if (await http.GetStringAsync($"http://127.0.0.1:{port}") != "Stark fixture " + port) throw new Exception("Paired service missing");
                if (!await pair.Run.StopAsync() || !b.Run.Ready) throw new Exception("Group isolation");
                foreach (var port in ports)
                {
                    if (!pair.Run.Log.Contains($"Port {port} released.")) throw new IOException("Missing port release report");
                    using var released = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
                    released.Start();
                }
            }
            finally { await pair.Run.StopAsync(); }
            File.WriteAllText(output, $"PASS {checks} / safe script selection / two-service project / group stop / persistence / invalid domain / parallel / conflict / routing / localhost alias / unknown host / double stop / stop during start / isolation / restart : {a.Port}, {b.Port}");
            return 0;
        }
        catch (Exception e) { File.WriteAllText(output, e.ToString()); return 1; }
        finally { if (a.Run != null) await a.Run.StopAsync(); if (b.Run != null) await b.Run.StopAsync(); await proxy.Close(); }
    }
#endif
}
