using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text.Json;
using System.Security.Cryptography;
namespace Stark;

sealed class LocalMail : IDisposable
{
    public static readonly string Binary = Path.Combine(Inventory.Home, "tools", "Mailpit", "mailpit.exe");
    const string Digest = "2B51B1E3B143C70C2B22EA7B8F4C44F269152F107659F9ECBB1B044A07A9173E";
    Process? child;
    Job? job;
    public int Smtp { get; private set; }
    public int Web { get; private set; }
    public string Url => $"http://127.0.0.1:{Web}";
    public bool Active => child is { HasExited: false };
    public bool Ready => Active && job?.Owns(Smtp) == true && job.Owns(Web);
    static int Free(int first)
    {
        foreach (int port in Enumerable.Range(first, 50))
        {
            try { using var probe = new TcpListener(IPAddress.Loopback, port); probe.ExclusiveAddressUse = true; probe.Start(); return port; }
            catch (SocketException) { }
        }
        throw new IOException("No free mail ports.");
    }
    public async Task Start()
    {
        if (Active) return;
        Dispose();
        using var file = File.OpenRead(Binary);
        if (Convert.ToHexString(await SHA256.HashDataAsync(file)) != Digest) throw new IOException("Mailpit binary does not match the verified build.");
        Smtp = Free(1025); Web = Free(8025);
        var info = new ProcessStartInfo(Binary) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Binary)! };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("MP_", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(key);
        foreach (var arg in new[] { "--listen", $"127.0.0.1:{Web}", "--smtp", $"127.0.0.1:{Smtp}", "--disable-version-check", "--block-remote-css-and-fonts", "--max", "200" }) info.ArgumentList.Add(arg);
        job = new Job();
        try
        {
            child = Process.Start(info)!;
            job.Attach(child);
            for (int i = 0; i < 80 && Active; i++)
            {
                if (Ready) { await Inbox(); return; }
                await Task.Delay(100);
            }
            throw new IOException("Mailpit did not bind both loopback listeners.");
        }
        catch { Dispose(); throw; }
    }
    public async Task<string[]> Inbox()
    {
        if (!Ready) throw new IOException("Start local mail capture first.");
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(4) };
        using var data = JsonDocument.Parse(await client.GetStringAsync(Url + "/api/v1/messages?limit=50"));
        return data.RootElement.GetProperty("messages").EnumerateArray().Select(x => x.GetProperty("Subject").GetString() ?? "(no subject)").ToArray();
    }
    public async Task Test()
    {
        if (!Ready) throw new IOException("No verified local SMTP listener.");
        var subject = "Stark Control · " + Guid.NewGuid().ToString("N")[..8];
        using var client = new SmtpClient("127.0.0.1", Smtp);
        await client.SendMailAsync("stark@local.test", "preview@local.test", subject, "Local development delivery check.");
        for (int i = 0; i < 15; i++)
        {
            if ((await Inbox()).Contains(subject)) return;
            await Task.Delay(120);
        }
        throw new IOException("Message was not confirmed by the local inbox.");
    }
    public void Dispose()
    {
        if (child != null)
        {
            try { if (!child.HasExited) { child.Kill(); child.WaitForExit(1500); } } catch (InvalidOperationException) { }
            child.Dispose(); child = null;
        }
        job?.Dispose(); job = null;
    }
}
