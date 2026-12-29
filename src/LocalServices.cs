namespace Stark;

record Listener(string Network, string Address, int Port, int Pid, string Owner, string Image)
{
    public static async Task<List<Listener>> Read(int? onlyPort = null)
    {
        var data = await Commands.Run(Path.Combine(Environment.SystemDirectory, "netstat.exe"), "-ano");
        var result = new List<Listener>();
        foreach (var line in data.Split('\n'))
        {
            var fields = Regex.Split(line.Trim(), @"\s+");
            if (fields.Length < 4 || fields[0] is not ("TCP" or "UDP") || (fields[0] == "TCP" && !fields[2].EndsWith(":0"))) continue;
            if (!int.TryParse(fields[1].Split(':').Last(), out var port) || !int.TryParse(fields[^1], out var pid)) continue;
            if (onlyPort.HasValue && onlyPort.Value != port) continue;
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
    internal static TimeSpan Limit(string exe) => Path.GetFileNameWithoutExtension(exe).ToLowerInvariant() switch
    {
        "pg_ctl" => TimeSpan.FromSeconds(105),
        "pg_dump" or "pg_restore" => TimeSpan.FromMinutes(int.TryParse(Environment.GetEnvironmentVariable("STARK_BACKUP_MINUTES"), out var n) && n is >= 1 and <= 1440 ? n : 30),
        _ => TimeSpan.FromMinutes(1)
    };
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
            await Task.WhenAll(p.WaitForExitAsync(), output, error).WaitAsync(Limit(exe));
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
    internal sealed record Instance(Database Source, int Pid, DateTime Started)
    {
        public bool MatchesIdentity(Database db, Listener row, DateTime started) =>
            Source.Type == db.Type && Source.Port == db.Port &&
            Source.DBPath.Equals(db.DBPath, StringComparison.OrdinalIgnoreCase) &&
            Source.BinPath.Equals(db.BinPath, StringComparison.OrdinalIgnoreCase) &&
            row.Network == "TCP" && row.Port == db.Port && row.Address == db.Address &&
            row.Pid == Pid && Started == started;
    }

    internal static Listener? Endpoint(Database db, IEnumerable<Listener> rows)
    {
        var hits = rows.Where(r => r.Network == "TCP" && r.Port == db.Port &&
            (r.Address == db.Address || r.Address == "0.0.0.0:" + db.Port)).Take(2).ToArray();
        return hits.Length == 1 && hits[0].Address == db.Address ? hits[0] : null;
    }

    readonly Dictionary<string, Instance> managed = new(StringComparer.OrdinalIgnoreCase);

    public static bool Matches(Database db, Listener? row)
    {
        if (row == null || !db.ValidPostgres || row.Port != db.Port || row.Network != "TCP" || row.Address != db.Address) return false;
        bool exeMatch = db.Exe("postgres").Equals(row.Image, StringComparison.OrdinalIgnoreCase) || (row.Image == "" && row.Owner.Equals("postgres", StringComparison.OrdinalIgnoreCase));
        if (!exeMatch) return false;
        string pid = Path.Combine(db.DBPath, "postmaster.pid");
        if (!File.Exists(pid)) return false;
        var lines = File.ReadLines(pid).Take(4).ToArray();
        return lines.Length == 4 && lines[0] == row.Pid.ToString() && Path.GetFullPath(lines[1]).Equals(Path.GetFullPath(db.DBPath), StringComparison.OrdinalIgnoreCase) && lines[3] == db.Port.ToString();
    }
    public static bool MatchesEngine(Database db, Listener? row)
    {
        if (row == null || row.Port != db.Port || row.Network != "TCP" || row.Address != db.Address) return false;
        if (db.ValidPostgres) return Matches(db, row);
        if (db.ValidMysql)
        {
            if (!db.FindExe("mysqld").Equals(row.Image, StringComparison.OrdinalIgnoreCase)) return false;
            var pidFile = Path.Combine(db.DBPath, "mysql.pid");
            return !File.Exists(pidFile) || File.ReadAllText(pidFile).Trim() == row.Pid.ToString();
        }
        if (db.ValidRedis)
        {
            if (!db.FindExe("redis-server").Equals(row.Image, StringComparison.OrdinalIgnoreCase)) return false;
            var pidFile = Path.Combine(db.DBPath, "redis.pid");
            return row.Owner.Equals("redis-server", StringComparison.OrdinalIgnoreCase) && (!File.Exists(pidFile) || File.ReadAllText(pidFile).Trim() == row.Pid.ToString());
        }
        return false;
    }
    public bool Owned(Database db, Listener row)
    {
        if (Starting(db) && uncertain.TryGetValue(db.DBPath, out var candidate) && candidate.MatchesIdentity(db, row, candidate.Started) && MatchesEngine(db,row))
        {
            managed[db.DBPath] = candidate;
            uncertain.Remove(db.DBPath);
        }
        if (!managed.TryGetValue(db.DBPath, out var saved) || saved.Pid != row.Pid) return false;
        try { using var p = Process.GetProcessById(row.Pid); return saved.MatchesIdentity(db, row, p.StartTime) && MatchesEngine(db, row); }
        catch { return false; }
    }
    static void Guard(Database db)
    {
        if (!db.Supported || Process.GetProcessesByName("DBngin").Length > 0) throw new IOException("Close DBngin first before starting or stopping this database.");
    }
    internal static string[] Tail(string file)
    {
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        input.Seek(Math.Max(0, input.Length - 65536), SeekOrigin.Begin);
        using var reader = new StreamReader(input);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(15).ToArray();
    }
    static string LastMysqlError(Database db)
    {
        try
        {
            var err = Path.Combine(db.DBPath, "mysqld.local.err");
            if (!File.Exists(err)) return "";
            var lines = Tail(err).Where(l => l.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)).TakeLast(2);
            var text = string.Join(" | ", lines);
            return text == "" ? "" : "\n" + text;
        }
        catch { return ""; }
    }
    internal static async Task<string> Batch(IEnumerable<Database> targets, Func<Database,Task> action)
    {
        var results = new List<string>();
        foreach (var db in targets)
        {
            try { await action(db); results.Add(db.Name + " · OK"); }
            catch (Exception ex) { results.Add(db.Name + " · Failed · " + ex.Message); }
        }
        return string.Join(Environment.NewLine, results);
    }

    internal static async Task Restart(bool confirmed, Func<Task> stop, Func<Task> start)
    {
        if (!confirmed) return;
        await stop();
        try { await start(); }
        catch (Exception ex) { throw new IOException("Stopped. Restart failed: " + ex.Message, ex); }
    }

    internal static void CheckExit(Listener previous, IEnumerable<Listener> current)
    {
        var same = current.Where(r => r.Port == previous.Port && r.Network == "TCP").ToList();
        if (same.Any(r => r.Pid == previous.Pid)) throw new IOException("Database still listening. Retry stop.");
        if (same.Count != 0) throw new IOException("Port was taken by another process. Refresh before retrying.");
    }

    internal static void VerifyStart(int pid, DateTime started, Listener row, DateTime actual)
    {
        if (pid != row.Pid || started != actual) throw new IOException("Database process changed during startup.");
    }

    readonly Dictionary<string, Instance> uncertain = new(StringComparer.OrdinalIgnoreCase);
    internal void Pending(Database db, int pid, DateTime started) => uncertain[db.DBPath] = new(db, pid, started);
    internal bool Starting(Database db)
    {
        if (!uncertain.TryGetValue(db.DBPath, out var pending)) return false;
        try
        {
            using var proc = Process.GetProcessById(pending.Pid);
            if (!proc.HasExited && proc.StartTime == pending.Started) return true;
        }
        catch (ArgumentException) { }
        uncertain.Remove(db.DBPath);
        return false;
    }
    public async Task Start(Database db)
    {
        Guard(db);
        if (Starting(db)) throw new IOException("Previous launch still pending. Refresh services before retrying.");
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
            var deadline = TimeSpan.FromSeconds(db.ValidMysql ? 95 : 30);
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < deadline)
            {
                if (spawned is { HasExited: true })
                {
                    var detail = db.ValidMysql ? LastMysqlError(db) : "";
                    throw new IOException($"{db.Type} exited immediately with code {spawned.ExitCode}.{detail}");
                }
                row = Endpoint(db, await Listener.Read(db.Port));
                if (!MatchesEngine(db, row)) row = null;
                if (row != null) {
                    if (spawned != null && (spawned.HasExited || spawned.Id != row.Pid)) throw new IOException("Unexpected database listener.");
                    break;
                }
                await Task.Delay(500);
            }
            if (row == null)
                throw new IOException($"Timed out waiting for {db.Type} on port {db.Port}.{(db.ValidMysql ? LastMysqlError(db) : "")}");
            using var p = Process.GetProcessById(row.Pid);
            var started = p.StartTime;
            if (spawned != null)
            {
                if (spawned.HasExited) throw new IOException("Database exited.");
                VerifyStart(spawned.Id, spawned.StartTime, row, started);
            }
            managed[db.DBPath] = new(db, row.Pid, started);
        }
        catch (Exception ex) when (spawned is { HasExited: false })
        {
            Pending(db, spawned.Id, spawned.StartTime);
            throw new IOException("Startup unresolved. Refresh to reconcile this process. Database services persist on exit. " + ex.Message, ex);
        }
        finally { spawned?.Dispose(); }
    }
    public async Task Stop(Database db, bool allowVerifiedExternal = false)
    {
        Guard(db);
        var row = Endpoint(db, await Listener.Read(db.Port));
        if (row == null) {
            if (Inventory.PortBusy(db.Port)) throw new IOException("Cannot verify the database listener.");
            return;
        }
        if (Endpoint(db, await Listener.Read(db.Port)) != row) throw new IOException("Database listener changed. Refresh and retry.");
        if (!Owned(db, row) && !(allowVerifiedExternal && db.ValidPostgres && Matches(db,row)))
            throw new IOException("External database. Stop it in its original manager to avoid stopping another instance.");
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
        CheckExit(row, await Listener.Read(db.Port));
        managed.Remove(db.DBPath);
    }
    public static async Task<string[]> Connection(Database db)
    {
        if (!Matches(db, Endpoint(db, await Listener.Read(db.Port)))) throw new IOException("Cannot verify the loopback PostgreSQL instance.");
        return ["-h", "127.0.0.1", "-p", db.Port.ToString(), "-U", "postgres"];
    }
    public static async Task<string> List(Database db) => await Commands.Run(db.Exe("psql"), [.. await Connection(db), "-X", "-w", "-d", "postgres", "-Atc", "SELECT datname FROM pg_database WHERE datallowconn AND NOT datistemplate ORDER BY 1"]);
    internal static async Task Stage(string description, Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception ex) { throw new IOException(description + " · " + ex.Message, ex); }
    }
    public static async Task<string> Restore(Database db, string file)
    {
        if (!Inventory.Inside(file, Path.Combine(Inventory.Home, "Backups")) || !file.EndsWith(".dump", StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a local Stark dump.");
        await Commands.Run(db.Exe("pg_restore"), "--list", file);
        var target = "stark_restore_" + Guid.NewGuid().ToString("N")[..12];
        await Commands.Run(db.Exe("createdb"), [.. await Connection(db), "-w", "-T", "template0", target]);
        await Stage($"Restore failed. Review newly created database {target}", async () =>
            await Commands.Run(db.Exe("pg_restore"), [.. await Connection(db), "-w", "--no-owner", "--no-privileges", "--single-transaction", "-d", target, file]));
        return target;
    }
    public static async Task<string> Dump(Database db, string name)
    {
        if (!Regex.IsMatch(name, @"\A[\p{L}\p{M}\p{N}_ -]+\z")) throw new IOException("Unsupported database name.");
        var dir = Path.Combine(Inventory.Home, "Backups", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, name == "postgres" ? "postgres.dump" : "backup.dump");
        await Stage($"Backup incomplete. Check {dir} for partial files", async () => {
        await Commands.Run(db.Exe("pg_dump"), [.. await Connection(db), "-w", "-Fc", "-d", name, "-f", file + ".partial"]);
        await Commands.Run(db.Exe("pg_restore"), "--list", file + ".partial");
        File.Move(file + ".partial", file);
        });
        return dir;
    }
}
