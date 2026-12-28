using System.Net;
using System.Net.Sockets;
namespace Stark;
sealed public class Runner(Project p)
{
    readonly Job job = new();
    readonly List<Process> children = [];
    Service[] plan = [];
    DateTime launched, lastHealthy;
    public IEnumerable<int> Reservations => State is "Starting" or "Running" or "Stopping" or "Stop failed" ? plan.Select(s => s.Port) : [];
    public string Ports => string.Join("  ·  ", plan.Select(s => s.Label + " :" + s.Port));
    public string State { get; private set; } = "Stopped";
    readonly HashSet<string> hidden = [];
    readonly Queue<string> lines = new();
    public string Log { get { lock (lines) return string.Join(Environment.NewLine, lines); } }
    public void Write(string? s)
    {
        if (s == null) return;
        lock (lines)
        {
            foreach (var value in hidden) if (s.Contains(value, StringComparison.Ordinal)) { s = "[sensitive line hidden]"; break; }
            if (lines.Count >= 600) lines.Dequeue();
            lines.Enqueue(Regex.IsMatch(s, "password|secret|token|api[_-]?key|authorization|private key|://[^/ ]+@", RegexOptions.IgnoreCase) ? "[sensitive line hidden]" : s[..Math.Min(s.Length, 3000)]);
        }
    }
    public static string? Find(string name, string extra = "") => new[] { extra }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')).Select(x => x.Trim('"')).Where(Path.IsPathFullyQualified).Select(x => Path.Combine(x, name)).FirstOrDefault(File.Exists);
    public bool Ready => State == "Running" && plan.Length > 0 && plan.All(service => job.Owns(service.Port));
    public void Start(IEnumerable<Project> projects)
    {
        try { StartPlan(projects, Service.Plan(p)); }
        catch (Exception e) { Write(e.Message); _ = StopAsync("Failed"); }
    }
    internal void StartPlan(IEnumerable<Project> projects, Service[] services)
    {
        try
        {
            plan = services;
            Service.Reserve(plan, p, projects);
            launched = lastHealthy = DateTime.UtcNow;
            State = "Starting";
            foreach (var service in plan.Reverse()) StartChild(service);
        }
        catch (Exception e) { Write(e.Message); _ = StopAsync("Failed"); }
    }
    void StartChild(Service service)
    {
        var pkg = service.Package;
        var manager = pkg.Native ? pkg.RuntimePath : Find(pkg.Manager + ".cmd", pkg.NodeFolder) ?? Find(pkg.Manager + ".exe", pkg.NodeFolder) ?? throw new Exception("Cannot find " + pkg.Manager + " on PATH.");
        if (manager.IndexOfAny(['%', '!', '"', '\r', '\n']) >= 0) throw new Exception("Unsupported package manager path.");
        var si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/D /Q")
        {
            WorkingDirectory = pkg.Folder,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (pkg.Framework == "Static") si.WorkingDirectory = StaticServer.Prepare(pkg, service.Port);
        if (pkg.Driver != null) foreach (var (key, value) in pkg.Driver.Env) si.Environment[key] = Drivers.Expand(value, service.Port, pkg.Domain);
        foreach (var (key, encrypted) in p.ProtectedEnvironment)
        {
            var value = ProjectSecrets.Open(encrypted);
            if (value.Length > 0) lock (lines) hidden.Add(value);
            si.Environment[ProjectSecrets.Validate(key)] = value;
        }
        service.Configure(si, plan, p);
        if (pkg.Framework == "Go") { si.Environment["GOTOOLCHAIN"] = "local"; si.Environment["GOPROXY"] = "off"; }
        if (pkg.Native) PortableTools.SetPath(si, Path.GetDirectoryName(manager) ?? "");
        else if (pkg.NodeFolder != "") si.Environment["PATH"] = pkg.NodeFolder + ";" + si.Environment["PATH"];
        var flags = service.Script == "dev" || (pkg.Framework == "@angular/core" && service.Script == "start") ? pkg.Framework switch
        {
            "react" or "vue" or "svelte" when pkg.UsesVite(service.Script) => $"--host 127.0.0.1 --port {service.Port}",
            "vite" or "astro" or "nuxt" or "@sveltejs/kit" => $"--host 127.0.0.1 --port {service.Port}",
            "@angular/core" => $"--host 127.0.0.1 --port {service.Port}",
            "next" => $"--hostname 127.0.0.1 --port {service.Port}",
            _ => ""
        } : "";
        if (flags != "" && pkg.Manager == "npm") flags = "-- " + flags;
        var shell = new Process { StartInfo = si };
        void Capture(object sender, DataReceivedEventArgs e) { if (e.Data != null) Write($"[{service.Label}] {e.Data}"); }
        shell.OutputDataReceived += Capture; shell.ErrorDataReceived += Capture;
        shell.Start(); children.Add(shell);
        try { job.Attach(shell); } catch { shell.StandardInput.Close(); throw; }
        shell.BeginOutputReadLine(); shell.BeginErrorReadLine();
        Write($"[{service.Label}] {pkg.Command} {flags} PORT={service.Port}");
        shell.StandardInput.WriteLine(pkg.Native ? $"\"{manager}\" {pkg.NativeArgs(service.Port)}" : $"\"{manager}\" run {service.Script} {flags}");
        shell.StandardInput.Close();
    }
    public void Poll()
    {
        if (State is not ("Starting" or "Running")) return;
        foreach (var child in children)
        {
            if (!child.HasExited) continue;
            Write("Service exited: " + child.ExitCode + ". See the preceding log. Check dependencies and other running instances.");
            _ = StopAsync(child.ExitCode == 0 ? "Exited" : "Failed"); return;
        }
        var missing = plan.Where(x => !job.Owns(x.Port)).ToList();
        var now = DateTime.UtcNow;
        if (missing.Count == 0) { State = "Running"; lastHealthy = now; return; }
        if (State == "Running" && now - lastHealthy > TimeSpan.FromSeconds(2))
        {
            State = "Starting"; launched = now; Write("Waiting for service restart...");
        }
        if (State == "Starting" && now - launched > TimeSpan.FromSeconds(p.Runtime == "Rust" ? 1800 : 120))
        {
            Write("Missing listener: " + string.Join(", ", missing.Select(x => x.Label + " :" + x.Port)));
            _ = StopAsync("Failed");
        }
    }
    Task<bool>? stopping;
    public Task<bool> StopAsync(string result = "Stopped")
    {
        if (stopping is { IsCompleted: false }) return stopping;
        if (stopping?.IsCompletedSuccessfully == true && stopping.Result) return stopping;
        State = "Stopping";
        Write($"Stopping {p.Name} on port {p.Port}...");
        return stopping = FinishAsync(result);
    }
    async Task<bool> FinishAsync(string result)
    {
        try
        {
            await Task.Run(() =>
            {
                job.TerminateAndWait();
                if (result == "Stopped" && p.Port > 0)
                {
                    var clock = Stopwatch.StartNew();
                    while (true)
                    {
                        try
                        {
                            using var probe = new TcpListener(IPAddress.Loopback, p.Port);
                            probe.ExclusiveAddressUse = true;
                            probe.Start(); break;
                        }
                        catch (SocketException)
                        {
                            if (clock.ElapsedMilliseconds > 2500)
                            {
                                Write($"Port {p.Port} still unavailable. No unrelated process was terminated.");
                                break;
                            }
                            System.Threading.Thread.Sleep(40);
                        }
                    }
                }
                job.Dispose();
                foreach (var child in children) child.Dispose();
            });
            State = result;
            Write($"{result} · {p.Name} · no active project processes.");
            return true;
        }
        catch (Exception ex)
        {
            State = "Stop failed";
            Write("Stop failed: " + ex.Message);
            return false;
        }
    }
}
