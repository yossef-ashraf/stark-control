using System.Net;
using System.Net.Sockets;
namespace Stark;
sealed public class Runner(Project p)
{
    readonly Job job = new();
    Process? shell;
    public string State { get; private set; } = "Stopped";
    readonly Queue<string> lines = new();
    public string Log { get { lock (lines) return string.Join(Environment.NewLine, lines); } }
    public void Write(string? s)
    {
        if (s == null) return;
        lock (lines)
        {
            if (lines.Count >= 600) lines.Dequeue();
            lines.Enqueue(Regex.IsMatch(s, "password|secret|token|api[_-]?key|authorization|private key|://[^/ ]+@", RegexOptions.IgnoreCase) ? "[sensitive line hidden]" : s[..Math.Min(s.Length, 3000)]);
        }
    }
    public static string? Find(string name, string extra = "") => new[] { extra }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')).Select(x => x.Trim('"')).Where(Path.IsPathFullyQualified).Select(x => Path.Combine(x, name)).FirstOrDefault(File.Exists);
    public bool Ready => State == "Running" && job.Owns(p.Port);
    public void Start(IEnumerable<Project> projects)
    {
        try
        {
            p.Check();
            var manager = Find(p.Manager + ".cmd", p.NodeFolder) ?? Find(p.Manager + ".exe", p.NodeFolder) ?? throw new Exception($"Cannot find {p.Manager} on PATH.");
            if (manager.IndexOfAny(['%', '!', '"', '\r', '\n']) >= 0) throw new Exception("Unsupported package manager path.");
            // Windows can permit a loopback bind alongside an existing wildcard listener.
            var occupied = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(x => x.Port).ToHashSet();
            var candidates = Enumerable.Range(3000, 1000).Prepend(p.Port).Where(x => x >= 3000 && x < 4000);
            p.Port = candidates.FirstOrDefault(port =>
            {
                if (occupied.Contains(port)) return false;
                if (projects.Any(x => x != p && x.Run?.State is ("Starting" or "Running" or "Stopping" or "Stop failed") && x.Port == port)) return false;
                try { using var l = new TcpListener(IPAddress.Loopback, port); l.ExclusiveAddressUse = true; l.Start(); return true; } catch (SocketException) { return false; }
            });
            if (p.Port == 0) throw new Exception("Ports 3000–3999 are busy.");
            var si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/D /Q") { WorkingDirectory = p.Folder, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            si.Environment["PORT"] = p.Port.ToString(); si.Environment["HOST"] = "127.0.0.1";
            if (p.NodeFolder != "") si.Environment["PATH"] = p.NodeFolder + ";" + si.Environment["PATH"];
            var flags = p.Script == "dev" ? p.Framework switch
            {
                "vite" or "astro" or "nuxt" or "@sveltejs/kit" => $"--host 127.0.0.1 --port {p.Port}",
                "next" => $"--hostname 127.0.0.1 --port {p.Port}",
                _ => ""
            } : "";
            if (flags != "" && p.Manager == "npm") flags = "-- " + flags;
            shell = new Process { StartInfo = si };
            shell.OutputDataReceived += (_, e) => Write(e.Data); shell.ErrorDataReceived += (_, e) => Write(e.Data);
            shell.Start();
            // No project code is sent until Windows confirms job membership.
            job.Attach(shell);
            shell.BeginOutputReadLine(); shell.BeginErrorReadLine();
            Write($"> {p.Command} {flags}   PORT={p.Port}");
            shell.StandardInput.WriteLine($"\"{manager}\" run {p.Script} {flags}");
            shell.StandardInput.Close();
            State = "Starting";
        }
        catch (Exception e) { Write(e.Message); _ = StopAsync("Failed"); }
    }
    public void Poll()
    {
        if (State is not ("Starting" or "Running")) return;
        if (shell!.HasExited) { Write("Process exited: " + shell.ExitCode); _ = StopAsync("Exited"); return; }
        if (job.Owns(p.Port)) State = "Running";
        else if (State == "Running" || DateTime.Now - shell.StartTime > TimeSpan.FromSeconds(60)) { Write("No owned listener on 127.0.0.1:" + p.Port + ". Check host and port settings."); _ = StopAsync("Failed"); }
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
                shell?.Dispose();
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



