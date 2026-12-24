using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BeamMPServerLauncher.Remote;

/// <summary>
/// The phone page: a small Kestrel web server inside the launcher. Plain HTTP on the local network, so it only
/// answers private addresses, and everything except the page itself needs a paired device's cookie.
/// </summary>
public sealed class RemoteServer(IRemoteBackend backend, RemotePairing pairing) : IAsyncDisposable
{
    public const string CookieName = "bmpl_device";
    /// <summary>Required on every POST. Other websites can't add it, so they can't act as a paired phone.</summary>
    public const string HeaderName = "X-Launcher";

    private static readonly Dictionary<string, (string Resource, string Type)> Files = new()
    {
        ["/"] = ("index.html", "text/html; charset=utf-8"),
        ["/app.js"] = ("app.js", "text/javascript; charset=utf-8"),
        ["/style.css"] = ("style.css", "text/css; charset=utf-8"),
        ["/manifest.webmanifest"] = ("manifest.webmanifest", "application/manifest+json"),
        ["/icon.png"] = ("icon.png", "image/png"),
    };

    private WebApplication? _app;

    public bool IsRunning => _app is not null;
    public int Port { get; private set; }

    public async Task StartAsync(IPAddress address, int port)
    {
        await StopAsync();
        // The empty builder reads no appsettings.json, environment variables or command line.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 64 * 1024;
            k.Limits.MaxConcurrentConnections = 50;
            k.Listen(address, port);
        });
        builder.Services.AddRoutingCore();
        var app = builder.Build();
        app.Use(GuardAsync);
        MapRoutes(app);
        try
        {
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        _app = app;
        Port = new Uri(app.Urls.First()).Port;
    }

    public async Task StopAsync()
    {
        if (_app is not { } app) return;
        _app = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(cts.Token); }
        catch (OperationCanceledException) { }
        await app.DisposeAsync();
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    // ------------------------------------------------------------ access control

    private async Task GuardAsync(HttpContext ctx, RequestDelegate next)
    {
        if (ctx.Connection.RemoteIpAddress is not { } ip || !IsLocalNetwork(ip) || !IsAllowedHost(ctx.Request.Host.Host))
        {
            ctx.Response.StatusCode = 403;
            return;
        }

        var h = ctx.Response.Headers;
        h.CacheControl = "no-store";
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; " +
                                  "manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

        if (!Files.ContainsKey(ctx.Request.Path.Value ?? ""))
        {
            bool isPair = ctx.Request.Path.Equals("/api/pair", StringComparison.OrdinalIgnoreCase);
            if (!isPair && pairing.Find(ctx.Request.Cookies[CookieName]) is null)
            {
                await ErrorAsync(ctx, 401, "This device isn't paired with the launcher.");
                return;
            }
            if (!HttpMethods.IsGet(ctx.Request.Method) &&
                (ctx.Request.Headers[HeaderName] != "1" || !ctx.Request.HasJsonContentType()))
            {
                await ErrorAsync(ctx, 403, "Request refused.");
                return;
            }
        }

        try
        {
            await next(ctx);
        }
        catch (RemoteException ex)
        {
            await ErrorAsync(ctx, ex.Status, ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException)
        {
            await ErrorAsync(ctx, 400, "The request wasn't understood.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await ErrorAsync(ctx, 500, ex.Message);
        }
    }

    private static async Task ErrorAsync(HttpContext ctx, int status, string message)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { error = message });
    }

    /// <summary>Private, loopback and link-local ranges, plus 100.64.0.0/10, which Tailscale uses.</summary>
    public static bool IsLocalNetwork(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
        byte[] b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    /// <summary>Only an IP address or this PC's own name, so a website can't point its own domain at the launcher.</summary>
    private static bool IsAllowedHost(string host) =>
        IPAddress.TryParse(host, out _)
        || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
        || host.Equals(Environment.MachineName + ".local", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------ routes

    private sealed record PairRequest(string? Code);
    private sealed record TextRequest(string? Text);
    private sealed record PlayerRequest(string? Player, string? Value);

    private void MapRoutes(WebApplication app)
    {
        foreach (var (path, file) in Files)
            app.MapGet(path, ctx => SendFileAsync(ctx, file.Resource, file.Type));

        Post<PairRequest>("/api/pair", (ctx, r) =>
        {
            string token = pairing.Pair(r.Code, DeviceName(ctx.Request.Headers.UserAgent.ToString()))
                ?? throw new RemoteException("That code is wrong or has expired. Show a new one on the PC.", 403);
            ctx.Response.Cookies.Append(CookieName, token, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                MaxAge = TimeSpan.FromDays(365),
            });
            return Task.CompletedTask;
        });
        Post<TextRequest>("/api/unpair", (ctx, _) =>
        {
            pairing.Remove(pairing.Find(ctx.Request.Cookies[CookieName])!.Id);
            ctx.Response.Cookies.Delete(CookieName);
            return Task.CompletedTask;
        });

        Get("/api/state", ctx => backend.GetStateAsync(Number(ctx, "epoch"), Number(ctx, "after")));
        Get("/api/config", _ => backend.GetConfigAsync());
        Get("/api/maps", _ => backend.GetMapsAsync());
        Get("/api/mods", _ => backend.GetModsAsync());
        Post<TextRequest>("/api/server", (_, r) => backend.ServerActionAsync(r.Text ?? ""));
        Post<TextRequest>("/api/command", (_, r) => backend.CommandAsync(RemoteText.Command(r.Text)));
        Post<TextRequest>("/api/announce", (_, r) => backend.AnnounceAsync(RemoteText.Required(r.Text, 400, "Message")));
        Post<PlayerRequest>("/api/kick", (_, r) =>
            backend.KickAsync(RemoteText.Required(r.Player, 100, "Player"), RemoteText.Line(r.Value, 200, "Reason")));
        Post<RemoteConfigEdit>("/api/config", (_, r) => backend.SaveConfigAsync(r));
        Post<RemoteChase>("/api/chase/start", (_, r) => backend.StartChaseAsync(r));
        Post<TextRequest>("/api/chase/stop", (_, _) => backend.StopChaseAsync());
        Post<PlayerRequest>("/api/beamjoy/group", (_, r) =>
            backend.SetBeamJoyGroupAsync(RemoteText.Required(r.Player, 100, "Player"), RemoteText.Required(r.Value, 50, "Group")));

        void Get<T>(string path, Func<HttpContext, Task<T>> handler) =>
            app.MapGet(path, async ctx => await ctx.Response.WriteAsJsonAsync(await handler(ctx)));

        void Post<T>(string path, Func<HttpContext, T, Task> handler) where T : class =>
            app.MapPost(path, async ctx =>
            {
                var body = await ctx.Request.ReadFromJsonAsync<T>() ?? throw new JsonException();
                await handler(ctx, body);
                await ctx.Response.WriteAsJsonAsync(new { ok = true });
            });
    }

    private static long Number(HttpContext ctx, string key) => long.TryParse(ctx.Request.Query[key], out long v) ? v : 0;

    private static async Task SendFileAsync(HttpContext ctx, string name, string type)
    {
        await using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Web/" + name)
            ?? throw new FileNotFoundException(name);
        ctx.Response.ContentType = type;
        ctx.Response.ContentLength = s.Length;
        await s.CopyToAsync(ctx.Response.Body);
    }

    private static string DeviceName(string userAgent)
    {
        if (userAgent.Contains("iPhone")) return "iPhone";
        if (userAgent.Contains("iPad")) return "iPad";
        if (userAgent.Contains("Android")) return userAgent.Contains("Mobile") ? "Android phone" : "Android tablet";
        if (userAgent.Contains("Macintosh")) return "Mac or iPad"; // iPadOS identifies itself as a Mac
        return userAgent.Contains("Windows") ? "Windows PC" : "Web browser";
    }
}
