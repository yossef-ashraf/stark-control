using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Yarp.ReverseProxy.Forwarder;
using System.Net;
using System.Net.Http;
using System.Collections.Concurrent;
namespace Stark;
sealed partial class Proxy
{
    readonly ConcurrentDictionary<string, Project> routes = new(StringComparer.OrdinalIgnoreCase);
    readonly HttpMessageInvoker client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.Zero });
    WebApplication? app;
    public void Register(Project p) { if (!p.ValidDomains) throw new IOException("Invalid domain."); foreach (var host in p.Hostnames) routes[host] = p; }
    public void Remove(Project p) { foreach (var host in routes.Where(x => x.Value == p).Select(x => x.Key)) routes.TryRemove(host, out _); }
    public async Task Start(int port = 80) => app = await Listen(port);
    async Task<WebApplication> Listen(int port, Action<Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions>? setup = null, HashSet<string>? names = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new() { ApplicationName = typeof(Proxy).Assembly.FullName });
        builder.WebHost.UseKestrel(o => o.Listen(IPAddress.Loopback, port, l => setup?.Invoke(l)));
        builder.Logging.ClearProviders();
        builder.Services.AddHttpForwarder();
        var app = builder.Build();
        var forward = app.Services.GetRequiredService<IHttpForwarder>();
        app.UseWebSockets();
        app.Run(async context =>
        {
            var host = context.Request.Host.Host;
            if ((names != null && !names.Contains(host)) || !routes.TryGetValue(host, out var p)) { context.Response.StatusCode = 404; return; }
            if (p.Run?.CanForward != true) { context.Response.StatusCode = 503; return; }
            var target = "http://127.0.0.1:" + p.Port;
            var headers = context.Request.Headers;
            // Translate only a same-origin browser request for this exact local route.
            if (string.Equals(headers.Origin.ToString(), context.Request.Scheme + "://" + context.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
                headers.Origin = target;
            headers.Remove("Forwarded");
            headers["X-Forwarded-Host"] = context.Request.Host.Value;
            headers["X-Forwarded-Proto"] = context.Request.Scheme;
            headers.Remove("X-Forwarded-For");
            var error = await forward.SendAsync(context, target, client, new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromMinutes(10) }, HttpTransformer.Default);
            if (error != ForwarderError.None && !context.RequestAborted.IsCancellationRequested) p.Run?.Write("Proxy: " + error);
        });
        try { await app.StartAsync(); return app; } catch { await app.DisposeAsync(); throw; }
    }
    public async Task Close() { await DisableTls(); if (app != null) await app.DisposeAsync(); client.Dispose(); }
}
