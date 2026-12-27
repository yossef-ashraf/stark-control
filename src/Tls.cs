using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
namespace Stark;

static class LocalCa
{
    public static string CaDir => Path.Combine(Inventory.Home, "ca");
    public static string CaPfx => Path.Combine(CaDir, "stark-dev-ca.pfx");
    public static string CaCer => Path.Combine(CaDir, "stark-dev-ca.cer");

    public static bool IsTrusted()
    {
        if (!File.Exists(CaCer) || !File.Exists(CaPfx)) return false;
        try
        {
            using var disk = new X509Certificate2(CaCer);
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            return store.Certificates.Find(X509FindType.FindByThumbprint, disk.Thumbprint, false).Count > 0;
        }
        catch { return false; }
    }

    public static void Install()
    {
        Directory.CreateDirectory(CaDir);
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Stark Dev Local CA, O=Stark Dev", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
        using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(5));
        var pfx = ca.Export(X509ContentType.Pfx);
        try { File.WriteAllBytes(CaPfx, pfx); } finally { CryptographicOperations.ZeroMemory(pfx); }
        var cer = ca.Export(X509ContentType.Cert);
        File.WriteAllBytes(CaCer, cer);
        using var pub = new X509Certificate2(cer);
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        foreach (var old in store.Certificates.Find(X509FindType.FindBySubjectName, "Stark Dev Local CA", false))
            store.Remove(old);
        store.Add(pub);
    }

    public static void Remove()
    {
        using (var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser))
        {
            store.Open(OpenFlags.ReadWrite);
            foreach (var old in store.Certificates.Find(X509FindType.FindBySubjectName, "Stark Dev Local CA", false))
                store.Remove(old);
        }
        if (Directory.Exists(CaDir)) Directory.Delete(CaDir, true);
    }

    public static X509Certificate2 CreateLeaf(HashSet<string> names, out bool trusted)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Stark Dev Local", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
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
            using var issuer = new X509Certificate2(CaPfx, (string?)null, X509KeyStorageFlags.Exportable);
            var serial = RandomNumberGenerator.GetBytes(16);
            serial[0] &= 0x7F;
            using var signed = req.Create(issuer, DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddDays(90), serial);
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

    public static async Task SyncHosts(IEnumerable<Project> sites)
    {
        var domains = sites.Select(p => p.Domain).Where(d => Regex.IsMatch(d, @"\A[a-z0-9][a-z0-9-]{0,62}\.test\z")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        if (domains.Count == 0) throw new IOException("No valid .test domains registered.");
        Inventory.Backup();
        var existing = File.Exists(Inventory.Hosts) ? File.ReadAllLines(Inventory.Hosts) : [];
        var kept = existing.Where(line => !line.TrimEnd().EndsWith("# Stark Dev", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var d in domains) kept.Add($"127.0.0.1 {d} # Stark Dev");
        var temp = Path.Combine(Path.GetTempPath(), "stark-hosts-" + Guid.NewGuid().ToString("N") + ".txt");
        await File.WriteAllLinesAsync(temp, kept);
        try
        {
            try
            {
                File.Copy(temp, Inventory.Hosts, true);
                return;
            }
            catch (UnauthorizedAccessException) { }
            var ps = new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"Copy-Item -LiteralPath '{temp.Replace("'", "''")}' -Destination '{Inventory.Hosts.Replace("'", "''")}' -Force\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(ps) ?? throw new IOException("Elevation cancelled.");
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0) throw new IOException("Could not update hosts file (exit " + proc.ExitCode + ").");
        }
        finally { try { File.Delete(temp); } catch { } }
    }
}

sealed partial class Proxy
{
    WebApplication? secure;
    public int SecurePort { get; private set; }
    public bool TrustedTls { get; private set; }
    public X509Certificate2? Certificate { get; private set; }
    public async Task EnableTls(int port, IEnumerable<Project> sites)
    {
        if (secure != null) throw new InvalidOperationException("HTTPS already enabled.");
        var names = sites.SelectMany(p => new[] { p.Domain, p.LocalAlias }).Distinct().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0 || names.Any(n => !Regex.IsMatch(n, @"\A[a-z0-9][a-z0-9-]{0,62}\.(test|localhost)\z"))) throw new IOException("Register valid local sites first.");
        var cert = LocalCa.CreateLeaf(names, out var trusted);
        try
        {
            secure = await Listen(port, l => l.UseHttps(h => h.ServerCertificateSelector = (_, name) => name != null && names.Contains(name) ? cert : null), names);
            Certificate = cert; SecurePort = port; TrustedTls = trusted;
        }
        catch { cert.Dispose(); throw; }
    }
    public async Task DisableTls()
    {
        if (secure != null) await secure.DisposeAsync();
        secure = null; Certificate?.Dispose(); Certificate = null; SecurePort = 0; TrustedTls = false;
    }
}
