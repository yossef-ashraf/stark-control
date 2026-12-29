#if DEBUG
using System.Net.Security;
using System.Net.Sockets;
using System.Net.Http;
namespace Stark;
static class EnvironmentChecks
{
    static bool AcceptTls(bool trusted, SslPolicyErrors errors, string? actual, string expected) =>
        actual == expected && (errors == SslPolicyErrors.None || (!trusted && errors == SslPolicyErrors.RemoteCertificateChainErrors));

    static void CheckRecovery()
    {
        if (!AcceptTls(true, SslPolicyErrors.None,"a","a") || !AcceptTls(false, SslPolicyErrors.RemoteCertificateChainErrors,"a","a") ||
            AcceptTls(true, SslPolicyErrors.RemoteCertificateChainErrors,"a","a") || AcceptTls(false, SslPolicyErrors.RemoteCertificateNameMismatch,"a","a") ||
            AcceptTls(true, SslPolicyErrors.None,"b","a")) throw new IOException("TLS validation");
        var dir = Directory.CreateTempSubdirectory("stark-recovery-");
        var legacy = dir.CreateSubdirectory("StarkDev");
        var current = dir.CreateSubdirectory("StarkControl");
        try
        {
            var file = Path.Combine(current.FullName,"projects.json");
            var p = new Project { Name="demo", Domain="demo.test", Folder=current.FullName };
            foreach (var compose in new[]{"docker-compose.yml","docker-compose.yaml","compose.yml","compose.yaml"})
            {
                var candidate = Path.Combine(current.FullName,compose);
                File.WriteAllText(candidate,"services: {}");
                if (Desktop.ComposeFile(current.FullName) != candidate) throw new IOException("Compose selection");
            }
            if (!Desktop.ValidImage("redis@sha256:" + new string('a',64)) || Desktop.ValidImage("redis@sha256:abc")) throw new IOException("Digest validation");
            var app = new Project { Manager="pnpm", Script="start" };
            if (!ComposeTemplates.BuildDockerFiles("Node.js","express","sample",0,false,false,false,false,false,app).Dockerfile.Contains("pnpm run start")) throw new IOException("pnpm start");
            var node = Path.Combine(current.FullName, "node.exe");
            File.WriteAllText(node, "");
            Desktop.ApplyCreatedRuntime(p, node);
            if (p.NodeFolder != current.FullName) throw new IOException("Selected Node lost");
            Desktop.ApplyCreatedRuntime(p, "System PATH");
            if (p.NodeFolder != "") throw new IOException("System PATH ignored");
            var venv = current.CreateSubdirectory(".venv").CreateSubdirectory("Scripts");
            var python = Path.Combine(venv.FullName,"python.exe");
            File.WriteAllText(python,"");
            var django = new Project { Folder = current.FullName, Framework = "Django" };
            Desktop.ApplyCreatedRuntime(django, node);
            if (django.RuntimePath != python) throw new IOException("Lost venv");
            File.Delete(python); venv.Delete(); venv.Parent!.Delete();
            var runner = new Runner(p);
            for (int n=0;n<600;n++) runner.Write(new string('z',120));
            var first = runner.Log;
            for (int n=0;n<20;n++) if (!ReferenceEquals(first,runner.Log)) throw new IOException("Log rebuilt");
            runner.Write("changed");
            if (runner.Log == first) throw new IOException("Stale log");
            if (Inventory.Folders("").Length != 0 || Inventory.VersionKey("3.12").CompareTo(Inventory.VersionKey("3.9")) <= 0) throw new IOException("Discovery regression");
            var catalog = new Catalog(file);
            var php = Path.Combine(current.FullName,"php.exe");
            File.WriteAllText(php,"");
            p.Framework = "PHP"; p.RuntimePath = php;
            catalog.Items.Add(p);
            try { catalog.Assign(p, new Tool("Node.js","unused","","")); throw new Exception("Incompatible assignment"); } catch (IOException) { }
            Directory.CreateDirectory(file + ".new");
            try { catalog.Assign(p, new Tool("PHP",php,"","")); throw new Exception("Write succeeded"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            finally { Directory.Delete(file + ".new"); }
            if (catalog.Items.Single() != p) throw new IOException("Project rollback failed");
            p.MemoryMb = 0;
            try { p.Check(); throw new Exception("Invalid memory"); } catch (IOException) { }
            p.MemoryMb = -1;
            p.Check();
            File.WriteAllText(file + ".bak", System.Text.Json.JsonSerializer.Serialize(new[]{p}));
            File.WriteAllText(file,"{");
            if (Inventory.ChooseHome(dir.FullName) != current.FullName) throw new IOException("Legacy override");
            var prefs = Path.Combine(current.FullName, "prefs.json");
            var web = AppSettings.Read(prefs);
            web.SetDefault("Nginx", file);
            if (AppSettings.Read(prefs).GetDefault("Static") != file) throw new IOException("Static default");
            web.SetDefault("Nginx", "");
            if (AppSettings.Read(prefs).DefaultRuntimes.ContainsKey("Static")) throw new IOException("Static clear");
            var settings = AppSettings.Read(file);
            if (settings.ReadError == null) throw new IOException("Bad settings");
            try { settings.SetDefault("PHP","fixture"); throw new Exception("Silent settings replacement"); } catch (IOException) { }
            if (settings.DefaultRuntimes.Count != 0) throw new IOException("Missing rollback");
            if (Catalog.Open(file, count => count == 1).Items.Single().Name != p.Name || !current.GetFiles("*.damaged").Any()) throw new IOException("Catalog recovery");
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new[]{p,p}));
            try { _ = new Catalog(file); throw new Exception("Duplicate catalog"); } catch (System.Text.Json.JsonException) { }
            foreach (var name in new[]{".gitignore",".htaccess",".editorconfig"})
            {
                var f = Path.Combine(current.FullName,name);
                File.WriteAllText(f,"example");
                TextConfig.Validate(current.FullName, f);
                foreach (var invalid in new[]{"token","a\\0b".Replace("\\0","\0"),new string('z',524289)})
                {
                    try { TextConfig.Save(current.FullName,f,"example",invalid); throw new Exception("Unreadable content saved"); } catch (IOException) { }
                }
            }
        }
        finally { foreach (var file in current.GetFiles()) file.Delete(); current.Delete(); legacy.Delete(); dir.Delete(); }
    }

    static void CheckScripts()
    {
        var root = Directory.CreateTempSubdirectory("stark-scripts-");
        var file = Path.Combine(root.FullName, "package.json");
        try
        {
            foreach (var name in new[]{"preview","dev:platform","dev"})
            {
                File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(new {name="fixture", scripts=new Dictionary<string,string>{{name,"cross-env DEBUG=1 vite"}}, dependencies=new{react="*",vite="*"}}));
                var item = Project.Read(root.FullName);
                if (item.Script != name) throw new IOException("Script not selected");
                item.ForceVite = true;
                if (!item.UsesVite(name)) throw new IOException("Wrapped vite");
                try { LaunchPicker.CheckTools(Service.Plan(item)[0],item); throw new InvalidOperationException("Missing Vite allowed"); }
                catch (Exception ex) when (ex.Message.Contains("Install dependencies") || ex.Message.Contains("Cannot find")) { }
                item.StartupSeconds = 777;
                if (new Runner(item).StartLimit != 777) throw new IOException("Startup limit");
            }
            var api = new Project { Framework="@nestjs/core", Folder=root.FullName, Port=0 };
            var service = new Service(api, "dev", "API");
            var env = Path.Combine(root.FullName, ".env");
            try
            {
                File.WriteAllText(env, "PORT=4444");
                using var free = new TcpListener(System.Net.IPAddress.Loopback, 0);
                free.Start();
                api.Port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
                free.Stop();
                Service.Reserve([service],api,[api]);
                if (service.Port != api.PreferredPort) throw new IOException("Preferred Nest port lost");
            }
            finally { File.Delete(env); }
        }
        finally { File.Delete(file); root.Delete(); }
    }

    static void CheckHosts()
    {
        var file = Path.GetTempFileName();
        try
        {
            var keep = "# manual\r\n127.0.0.1 manual.test\r\n";
            var original = keep + "127.0.0.1 stale.test # Stark Dev\r\n";
            foreach (var encoding in new System.Text.Encoding[] { new System.Text.UTF8Encoding(false), System.Text.Encoding.UTF8, System.Text.Encoding.Unicode })
            {
                File.WriteAllText(file, original, encoding);
                var plan = LocalCa.PlanHosts(File.ReadAllBytes(file), []);
                File.AppendAllText(file, "# changed", encoding);
                try { LocalCa.ApplyHosts(file, plan); throw new Exception("Lost concurrent hosts edit"); } catch (IOException) { }
                File.WriteAllText(file, original, encoding);
                LocalCa.ApplyHosts(file, plan);
                if (File.ReadAllText(file, encoding) != keep) throw new IOException("Hosts cleanup");
            }
            try { LocalCa.PlanHosts("192.0.2.1 sample.test"u8.ToArray(), ["sample.test"]); throw new Exception("Missed conflict"); } catch (IOException) { }
        }
        finally { File.Delete(file); }
    }
    static void CheckKeyMigration()
    {
        var root = Directory.CreateTempSubdirectory("stark-key-test-");
        var legacy = Path.Combine(root.FullName, "sample.pfx");
        var target = Path.Combine(root.FullName, "sample.dpapi");
        var cer = Path.Combine(root.FullName, "sample.cer");
        try
        {
            using var key = System.Security.Cryptography.RSA.Create(2048);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Fixture", key,
                System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var sample = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(10));
            try
            {
                LocalCa.SaveAuthority(sample, target, cer, _ => throw new OperationCanceledException());
                throw new IOException("Unexpected trust success");
            }
            catch (OperationCanceledException) { }
            if (File.Exists(target) || File.Exists(cer)) throw new IOException("CA cancellation failed");
            LocalCa.SaveAuthority(sample, target, cer, pub => {
                if (pub.HasPrivateKey || pub.Thumbprint != sample.Thumbprint) throw new IOException("Invalid CA registration");
            });
            if (!new FileInfo(target).GetAccessControl().AreAccessRulesProtected) throw new IOException("CA ACL inherited");
            File.Delete(target);
            File.WriteAllBytes(legacy, sample.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx));
            File.WriteAllBytes(cer, sample.RawData);
            LocalCa.ProtectFile(legacy, target, cer);
            if (File.Exists(legacy) || !File.Exists(target)) throw new IOException("CA migration failed");
        }
        finally { File.Delete(legacy); File.Delete(target); File.Delete(cer); root.Delete(); }
    }

    static async Task CheckDatabaseActions()
    {
        var row = new Listener("TCP", "127.0.0.1:3306", 3306, 12, "mysql", "mysql.exe");
        static void Reject(Action op)
        {
            try { op(); } catch (IOException) { return; }
            throw new Exception("Expected identity failure");
        }
        var stamp = DateTime.UnixEpoch;
        Postgres.VerifyStart(12, stamp, row, stamp);
        Reject(() => Postgres.VerifyStart(11, stamp, row, stamp));
        Reject(() => Postgres.VerifyStart(12, stamp, row, stamp.AddSeconds(1)));
        Postgres.CheckExit(row, []);
        Reject(() => Postgres.CheckExit(row, [row]));
        Reject(() => Postgres.CheckExit(row, [row with { Pid = 13 }]));
        if (Commands.Limit("pg_ctl.exe").TotalSeconds <= 90) throw new IOException("pg_ctl timeout");
        var calls = 0;
        Task Action() { calls++; return Task.CompletedTask; }
        await Postgres.Restart(false, Action, Action);
        if (calls != 0) throw new IOException("Restart ignored cancellation");
        await Postgres.Restart(true, Action, Action);
        if (calls != 2) throw new IOException("Restart incomplete");
        var db = new Database("A", "mysql","8",3306,"bin","data","");
        var probe = new Postgres();
        using var current = Process.GetCurrentProcess();
        probe.Pending(db, current.Id, current.StartTime);
        if (!probe.Starting(db)) throw new IOException("Duplicate launch guard");
        probe.Pending(db, current.Id, current.StartTime.AddSeconds(-1));
        if (probe.Starting(db)) throw new IOException("Stale launch");
        foreach (var stage in new[] { "partial file", "created database" })
        {
            try { await Postgres.Stage(stage, () => throw new TimeoutException()); throw new Exception("Expected stage failure"); }
            catch (IOException ex) when (ex.Message.Contains(stage) && ex.InnerException is TimeoutException) { }
        }
        var dir = Directory.CreateTempSubdirectory("stark-log-");
        var log = Path.Combine(dir.FullName,"fixture.txt");
        try
        {
            File.WriteAllText(log, new string('a', 1000000) + "\n[ERROR] fixture");
            if (Postgres.Tail(log).Last() != "[ERROR] fixture" || (db with { BinPath = dir.FullName }).Available("mysqladmin"))
                throw new IOException("Engine tool or log mismatch");
        }
        finally { File.Delete(log); dir.Delete(); }
        var result = await Postgres.Batch([db,db with {Name="B"},db with {Name="C"}],
            item => item.Name == "B" ? throw new IOException("fixture") : Action());
        if (calls != 4 || !result.Contains("B · Failed") || !result.Contains("C · OK")) throw new IOException("Batch failure");
    }

    static void CheckDatabaseIdentity()
    {
        foreach (var type in new[] { "mysql", "redis" })
        {
            var db = new Database("sample", type, "1", 4567, "bin", "data-A", "");
            var row = new Listener("TCP", db.Address, db.Port, 42, type, "shared.exe");
            var instance = new Postgres.Instance(db, row.Pid, DateTime.UnixEpoch);
            if (!instance.MatchesIdentity(db, row, instance.Started) ||
                instance.MatchesIdentity(db with { DBPath = "data-B" }, row, instance.Started) ||
                instance.MatchesIdentity(db, row, instance.Started.AddSeconds(1)) ||
                instance.MatchesIdentity(db, row with { Pid = 43 }, instance.Started))
                throw new IOException("Instance identity regression: " + type);
            var other = row with { Address = "192.0.2.1:4567" };
            var ipv6 = row with { Address = "[::1]:4567" };
            if (Postgres.Endpoint(db, [other, ipv6, row]) != row ||
                Postgres.Endpoint(db, [row, ipv6, other]) != row ||
                Postgres.Endpoint(db, [other, ipv6]) != null ||
                Postgres.Endpoint(db, [row, row with { Pid = 43 }]) != null ||
                Postgres.Endpoint(db, [row, row with { Address = "0.0.0.0:4567" }]) != null)
                throw new IOException("Ambiguous database endpoint: " + type);
        }
    }

    public static async Task<string> Run(Proxy proxy, Project a, string path, Func<Project, Task> wait, Func<string, Task<string>> fetch)
    {
        if (Environment.GetEnvironmentVariable("STARK_CHECK_IMAGES") == "1") await CheckImages();
        CheckDatabaseIdentity();
        await CheckDatabaseActions();
        var mysql = new Database("db", "mysql", "8", 3306, "bin", "data", "");
        var admin = new Listener("TCP", "127.0.0.1:8081", 8081, 123, "php", "php.exe");
        const string adminConfig = "PMA_HOST=host.docker.internal\nPMA_PORT=3306";
        if (!Desktop.LocalAdminOwned(mysql, mysql, 123, [admin]) ||
            Desktop.LocalAdminOwned(mysql, mysql, 999, [admin]) ||
            Desktop.LocalAdminOwned(mysql, mysql with { Port = 3307 }, 123, [admin]) ||
            Desktop.LocalAdminOwned(mysql, mysql, 123, [admin, admin]) ||
            !Desktop.AdminContainer(admin.Address, adminConfig, 3306) ||
            Desktop.AdminContainer(admin.Address, adminConfig, 3307) ||
            Desktop.AdminContainer("0.0.0.0:8081", adminConfig, 3306))
            throw new IOException("phpMyAdmin routing regression");
        var containerId = new string('a',64);
        if (ContainerEngine.ValidateManagedId(containerId + " managed") != containerId) throw new IOException("ID mismatch");
        try { ContainerEngine.ValidateManagedId(containerId + " external"); throw new Exception("Foreign container"); } catch (IOException) { }
        var pair = Project.Read(Path.Combine(path, "pair"));
        pair.UseRootScript = true;
        if (Service.Plan(pair).Length != 1) throw new IOException("Root override failed");
        pair.UseRootScript = false;
        pair.Port = 3333;
        pair.HttpPort = 18890; pair.HttpsPort = 18443; pair.Aliases = ["api.extra.test"];
        pair.VariableScopes["SAMPLE"] = "API";
        if (pair.Allows("SAMPLE","Web") || !pair.Allows("SAMPLE","API")) throw new IOException("Variable scope");
        var plan = Service.Plan(pair);
        var info = new ProcessStartInfo();
        info.Environment.Remove("CORS_ORIGINS");
        plan[1].Configure(info, plan, pair);
        var origins = info.Environment["CORS_ORIGINS"]!.Split(',');
        if (!origins.Contains("https://api.extra.test:18443") || origins.Any(o => !Uri.TryCreate(o, UriKind.Absolute, out _))) throw new IOException("Invalid CORS");
        info.Environment["CORS_ORIGINS"] = "custom";
        info.Environment["CONSOLE_BACKEND_URL"] = "custom";
        foreach (var item in plan) item.Configure(info, plan, pair);
        if (info.Environment["CORS_ORIGINS"] != "custom" || info.Environment["CONSOLE_BACKEND_URL"] != "custom") throw new IOException("Explicit override lost");
        var preview = Notice.Preview("token-demo\nSECRET=synthetic-value");
        if (!preview.Contains("token-demo") || preview.Contains("synthetic-value")) throw new IOException("Confirmation preview");
        CheckRecovery();
        CheckScripts();
        CheckKeyMigration();
        try { await ContainerEngine.Invoke(["version"], new System.Threading.CancellationToken(true)); throw new IOException("Docker cancellation"); }
        catch (OperationCanceledException) { }
        CheckHosts();
        if (Environment.GetEnvironmentVariable("STARK_CHECK_DOCKER") == "1") await TestDocker();
        foreach (var (provider, framework, command) in new[] { ("Java","Java Native","java Main.java"), ("PHP","PHP","-t ."), ("Python","FastAPI","uvicorn"), ("Ruby","Rails","rails server"), ("Bun","Bun","index.ts") })
        {
            var files = ComposeTemplates.BuildDockerFiles(provider, framework, "sample", 0, true, true, false, false, false);
            if (!files.Dockerfile.Contains(command) || !files.Compose.Contains("STARK_DB_PASSWORD:?")) throw new IOException("Docker template " + framework);
        }
        var keyStore = Directory.CreateTempSubdirectory("stark-compose-check-");
        try
        {
            var first = ComposeTemplates.ComposeKey("sample1", keyStore.FullName);
            var other = ComposeTemplates.ComposeKey("sample2", keyStore.FullName);
            if (first == other || first != ComposeTemplates.ComposeKey("sample1", keyStore.FullName) ||
                keyStore.GetFiles().Any(f => File.ReadAllText(f.FullName).Contains(first)))
                throw new IOException("Compose secret isolation failed");
            if (Environment.GetEnvironmentVariable("STARK_CHECK_DOCKER") == "1")
            {
                var file = Path.Combine(keyStore.FullName, "compose.yaml");
                var template = ComposeTemplates.BuildDockerFiles("PHP", "PHP", "sample", 0, true, true, true, true, true);
                File.WriteAllText(file, template.Compose);
                if (template.Compose.Contains(first)) throw new IOException("Embedded password");
                await ContainerEngine.Invoke(["compose", "-f", file, "config", "--quiet"], default, "STARK_DB_PASSWORD", first);
            }
        }
        finally { foreach (var file in keyStore.GetFiles()) file.Delete(); keyStore.Delete(); }
        var sample = Guid.NewGuid().ToString("N");
        var secured = ProjectSecrets.Seal(sample);
        if (secured.Contains(sample) || ProjectSecrets.Open(secured) != sample) throw new IOException("Environment protection failed");
        var report = (Environment.GetEnvironmentVariable("STARK_CHECK_DOCKER") == "1" ? "Docker Redis PASS / " : "Docker SKIPPED (STARK_CHECK_DOCKER disabled) / ") + "CA migration / DB identity + endpoint / TLS / DPAPI / custom drivers / config backup + validation";
        var root = Path.Combine(Path.GetTempPath(), "Stark settings " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var config = Path.Combine(root, "test.json");
        try
        {
            File.WriteAllText(config, """
            {"Providers":{"Sample":{"Exe":"sample.exe","Actions":{"Version":"sample -v"}}},
             "Adapters":{"Sample web":{"Provider":"Sample","File":"test.json","Contains":"","Run":"serve {port}","Create":"sample new {name}","Actions":{},"Files":{},"Env":{},"Port":8123,"Domain":"api.{name}.test"}}}
            """);
            var registry = Drivers.Load(config);
            if (registry.Error != null || !registry.Adapters["Sample web"].Matches(root) ||
                !registry.Adapters.ContainsKey("Laravel Go")) throw new IOException("Custom driver");
            File.WriteAllText(config, "{");
            if (Drivers.Load(config).Error == null) throw new IOException("Accepted malformed drivers");
            try { Drivers.Child(root, "../outside"); throw new Exception("Unsafe child path"); } catch (IOException) { }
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
            AllowAutoRedirect = false,
            ConnectCallback = async (ctx, ct) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try { await socket.ConnectAsync(System.Net.IPAddress.Loopback, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
                catch { socket.Dispose(); throw; }
            }
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, cert, _, errors) => AcceptTls(proxy.TrustedTls, errors, cert?.GetCertHashString(), proxy.Certificate!.GetCertHashString());
        using var http = new HttpClient(handler);
        if (await http.GetStringAsync("https://first.test:18443/") != "Stark fixture " + a.Port) throw new IOException("TLS route");
        if (await http.GetStringAsync("https://api.first.test:18443/") != "Stark fixture " + a.Port) throw new IOException("TLS alias");
        try { await http.GetAsync("https://other.test:18443/"); throw new IOException("Unknown SNI accepted"); } catch (HttpRequestException) { }
        foreach (string address in new[]{"http://first.test:18891","https://first.test:18443"})
        {
            using var redirect = await http.GetAsync(address + "/redirect");
            if ((int)redirect.StatusCode != 302 || redirect.Headers.Location?.OriginalString != "/destination" ||
                !redirect.Headers.GetValues("Set-Cookie").Any(x => x.Contains("fixture=1"))) throw new IOException("Redirect or cookie");
            foreach (var origin in new[]{address, "https://other.test"})
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, address + "/origin");
                req.Headers.Add("Origin", origin);
                using var response = await http.SendAsync(req);
                if (await response.Content.ReadAsStringAsync() != (origin == address ? "http://127.0.0.1:" + a.Port : origin))
                    throw new IOException("Origin forwarding");
            }
            using var ws = new System.Net.WebSockets.ClientWebSocket();
            using var limit = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
            await ws.ConnectAsync(new Uri(address.Replace("http", "ws") + "/socket"), http, limit.Token);
            var payload = new byte[16];
            var frame = await ws.ReceiveAsync(new ArraySegment<byte>(payload), limit.Token);
            if (System.Text.Encoding.ASCII.GetString(payload, 0, frame.Count) != "OK") throw new IOException("WebSocket payload");
        }
        var extra = new Project { Domain = "new.test" };
        if (proxy.NeedsRefresh([a]) || !proxy.NeedsRefresh([a,extra]) || !proxy.NeedsRefresh([])) throw new IOException("TLS coverage mismatch");
        if (proxy.BrowserUrl(a, a.Domain) != (proxy.TrustedTls ? $"https://{a.Domain}:18443/" : "http://" + a.Domain) ||
            proxy.BrowserUrl(extra, extra.Domain) != "http://new.test" || proxy.BrowserUrl(a,"127.0.0.1:3000") != "http://127.0.0.1:3000")
            throw new IOException("Browser link");
        var soon = DateTimeOffset.UtcNow.AddDays(2);
        if (LocalCa.Expiration(soon) != soon) throw new IOException("CA expiry");
        foreach (int size in new[]{248,249,253})
        {
            string domain = string.Join(".", new[]{63,63,63,size-197}.Select(n => new string('a',n))) + ".test";
            if (domain.Length != size || Project.ValidDomain(domain) != (size <= 248)) throw new IOException("Domain boundary");
        }
        await extra.SelectAddress(0);
        if (!extra.ResolutionNote.Contains("unavailable")) throw new IOException("Missing proxy status");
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
                using var asset = await probe.GetAsync("http://127.0.0.1:" + site.Port + "/sample+app.webmanifest");
                if (!asset.IsSuccessStatusCode || asset.Content.Headers.ContentType?.MediaType != "application/manifest+json") throw new IOException("Manifest route " + asset.StatusCode);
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
        else report += " / PostgreSQL lifecycle SKIPPED (STARK_CHECK_PG disabled)";
        if (!File.Exists(LocalMail.Binary)) report += " / Mailpit SKIPPED (missing)";
        if (!report.Contains("Stark PHP")) report += " / PHP SKIPPED (missing)";
        if (!report.Contains("Nginx static")) report += " / Herd Nginx SKIPPED (missing)";
        return report;
    }
    static async Task CheckMailContainer()
    {
        var name = "stark-mail-test-" + Guid.NewGuid().ToString("N");
        var id = await ContainerEngine.Invoke(["run","--pull","never","--name",name,"--label","stark.control=managed",
            "-p","127.0.0.1::1025","-p","127.0.0.1::8025","-d","axllent/mailpit:v1.35.1"]);
        try
        {
            if (await ContainerEngine.Owned(name) != id) throw new IOException("Mail container ownership");
            var web = Desktop.LoopbackBinding(await ContainerEngine.Invoke(["port",id,"8025/tcp"]));
            var smtp = Desktop.LoopbackBinding(await ContainerEngine.Invoke(["port",id,"1025/tcp"]));
            using var client = new System.Net.Mail.SmtpClient("127.0.0.1",int.Parse(smtp.Split(':')[1]));
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
            await client.SendMailAsync("fixture@local.test","sample@local.test",name,"test");
            for (int n=0;n<20;n++)
            {
                if ((await http.GetStringAsync("http://" + web + "/api/v1/messages")).Contains(name)) return;
                await Task.Delay(150);
            }
            throw new IOException("Missing Docker SMTP message");
        }
        finally { if (Regex.IsMatch(id, @"\A[a-f0-9]{64}\z")) await ContainerEngine.Invoke(["rm","-f","-v",id]); }
    }

    static async Task CheckImages()
    {
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };
        await CheckMailContainer();
        Console.WriteLine("Mailpit container PASS");
        foreach (var (framework, response) in new[]{("Python Native","Ready"),("Ruby Native","Ruby"),("Java Native","Ready"),("Bun","Ready"),("PHP","Stark Control"),("express","Fixture")})
        {
            var id = "starkfixture" + Guid.NewGuid().ToString("N")[..10];
            var dir = Path.Combine(Path.GetTempPath(), id);
            var definition = Drivers.Current.Adapters[framework];
            Drivers.Scaffold(dir,definition,id);
            var file = Path.Combine(dir,"docker-compose.yml");
            var template = ComposeTemplates.BuildDockerFiles(definition.Provider,framework,id,0,false,false,false,false,false);
            if (framework == "express")
            {
                File.WriteAllText(Path.Combine(dir,"package.json"), """{"scripts":{"start":"node app.js"}}""");
                File.WriteAllText(Path.Combine(dir,"app.js"),"require('http').createServer((q,r)=>r.end('Fixture')).listen(Number(process.env.PORT),process.env.HOST)");
            }
            File.WriteAllText(Path.Combine(dir,".env.local"),"DUMMY=fixture");
            File.WriteAllText(Path.Combine(dir,".dockerignore"), ComposeTemplates.IgnorePatterns);
            File.WriteAllText(Path.Combine(dir,"Dockerfile"),template.Dockerfile);
            File.WriteAllText(file,template.Compose);
            Task<string> Compose(params string[] args) => ContainerEngine.Invoke(["compose","-p",id,"-f",file,..args]);
            try
            {
                await Compose("up","-d","--build");
                var address = Regex.Match(template.Compose, @"127\.0\.0\.1:\d+").Value;
                var project = new Project { Folder=dir, ComposeMode=true };
                var reopened = System.Text.Json.JsonSerializer.Deserialize<Project>(System.Text.Json.JsonSerializer.Serialize(project))!;
                if (!reopened.ComposeMode || Desktop.ComposeFile(reopened.Folder) != file || (await Compose("ps","--services","--status","running")) != "app")
                    throw new IOException("Compose status");
                var second = ComposeTemplates.BuildDockerFiles(definition.Provider,framework,id+"2",0,false,false,false,false,false);
                if (second.Compose.Contains(address + ":")) throw new IOException("Duplicate port assigned");
                var found = false;
                for(int n=0;n<45 && !found;n++)
                {
                    try { found = (await http.GetStringAsync("http://" + address + "/")).Contains(response); }
                    catch(Exception err) when(err is HttpRequestException or TaskCanceledException) { }
                    if (!found) await Task.Delay(500);
                }
                if (!found) throw new IOException("Container did not return expected content: " + framework);
                await Compose("exec","-T","app","sh","-c","test ! -e /app/.env.local");
                Console.WriteLine(framework + " scaffold=PASS native=SKIPPED container=PASS http=PASS");
            }
            finally
            {
                await Compose("down","--rmi","local");
                if ((await Compose("ps","-a","-q")).Length != 0) throw new IOException("Compose cleanup");
                Console.WriteLine(framework + " stop=PASS");
                if (Path.GetDirectoryName(dir) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) && Path.GetFileName(dir) == id) Directory.Delete(dir,true);
            }
        }
    }

    static async Task TestDocker()
    {
        var name = "stark-probe-" + Guid.NewGuid().ToString("N");
        var id = await ContainerEngine.Invoke(["run", "--pull", "never", "--name", name, "--label", "stark.control=managed", "-p", "127.0.0.1::6379", "-d", "redis:7-alpine"]);
        try
        {
            if (await ContainerEngine.Owned(name) != id) throw new IOException("Container ownership");
            foreach (var operation in new[] { "restart", "stop", "start" }) await ContainerEngine.Invoke([operation, id]);
            var endpoint = await ContainerEngine.Invoke(["port", id, "6379/tcp"]);
            if (!endpoint.StartsWith("127.0.0.1:")) throw new IOException("Container binding");
            using var client = new TcpClient();
            await client.ConnectAsync("127.0.0.1", int.Parse(endpoint.Split(':')[1]));
            await client.GetStream().WriteAsync("PING\r\n"u8.ToArray());
            using var reader = new StreamReader(client.GetStream());
            if (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)) != "+PONG") throw new IOException("Redis unavailable");
        }
        finally
        {
            if (Regex.IsMatch(id, @"\A[a-f0-9]{64}\z")) await ContainerEngine.Invoke(["rm", "-f", "-v", id]);
        }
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
            foreach (var name in new[] { "عينة", "sample space" })
            {
                await Commands.Run(db.Exe("createdb"), [.. await Postgres.Connection(db), "-w", name]);
                var folder = await Postgres.Dump(db, name);
                File.Delete(Path.Combine(folder, "backup.dump"));
                Directory.Delete(folder);
            }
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
