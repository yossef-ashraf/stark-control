using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
namespace Stark;

static class LocalCa
{
    public static string CaDir => Path.Combine(Inventory.Home, "ca");
    static string ProtectedKey => Path.Combine(CaDir, CaName + ".dpapi");
    static string CaName => new[] { ".cer", ".dpapi", ".pfx" }.Any(ext => File.Exists(Path.Combine(CaDir, "stark-dev-ca" + ext))) ? "stark-dev-ca" : "stark-control-ca";
    public static string CaPfx => Path.Combine(CaDir, CaName + ".pfx");
    public static string CaCer => Path.Combine(CaDir, CaName + ".cer");

    public static bool HasFiles => File.Exists(CaCer) || File.Exists(CaPfx) || File.Exists(ProtectedKey);
    public static bool IsTrusted()
    {
        if (!File.Exists(CaCer) || (!File.Exists(CaPfx) && !File.Exists(ProtectedKey))) return false;
        try
        {
            using var disk = LoadIssuer();
            if (disk.NotAfter <= DateTime.Now || disk.NotBefore > DateTime.Now) return false;
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            return store.Certificates.Find(X509FindType.FindByThumbprint, disk.Thumbprint, false).Count > 0;
        }
        catch { return false; }
    }

    static string? InstalledThumbprint()
    {
        if (!File.Exists(CaCer))
        {
            if (!HasFiles) return null;
            var bytes = LegacyKey ? File.ReadAllBytes(CaPfx) : ProtectedData.Unprotect(File.ReadAllBytes(ProtectedKey), null, DataProtectionScope.CurrentUser);
            try
            {
                using var recovered = new X509Certificate2(bytes, (string?)null, X509KeyStorageFlags.EphemeralKeySet);
                return recovered.Thumbprint;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        using var old = new X509Certificate2(CaCer);
        return old.Thumbprint;
    }
    public static void Install()
    {
        Directory.CreateDirectory(CaDir);
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Stark Control Local CA, O=Stark Control", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
        using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(5));
        if (HasFiles) throw new IOException("Review and remove the previous CA before installing a replacement.");
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        SaveAuthority(ca, ProtectedKey, CaCer, pub =>
        {
            try { store.Add(pub); } catch
            {
                foreach (var item in store.Certificates.Find(X509FindType.FindByThumbprint, pub.Thumbprint, false)) store.Remove(item);
                throw;
            }
            if (store.Certificates.Find(X509FindType.FindByThumbprint, pub.Thumbprint, false).Count == 0)
                throw new IOException("Root installation was not confirmed.");
        });
    }

    static void WritePrivate(string path, byte[] encrypted)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new FileSecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        using var stream = new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.FullControl,
            FileShare.None, 4096, FileOptions.WriteThrough, acl);
        stream.Write(encrypted);
        stream.Flush(true);
    }

    internal static void SaveAuthority(X509Certificate2 ca, string key, string cert, Action<X509Certificate2> add)
    {
        var pfx = ca.Export(X509ContentType.Pfx);
        var staged = key + "." + Guid.NewGuid().ToString("N");
        var stagedCert = staged + ".cer";
        bool keyOwned = false, certOwned = false;
        try
        {
            WritePrivate(staged, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
            File.WriteAllBytes(stagedCert, ca.RawData);
            using var pub = new X509Certificate2(stagedCert);
            File.Move(staged, key); keyOwned = true;
            File.Move(stagedCert, cert); certOwned = true;
            add(pub);
        }
        catch
        {
            if (certOwned) File.Delete(cert);
            if (keyOwned) File.Delete(key);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
            File.Delete(staged); File.Delete(stagedCert);
        }
    }

    public static void Remove()
    {
        string? thumb = InstalledThumbprint();
        if (thumb == null) throw new IOException("Missing public certificate. Recover it before removing the root.");
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        foreach (var old in store.Certificates.Find(X509FindType.FindByThumbprint, thumb, false))
            store.Remove(old);
        if (store.Certificates.Find(X509FindType.FindByThumbprint, thumb, false).Count != 0)
            throw new IOException("The root is still trusted. Files retained.");
        File.Delete(ProtectedKey); File.Delete(CaPfx); File.Delete(CaCer);
    }

    public static bool LegacyKey => File.Exists(CaPfx);
    public static void ProtectLegacyKey() => ProtectFile(CaPfx, ProtectedKey, CaCer);

    internal static void ProtectFile(string legacy, string destination, string certificate)
    {
        var bytes = File.ReadAllBytes(legacy);
        try
        {
            using var expected = new X509Certificate2(certificate);
            if (!File.Exists(destination))
            {
                var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                WritePrivate(destination, encrypted);
            }
            var restored = ProtectedData.Unprotect(File.ReadAllBytes(destination), null, DataProtectionScope.CurrentUser);
            try
            {
                using var check = new X509Certificate2(restored, (string?)null, X509KeyStorageFlags.EphemeralKeySet);
                if (!check.HasPrivateKey || expected.Thumbprint != check.Thumbprint || !bytes.SequenceEqual(restored))
                    throw new IOException("Protected certificate mismatch. Original retained.");
            }
            finally { CryptographicOperations.ZeroMemory(restored); }
            File.Delete(legacy);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    static X509Certificate2 LoadIssuer()
    {
        bool legacy = !File.Exists(ProtectedKey);
        var bytes = legacy ? File.ReadAllBytes(CaPfx) : ProtectedData.Unprotect(File.ReadAllBytes(ProtectedKey), null, DataProtectionScope.CurrentUser);
        try
        {
            using var publicCert = new X509Certificate2(CaCer);
            var issuer = new X509Certificate2(bytes, (string?)null, X509KeyStorageFlags.EphemeralKeySet);
            if (!issuer.HasPrivateKey || issuer.Thumbprint != publicCert.Thumbprint) { issuer.Dispose(); throw new IOException("CA key mismatch."); }
            return issuer;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static DateTimeOffset Expiration(DateTimeOffset end) => end < DateTimeOffset.UtcNow.AddDays(90) ? end : DateTimeOffset.UtcNow.AddDays(90);
    public static X509Certificate2 CreateLeaf(HashSet<string> names, out bool trusted)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Stark Control Local", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var name in names) san.AddDnsName(name);
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

        X509Certificate2 ephemeral;
        if (IsTrusted())
        {
            using var issuer = LoadIssuer();
            var serial = RandomNumberGenerator.GetBytes(16);
            serial[0] &= 0x7F;
            using var signed = req.Create(issuer, DateTimeOffset.UtcNow.AddMinutes(-2), Expiration(issuer.NotAfter), serial);
            ephemeral = signed.CopyWithPrivateKey(key);
            trusted = true;
        }
        else
        {
            ephemeral = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddDays(1));
            trusted = false;
        }
        using (ephemeral)
        {
            var bytes = ephemeral.Export(X509ContentType.Pfx);
            try { return new X509Certificate2(bytes, (string?)null, X509KeyStorageFlags.UserKeySet); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    internal sealed record HostsPlan(byte[] Before, byte[] After, string Preview);

    internal static HostsPlan PlanHosts(byte[] original, IEnumerable<string> names)
    {
        using var reader = new StreamReader(new MemoryStream(original), new System.Text.UTF8Encoding(false,true), true);
        var text = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;
        if (!encoding.GetBytes(text).AsSpan().SequenceEqual(original.AsSpan(encoding.GetPreamble().Length)))
            throw new IOException("Unsupported hosts encoding. No changes made.");
        var domains = names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToArray();
        if (!domains.All(Project.ValidDomain)) throw new IOException("Invalid domain.");
        var lines = Regex.Split(text, "(?<=\\n)");
        var nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var kept = new System.Text.StringBuilder();
        var changes = new List<string>();
        var manual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (Regex.IsMatch(trimmed, @"^127\.0\.0\.1\s+[a-z0-9.-]+\.test\s+# Stark (Control|Dev)$", RegexOptions.IgnoreCase))
            {
                changes.Add("− " + trimmed);
                continue;
            }
            kept.Append(line);
            var parts = Regex.Split(trimmed.Split('#')[0], @"\s+");
            foreach (var name in parts.Skip(1).Intersect(domains, StringComparer.OrdinalIgnoreCase))
            {
                if (parts[0] != "127.0.0.1") throw new IOException("Conflicting manual hosts entry: " + name);
                manual.Add(name);
            }
        }
        foreach (var d in domains.Where(d => !manual.Contains(d)))
        {
            if (kept.Length > 0 && kept[^1] != '\n') kept.Append(nl);
            string entry = $"127.0.0.1 {d} # Stark Control";
            kept.Append(entry).Append(nl);
            changes.Add("+ " + entry);
        }
        return new(original, [..encoding.GetPreamble(), ..encoding.GetBytes(kept.ToString())], string.Join("\n", changes));
    }

    internal static void ApplyHosts(string path, HostsPlan plan)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        byte[] Read()
        {
            file.Position = 0;
            var result = new byte[file.Length];
            file.ReadExactly(result);
            return result;
        }
        void Write(byte[] content)
        {
            file.Position = 0;
            file.Write(content);
            file.SetLength(content.Length);
            file.Flush(true);
        }
        if (!Read().SequenceEqual(plan.Before)) throw new IOException("Hosts changed. Retry sync.");
        try
        {
            Write(plan.After);
            if (!Read().SequenceEqual(plan.After)) throw new IOException("Hosts verification failed.");
        }
        catch { Write(plan.Before); throw; }
    }

    public static async Task SyncHosts(HostsPlan plan)
    {
        var backup = Inventory.Backup();
        try { ApplyHosts(Inventory.Hosts, plan); }
        catch (UnauthorizedAccessException)
        {
            var temp = Path.Combine(Path.GetTempPath(), "stark-hosts-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                await File.WriteAllBytesAsync(temp, plan.After);
                string Hash(byte[] content) => Convert.ToBase64String(SHA256.HashData(content));
                var script = $$"""
                    $ErrorActionPreference='Stop'
                    $sha=[Security.Cryptography.SHA256]::Create()
                    $data=[IO.File]::ReadAllBytes('{{temp.Replace("'", "''")}}')
                    if ([Convert]::ToBase64String($sha.ComputeHash($data)) -cne '{{Hash(plan.After)}}') {exit 2}
                    $file=[IO.File]::Open('{{Inventory.Hosts.Replace("'", "''")}}','Open','ReadWrite','Read')
                    try {
                        if ([Convert]::ToBase64String($sha.ComputeHash($file)) -cne '{{Hash(plan.Before)}}') {exit 3}
                        $file.Position=0
                        $file.Write($data,0,$data.Length)
                        $file.SetLength($data.Length)
                        $file.Flush($true)
                    } finally { $file.Dispose() }
                    """;
                var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
                    { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                info.ArgumentList.Add("-NoProfile");
                info.ArgumentList.Add("-Command");
                info.ArgumentList.Add(script);
                using var process = Process.Start(info) ?? throw new IOException("Elevation cancelled.");
                await process.WaitForExitAsync();
                if (process.ExitCode != 0) throw new IOException("Hosts update failed or file changed. Backup: " + backup);
            }
            finally { File.Delete(temp); }
        }
        if (!File.ReadAllBytes(Inventory.Hosts).SequenceEqual(plan.After)) throw new IOException("Verify hosts. Backup: " + backup);
    }
}

sealed partial class Proxy
{
    WebApplication? secure;
    public int SecurePort { get; private set; }
    public bool TrustedTls { get; private set; }
    public X509Certificate2? Certificate { get; private set; }
    HashSet<string> covered = new(StringComparer.OrdinalIgnoreCase);
    public bool NeedsRefresh(IEnumerable<Project> sites) => Certificate != null &&
        (!covered.SetEquals(sites.SelectMany(p => p.Hostnames)) || Certificate.NotAfter <= DateTime.Now);
    public string BrowserUrl(Project project, string address)
    {
        var url = "http://" + address;
        if (TrustedTls && Certificate is { } cert && cert.NotAfter > DateTime.Now &&
            Uri.TryCreate(url, UriKind.Absolute, out var target) && project.Hostnames.Contains(target.Host) &&
            covered.Contains(target.Host) && cert.MatchesHostname(target.Host))
            return $"https://{target.Host}:{SecurePort}/";
        return url;
    }
    public async Task EnableTls(int port, IEnumerable<Project> sites)
    {
        if (secure != null) throw new InvalidOperationException("HTTPS already enabled.");
        var names = sites.Where(p => p.ValidDomains).SelectMany(p => p.Hostnames).Distinct().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0 || names.Any(n => n.Length > 253)) throw new IOException("Register valid local sites first.");
        var cert = LocalCa.CreateLeaf(names, out var trusted);
        try
        {
            secure = await Listen(port, l => l.UseHttps(h => h.ServerCertificateSelector = (_, name) => name != null && names.Contains(name) ? cert : null), names);
            covered = names; Certificate = cert; SecurePort = port; TrustedTls = trusted;
        }
        catch { cert.Dispose(); throw; }
    }
    public async Task DisableTls()
    {
        if (secure != null) await secure.DisposeAsync();
        secure = null; covered = new(StringComparer.OrdinalIgnoreCase); Certificate?.Dispose(); Certificate = null; SecurePort = 0; TrustedTls = false;
    }
}
