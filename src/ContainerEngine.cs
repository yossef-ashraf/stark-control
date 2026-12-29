using System.Threading;
namespace Stark;

static class ContainerEngine
{
    const string Pipe = "npipe:////./pipe/dockerDesktopLinuxEngine";
    public static async Task<string> Invoke(string[] args, CancellationToken cancel = default,
        string? variable = null, string? value = null, Action<string>? progress = null)
    {
        cancel.ThrowIfCancellationRequested();
        var exe = Runner.Find("docker.exe") ?? throw new IOException("Install Docker Desktop first.");
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        info.Environment.Remove("DOCKER_CONTEXT");
        info.Environment.Remove("DOCKER_HOST");
        if (args[0] != "desktop") { info.ArgumentList.Add("--host"); info.ArgumentList.Add(Pipe); }
        foreach (var arg in args) info.ArgumentList.Add(arg);
        if (variable != null) info.Environment[variable] = value;
        using var process = Process.Start(info) ?? throw new IOException("Docker failed to start.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));
        async Task<string> Read(StreamReader reader)
        {
            var lines = new Queue<string>();
            while (await reader.ReadLineAsync() is string line)
            {
                if (!string.IsNullOrEmpty(value)) line = line.Replace(value, "***");
                if (Regex.IsMatch(line, @"password|secret|token|authorization|api[_-]?key|://[^/ ]+@", RegexOptions.IgnoreCase)) line = "[sensitive line hidden]";
                if (lines.Count >= 250) lines.Dequeue();
                lines.Enqueue(line[..Math.Min(2000, line.Length)]);
                progress?.Invoke(lines.Last());
            }
            return string.Join(Environment.NewLine, lines).Trim();
        }
        var output = Read(process.StandardOutput);
        var error = Read(process.StandardError);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            throw new IOException("Docker client stopped. Refresh the list to check the engine state.");
        }
        var result = await output.WaitAsync(timeout.Token);
        var message = await error.WaitAsync(timeout.Token);
        if (process.ExitCode != 0) throw new IOException(message == "" ? $"Docker exited with code {process.ExitCode}" : message);
        return result;
    }
    public static async Task<string> Owned(string name, CancellationToken token = default)
    {
        var id = await Invoke(["inspect", "--type", "container", "--format", "{{.Id}} {{index .Config.Labels \"stark.control\"}}", name], token);
        return ValidateManagedId(id);
    }
    internal static string ValidateManagedId(string id)
    {
        if (!Regex.IsMatch(id, @"\A[a-f0-9]{64} managed\z")) throw new IOException("Only Stark Control instances can be changed.");
        return id[..64];
    }
}