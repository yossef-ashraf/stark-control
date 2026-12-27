namespace Stark;

record Listener(string Network, string Address, int Port, int Pid, string Owner, string Image)
{
    public static async Task<List<Listener>> Read()
    {
        var data = await Commands.Run(Path.Combine(Environment.SystemDirectory, "netstat.exe"), "-ano");
        var result = new List<Listener>();
        foreach (var line in data.Split('\n'))
        {
            var fields = Regex.Split(line.Trim(), @"\s+");
            if (fields.Length < 4 || fields[0] is not ("TCP" or "UDP") || (fields[0] == "TCP" && !fields[2].EndsWith(":0"))) continue;
            if (!int.TryParse(fields[1].Split(':').Last(), out var port) || !int.TryParse(fields[^1], out var pid)) continue;
            string name = "System or inaccessible", image = "";
            try { using var p = Process.GetProcessById(pid); name = p.ProcessName; image = p.MainModule?.FileName ?? ""; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            result.Add(new(fields[0], fields[1], port, pid, name, image));
        }
        return result.OrderBy(r => r.Port).ToList();
    }
}
static class Commands
{
    public static ProcessStartInfo Info(string exe, params string[] args)
    {
        var si = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
        foreach (var a in args) si.ArgumentList.Add(a);
        return si;
    }
    public static async Task<string> Run(string exe, params string[] args)
    {
        var si = Info(exe, args); si.CreateNoWindow = true;
        // A long-lived postgres child can keep inherited pipes open after pg_ctl exits.
        bool capture = !Path.GetFileName(exe).Equals("pg_ctl.exe", StringComparison.OrdinalIgnoreCase);
        si.RedirectStandardOutput = si.RedirectStandardError = capture;
        using var p = Process.Start(si)!;
        var output = capture ? p.StandardOutput.ReadToEndAsync() : Task.FromResult(""); var error = capture ? p.StandardError.ReadToEndAsync() : Task.FromResult("");
        try
        {
            await Task.WhenAll(p.WaitForExitAsync(), output, error).WaitAsync(TimeSpan.FromSeconds(45));
        }
        catch (TimeoutException) { if (!p.HasExited) p.Kill(); throw; }
        if (p.ExitCode != 0) throw new IOException(Path.GetFileName(exe) + " returned " + p.ExitCode + ". Check connectivity, credentials and permissions.");
        return (await output).Trim();
    }
}
class Postgres
{
    readonly Dictionary<string, (int Pid, DateTime Started)> managed = new(StringComparer.OrdinalIgnoreCase);
    public static bool Matches(Database db, Listener? row)
    {
        if (row == null || !db.ValidPostgres || row.Port != db.Port || row.Network != "TCP" || !db.Exe("postgres").Equals(row.Image, StringComparison.OrdinalIgnoreCase)) return false;
        string pid = Path.Combine(db.DBPath, "postmaster.pid");
        if (!File.Exists(pid)) return false;
        var lines = File.ReadLines(pid).Take(4).ToArray();
        return lines.Length == 4 && lines[0] == row.Pid.ToString() && Path.GetFullPath(lines[1]).Equals(Path.GetFullPath(db.DBPath), StringComparison.OrdinalIgnoreCase) && lines[3] == db.Port.ToString();
    }
    public bool Owned(Database db, Listener row)
    {
        if (!managed.TryGetValue(db.DBPath, out var saved) || saved.Pid != row.Pid) return false;
        using var p = Process.GetProcessById(row.Pid); return p.StartTime == saved.Started && Matches(db, row);
    }
    static void Guard(Database db)
    {
        if (!db.ValidPostgres || Process.GetProcessesByName("DBngin").Length > 0) throw new IOException("Check this instance and close DBngin first.");
    }
    public async Task Start(Database db)
    {
        Guard(db);
        if (Inventory.PortBusy(db.Port) || File.Exists(Path.Combine(db.DBPath, "postmaster.pid"))) throw new IOException("Port or PID file in use. No automatic cleanup.");
        var log = Path.Combine(Inventory.Home, "Logs"); Directory.CreateDirectory(log);
        await Commands.Run(db.Exe("pg_ctl"), "start", "-w", "-t", "30", "-D", db.DBPath, "-l", Path.Combine(log, "postgres-" + db.Port + ".log"), "-o", "-h 127.0.0.1 -p " + db.Port);
        var row = (await Listener.Read()).FirstOrDefault(r => Matches(db, r)) ?? throw new IOException("Unable to confirm instance identity.");
        using var p = Process.GetProcessById(row.Pid); managed[db.DBPath] = (row.Pid, p.StartTime);
    }
    public async Task Stop(Database db)
    {
        Guard(db);
        var row = (await Listener.Read()).FirstOrDefault(r => Matches(db, r));
        if (row == null || !Owned(db, row)) throw new IOException("Not started by this session.");
        await Commands.Run(db.Exe("pg_ctl"), "stop", "-w", "-t", "30", "-D", db.DBPath, "-m", "smart");
        managed.Remove(db.DBPath);
    }
    public static async Task<string[]> Connection(Database db)
    {
        if (!(await Listener.Read()).Any(r => Matches(db, r) && r.Address == "127.0.0.1:" + db.Port)) throw new IOException("Cannot verify the loopback PostgreSQL instance.");
        return ["-h", "127.0.0.1", "-p", db.Port.ToString(), "-U", "postgres"];
    }
    public static async Task<string> List(Database db) => await Commands.Run(db.Exe("psql"), [.. await Connection(db), "-X", "-w", "-d", "postgres", "-Atc", "SELECT datname FROM pg_database WHERE datallowconn AND NOT datistemplate ORDER BY 1"]);
    public static async Task<string> Restore(Database db, string file)
    {
        if (!Inventory.Inside(file, Path.Combine(Inventory.Home, "Backups")) || !file.EndsWith(".dump", StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a local Stark dump.");
        await Commands.Run(db.Exe("pg_restore"), "--list", file);
        var target = "stark_restore_" + Guid.NewGuid().ToString("N")[..12];
        await Commands.Run(db.Exe("createdb"), [.. await Connection(db), "-w", "-T", "template0", target]);
        await Commands.Run(db.Exe("pg_restore"), [.. await Connection(db), "-w", "--no-owner", "--no-privileges", "--single-transaction", "-d", target, file]);
        return target;
    }
    public static async Task<string> Dump(Database db, string name)
    {
        if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]+\z")) throw new IOException("Unsupported database name.");
        var dir = Path.Combine(Inventory.Home, "Backups", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, name + ".dump");
        await Commands.Run(db.Exe("pg_dump"), [.. await Connection(db), "-w", "-Fc", "-d", name, "-f", file + ".partial"]);
        await Commands.Run(db.Exe("pg_restore"), "--list", file + ".partial");
        File.Move(file + ".partial", file); return dir;
    }
}
