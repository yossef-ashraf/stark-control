using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
namespace Stark;
sealed partial class Proxy
{
    WebApplication? secure;
    public int SecurePort { get; private set; }
    public X509Certificate2? Certificate { get; private set; }
    public async Task EnableTls(int port, IEnumerable<Project> sites)
    {
        if (secure != null) throw new InvalidOperationException("HTTPS already enabled.");
        var names = sites.SelectMany(p => new[] { p.Domain, p.LocalAlias }).Distinct().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0 || names.Any(n => !Regex.IsMatch(n, @"\A[a-z0-9][a-z0-9-]{0,62}\.(test|localhost)\z"))) throw new IOException("Register valid local sites first.");
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Stark Dev Preview", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var name in names) san.AddDnsName(name);
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
        using var ephemeral = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddDays(1));
        var bytes = ephemeral.Export(X509ContentType.Pfx);
        X509Certificate2 cert;
        try { cert = new X509Certificate2(bytes, (string?)null, X509KeyStorageFlags.UserKeySet); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        try
        {
            secure = await Listen(port, l => l.UseHttps(h => h.ServerCertificateSelector = (_, name) => name != null && names.Contains(name) ? cert : null), names);
            Certificate = cert; SecurePort = port;
        }
        catch { cert.Dispose(); throw; }
    }
    public async Task DisableTls()
    {
        if (secure != null) await secure.DisposeAsync();
        secure = null; Certificate?.Dispose(); Certificate = null; SecurePort = 0;
    }
}
