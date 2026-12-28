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
            await Task.WhenAll(p.WaitForExitAsync(), output, error).WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (TimeoutException) { if (!p.HasExited) p.Kill(); throw; }
        if (p.ExitCode != 0)
        {
            var err = (await error).Trim();
            throw new IOException(Path.GetFileName(exe) + " returned " + p.ExitCode + (err == "" ? ". Check connectivity, credentials and permissions." : ": " + err[..Math.Min(260, err.Length)]));
        }
        return (await output).Trim();
    }
    public static void OpenTablePlus(Database db)
    {
        var tp = Inventory.TablePlusPath();
        if (tp != null)
        {
            Process.Start(new ProcessStartInfo(tp) { UseShellExecute = false, ArgumentList = { db.ConnectionUri } });
            return;
        }
        Process.Start(new ProcessStartInfo(db.ConnectionUri) { UseShellExecute = true });
    }
    public static void OpenDatabaseCli(Database db)
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        string line = db.Type switch
        {
            "postgresql" => $"\"{db.Exe("psql")}\" -h 127.0.0.1 -p {db.Port} -U postgres -X -d postgres",
            "mysql" => $"\"{db.FindExe("mysql")}\" -h 127.0.0.1 -P {db.Port} -u root",
            "redis" => $"\"{db.FindExe("redis-cli")}\" -h 127.0.0.1 -p {db.Port}",
            _ => throw new IOException("No CLI available for " + db.Type)
        };
        Process.Start(new ProcessStartInfo(cmd, $"/K \"{line}\"") { UseShellExecute = true, WorkingDirectory = db.DBPath });
    }
    public static async Task<(string IniPath, string Extensions)> InspectPhp(string phpExe)
    {
        var iniOut = await Run(phpExe, "--ini");
        var loaded = Regex.Match(iniOut, @"Loaded Configuration File:\s*(.+)").Groups[1].Value.Trim();
        if (loaded.Equals("(none)", StringComparison.OrdinalIgnoreCase)) loaded = "";
        var mods = await Run(phpExe, "-m");
        return (loaded, mods);
    }
}

class Postgres
{
    readonly Dictionary<string, (int Pid, DateTime Started)> managed = new(StringComparer.OrdinalIgnoreCase);

    public static bool Matches(Database db, Listener? row)
    {
        if (row == null || !db.ValidPostgres || row.Port != db.Port || row.Network != "TCP") return false;
        bool exeMatch = db.Exe("postgres").Equals(row.Image, StringComparison.OrdinalIgnoreCase) || (row.Image == "" && row.Owner.Equals("postgres", StringComparison.OrdinalIgnoreCase));
        if (!exeMatch) return false;
        string pid = Path.Combine(db.DBPath, "postmaster.pid");
        if (!File.Exists(pid)) return false;
        var lines = File.ReadLines(pid).Take(4).ToArray();
        return lines.Length == 4 && lines[0] == row.Pid.ToString() && Path.GetFullPath(lines[1]).Equals(Path.GetFullPath(db.DBPath), StringComparison.OrdinalIgnoreCase) && lines[3] == db.Port.ToString();
    }
    public static bool MatchesEngine(Database db, Listener? row)
    {
        if (row == null || row.Port != db.Port || row.Network != "TCP") return false;
        if (db.ValidPostgres) return Matches(db, row);
        if (db.ValidMysql)
        {
            if (db.FindExe("mysqld").Equals(row.Image, StringComparison.OrdinalIgnoreCase)) return true;
            var pidFile = Path.Combine(db.DBPath, "mysql.pid");
            return row.Owner.Equals("mysqld", StringComparison.OrdinalIgnoreCase) && File.Exists(pidFile) && File.ReadAllText(pidFile).Trim() == row.Pid.ToString();
        }
        if (db.ValidRedis)
        {
            if (db.FindExe("redis-server").Equals(row.Image, StringComparison.OrdinalIgnoreCase)) return true;
            var pidFile = Path.Combine(db.DBPath, "redis.pid");
            return row.Owner.Equals("redis-server", StringComparison.OrdinalIgnoreCase) && (!File.Exists(pidFile) || File.ReadAllText(pidFile).Trim() == row.Pid.ToString());
        }
        return false;
    }
    public bool Owned(Database db, Listener row)
    {
        if (!managed.TryGetValue(db.DBPath, out var saved) || saved.Pid != row.Pid) return false;
        try { using var p = Process.GetProcessById(row.Pid); return p.StartTime == saved.Started && MatchesEngine(db, row); }
        catch { return false; }
    }
    static void Guard(Database db)
    {
        if (!db.Supported || Process.GetProcessesByName("DBngin").Length > 0) throw new IOException("Close DBngin first before starting or stopping this database.");
    }
    static string LastMysqlError(Database db)
    {
        try
        {
            var err = Path.Combine(db.DBPath, "mysqld.local.err");
            if (!File.Exists(err)) return "";
            var lines = File.ReadLines(err).Reverse().Take(15).Reverse().Where(l => l.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)).TakeLast(2);
            var text = string.Join(" | ", lines);
            return text == "" ? "" : "\n" + text;
        }
        catch { return ""; }
    }
    public async Task Start(Database db)
    {
        Guard(db);
        if (Inventory.PortBusy(db.Port)) throw new IOException("Port " + db.Port + " is already in use.");
        Process? spawned = null;
        try
        {
            if (db.ValidPostgres)
            {
                if (File.Exists(Path.Combine(db.DBPath, "postmaster.pid"))) throw new IOException("Stale postmaster.pid found in " + db.DBPath + ". Verify no postgres process is running before removing it.");
                var log = Path.Combine(Inventory.Home, "Logs"); Directory.CreateDirectory(log);
                await Commands.Run(db.Exe("pg_ctl"), "start", "-w", "-t", "90", "-D", db.DBPath, "-l", Path.Combine(log, "postgres-" + db.Port + ".log"), "-o", "-h 127.0.0.1 -p " + db.Port);
            }
            else if (db.ValidMysql)
            {
                var si = Commands.Info(db.FindExe("mysqld"));
                si.CreateNoWindow = true;
                if (File.Exists(db.ConfigFile)) si.ArgumentList.Add("--defaults-file=" + db.ConfigFile);
                si.ArgumentList.Add("--datadir=" + db.DBPath);
                si.ArgumentList.Add("--bind-address=127.0.0.1");
                si.ArgumentList.Add("--port=" + db.Port);
                spawned = Process.Start(si);
            }
            else if (db.ValidRedis)
            {
                var si = Commands.Info(db.FindExe("redis-server"));
                si.CreateNoWindow = true;
                si.WorkingDirectory = db.DBPath;
                if (File.Exists(db.ConfigFile)) si.ArgumentList.Add(db.ConfigFile);
                si.ArgumentList.Add("--bind"); si.ArgumentList.Add("127.0.0.1");
                si.ArgumentList.Add("--port"); si.ArgumentList.Add(db.Port.ToString());
                si.ArgumentList.Add("--dir"); si.ArgumentList.Add(db.DBPath);
                spawned = Process.Start(si);
            }

            // Large MySQL InnoDB data directories can take 45-70s to initialize on cold start.
            Listener? row = null;
            int maxChecks = db.ValidMysql ? 190 : 60;
            for (int i = 0; i < maxChecks; i++)
            {
                if (spawned is { HasExited: true })
                {
                    var detail = db.ValidMysql ? LastMysqlError(db) : "";
                    throw new IOException($"{db.Type} exited immediately with code {spawned.ExitCode}.{detail}");
                }
                row = (await Listener.Read()).FirstOrDefault(r => MatchesEngine(db, r));
                if (row != null) break;
                await Task.Delay(500);
            }
            if (row == null)
                throw new IOException($"Timed out waiting for {db.Type} on port {db.Port}.{(db.ValidMysql ? LastMysqlError(db) : "")}");
            using var p = Process.GetProcessById(row.Pid);
            managed[db.DBPath] = (row.Pid, p.StartTime);
        }
        finally { spawned?.Dispose(); }
    }
    public async Task Stop(Database db, bool allowVerifiedExternal = false)
    {
        Guard(db);
        var row = (await Listener.Read()).FirstOrDefault(r => MatchesEngine(db, r));
        if (row == null) return;
        if (!allowVerifiedExternal && !Owned(db, row)) throw new IOException("Not started by this session.");
        if (db.ValidPostgres)
        {
            await Commands.Run(db.Exe("pg_ctl"), "stop", "-w", "-t", "60", "-D", db.DBPath, "-m", "fast");
        }
        else if (db.ValidMysql)
        {
            await Commands.Run(db.FindExe("mysqladmin"), "-h", "127.0.0.1", "-P", db.Port.ToString(), "-u", "root", "shutdown");
        }
        else if (db.ValidRedis)
        {
            await Commands.Run(db.FindExe("redis-cli"), "-h", "127.0.0.1", "-p", db.Port.ToString(), "shutdown");
        }
        for (int i = 0; i < 120 && Inventory.PortBusy(db.Port); i++) await Task.Delay(250);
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
