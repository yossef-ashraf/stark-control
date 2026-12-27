#if DEBUG
using System.Net.Security;
using System.Net.Sockets;
using System.Net.Http;
namespace Stark;
static class EnvironmentChecks
{
    public static async Task<string> Run(Proxy proxy, Project a, string path, Func<Project, Task> wait, Func<string, Task<string>> fetch)
    {
        var report = "TLS / config backup + validation";
        var root = Path.Combine(Path.GetTempPath(), "Stark settings " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var config = Path.Combine(root, "test.json");
        try
        {
            File.WriteAllText(config, "{}");
            try { TextConfig.Save(root, config, "{}", "{"); throw new IOException("Invalid JSON saved"); } catch (System.Text.Json.JsonException) { }
            var backup = TextConfig.Save(root, config, "{}", "[1]");
            if (File.ReadAllText(backup) != "{}" || File.ReadAllText(config) != "[1]") throw new IOException("Backup verification failed");
            File.Delete(backup); Directory.Delete(Path.GetDirectoryName(backup)!);
        }
        finally { File.Delete(config); Directory.Delete(root); }
        var listeners = await Listener.Read();
        if (!listeners.Any(r => r.Port == 18891 && r.Pid == Environment.ProcessId)) throw new IOException("Listener owner");
        foreach (var db in Inventory.Databases().Where(d => d.ValidPostgres && listeners.Any(r => Postgres.Matches(d, r)))) report += " / PostgreSQL verified :" + db.Port;
        await proxy.EnableTls(18443, [a]);
        using var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectCallback = async (ctx, ct) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try { await socket.ConnectAsync(System.Net.IPAddress.Loopback, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
                catch { socket.Dispose(); throw; }
            }
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, cert, _, errors) => errors == SslPolicyErrors.RemoteCertificateChainErrors && cert?.GetCertHashString() == proxy.Certificate!.GetCertHashString();
        using var http = new HttpClient(handler);
        if (await http.GetStringAsync("https://first.test:18443/") != "Stark fixture " + a.Port) throw new IOException("TLS route");
        try { await http.GetAsync("https://other.test:18443/"); throw new IOException("Unknown SNI accepted"); } catch (HttpRequestException) { }
        await proxy.DisableTls();
        if (File.Exists(LocalMail.Binary))
        {
            using var mail = new LocalMail();
            await mail.Start(); await mail.Test();
            report += " / Mailpit SMTP + inbox";
        }
        if (Inventory.Scan().Any(t => t.Name == "PHP"))
        {
            var php = Project.Read(Path.Combine(path, "php"));
            php.Run = new Runner(php);
            try
            {
                php.Run.Start([a, php]); proxy.Register(php); await wait(php);
                var reply = await fetch(php.Domain);
                if (!reply.StartsWith("200 Stark PHP ")) throw new IOException("PHP route " + reply[..Math.Min(reply.Length, 30)]);
                report += " / " + reply;
            }
            finally { proxy.Remove(php); await php.Run.StopAsync(); }
        }
        if (Inventory.Scan().Any(t => t.Name == "Nginx" && t.Source == "Herd"))
        {
            var site = Project.Read(Path.Combine(path, "static"));
            site.RuntimePath = Inventory.Scan().First(t => t.Name == "Nginx" && t.Source == "Herd").Path;
            site.Run = new Runner(site);
            try
            {
                site.Run.Start([a, site]); proxy.Register(site); await wait(site);
                var reply = await fetch(site.Domain);
                if (!reply.StartsWith("200 Stark static")) throw new IOException("Static route " + reply[..Math.Min(reply.Length, 40)]);
                using var probe = new HttpClient(new HttpClientHandler { UseProxy = false });
                foreach (var route in new[] { "/private.txt", "/.private.html", "/internal.php" })
                {
                    using var response = await probe.GetAsync("http://127.0.0.1:" + site.Port + route);
                    if (response.IsSuccessStatusCode) throw new IOException("Private asset exposed");
                }
                report += " / Nginx static + blocked private files";
            }
            finally { proxy.Remove(site); await site.Run.StopAsync(); }
        }
        if (Environment.GetEnvironmentVariable("STARK_CHECK_PG") == "1")
        {
            var engine = Inventory.Databases().First(d => d.ValidPostgres);
            await CheckCluster(engine);
            report += " / isolated PostgreSQL start + select + dump + restore + restart + stop";
        }
        return report;
    }
    static async Task CheckCluster(Database engine)
    {
        var id = "test-" + Guid.NewGuid().ToString("N");
        var dir = Path.Combine(Inventory.Home, "Clusters", id);
        Directory.CreateDirectory(dir);
        var db = engine with { Name = id, DBPath = Path.Combine(dir, "data"), Port = Enumerable.Range(25432, 50).First(p => !Inventory.PortBusy(p)) };
        var pg = new Postgres();
        var pw = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(28));
        var secret = Path.Combine(dir, "init.tmp");
        var previous = Environment.GetEnvironmentVariable("PGPASSWORD");
        try
        {
            File.WriteAllText(secret, pw);
            await Commands.Run(db.Exe("initdb"), "-D", db.DBPath, "-U", "postgres", "--auth=scram-sha-256", "--pwfile=" + secret, "--encoding=UTF8", "--locale=C");
            File.Delete(secret);
            await pg.Start(db);
            Environment.SetEnvironmentVariable("PGPASSWORD", pw);
            async Task<string> Sql(string name, string statement) => await Commands.Run(db.Exe("psql"), [.. await Postgres.Connection(db), "-X", "-w", "-d", name, "-Atc", statement]);
            await Sql("postgres", "create table stark_sample(id int); insert into stark_sample values(724)");
            var dump = await Postgres.Dump(db, "postgres");
            var clone = await Postgres.Restore(db, Path.Combine(dump, "postgres.dump"));
            await pg.Stop(db);
            Environment.SetEnvironmentVariable("PGPASSWORD", previous);
            await pg.Start(db);
            Environment.SetEnvironmentVariable("PGPASSWORD", pw);
            if (await Sql(clone, "select id from stark_sample") != "724") throw new IOException("Restore mismatch");
            await pg.Stop(db);
            File.Delete(Path.Combine(dump, "postgres.dump")); Directory.Delete(dump);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PGPASSWORD", previous);
            File.Delete(secret);
            var row = (await Listener.Read()).FirstOrDefault(r => r.Port == db.Port);
            if (row != null && pg.Owned(db, row)) await pg.Stop(db);
            if (!File.Exists(Path.Combine(db.DBPath, "postmaster.pid")) && Inventory.Inside(dir, Path.Combine(Inventory.Home, "Clusters")) && Path.GetFileName(dir) == id) Directory.Delete(dir, true);
        }
    }
}
#endif
