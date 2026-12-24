using System.Net;
using System.Net.Http.Json;
using System.Text;
using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Remote;

namespace BeamMPServerLauncher.Tests;

public class RemotePairingTests
{
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Wrong(string code) => code == "00000000" ? "00000001" : "00000000";

    [Fact]
    public void CodeWorksOnceAndOnlyAHashIsSaved()
    {
        IReadOnlyList<RemoteDevice> saved = [];
        var p = new RemotePairing([], d => saved = d);
        string code = p.NewCode();
        string token = p.Pair($"{code[..4]} {code[4..]}", "Phone")!;
        Assert.NotNull(p.Find(token));
        Assert.Null(p.Pair(code, "Second phone"));
        Assert.DoesNotContain(token, Assert.Single(saved).ToString());
    }

    [Fact]
    public void CodeExpires()
    {
        var clock = new FakeClock();
        var p = new RemotePairing([], _ => { }, clock);
        string code = p.NewCode();
        clock.Now += RemotePairing.CodeLifetime;
        Assert.Equal(PairingStatus.Expired, p.Status);
        Assert.Null(p.Pair(code, "Phone"));
    }

    [Fact]
    public void FiveWrongGuessesCancelTheCode()
    {
        var p = new RemotePairing([], _ => { });
        string code = p.NewCode();
        for (int i = 0; i < 5; i++) Assert.Null(p.Pair(Wrong(code), "Phone"));
        Assert.Equal(PairingStatus.TooManyAttempts, p.Status);
        Assert.Null(p.Pair(code, "Phone"));
    }

    [Fact]
    public void NothingPairsWithoutACodeShowing()
    {
        var p = new RemotePairing([], _ => { });
        Assert.Null(p.Pair("", "Phone"));
        Assert.Null(p.Pair(null, "Phone"));
        string code = p.NewCode();
        p.CancelCode();
        Assert.Null(p.Pair(code, "Phone"));
        Assert.Null(p.Find(null));
        Assert.Null(p.Find(""));
    }
}

public class RemoteRulesTests
{
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("100.100.1.1", true)] // Tailscale
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("fe80::1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("2001:4860:4860::8888", false)]
    public void OnlyLocalAddressesAreAccepted(string ip, bool ok) => Assert.Equal(ok, RemoteServer.IsLocalNetwork(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("lua")]
    [InlineData("  LUA chases")]
    [InlineData("lua\tchases")]
    [InlineData("status\nlua")]
    [InlineData("status\rlua")]
    [InlineData("")]
    public void UnsafeCommandsAreRefused(string text) => Assert.Throws<RemoteException>(() => RemoteText.Command(text));

    [Fact]
    public void OrdinaryCommandsPass() => Assert.Equal("say lua is fun", RemoteText.Command(" say lua is fun "));

    [Fact]
    public void ConsoleSendsOnlyNewLinesAndMasksTheAuthKey()
    {
        const string key = "00000000-0000-0000-0000-000000000000";
        var log = new RemoteConsoleLog(3);
        log.Add("AuthKey = " + key, "Info");
        log.Add("two", "Info");
        var first = log.Read(0, 0, key);
        Assert.True(first.Reset);
        Assert.Equal(2, first.Lines.Length);
        Assert.DoesNotContain(key, first.Lines[0].Text);
        log.Add("three", "Info");
        Assert.Equal("three", Assert.Single(log.Read(first.Epoch, first.Lines[^1].N, key).Lines).Text);
        log.Add("four", "Info");
        Assert.Equal(3, log.Read(0, 0, key).Lines.Length);
        log.Clear();
        Assert.True(log.Read(first.Epoch, 4, key).Reset);
    }

    [Fact]
    public void EditChangesOnlyWhatWasSentAndRejectsNewProblems()
    {
        var c = new ServerConfig { Name = "Old", Port = 30814 }; // AuthKey is empty: an existing problem
        new RemoteConfigEdit { MaxPlayers = 12 }.ApplyTo(c);
        Assert.Equal(12, c.MaxPlayers);
        Assert.Equal("Old", c.Name);
        Assert.Throws<RemoteException>(() => new RemoteConfigEdit { Port = 80 }.ApplyTo(c));
        Assert.Throws<RemoteException>(() => new RemoteConfigEdit { Map = "italy" }.ApplyTo(new ServerConfig()));
        Assert.Throws<RemoteException>(() => new RemoteConfigEdit { Name = "a\nb" }.ApplyTo(new ServerConfig()));
    }

    [Fact]
    public void ChaseLimitsAreChecked()
    {
        Assert.Equal(300, new RemoteChase().ToSettings().EvadeRadius);
        Assert.Throws<RemoteException>(() => new RemoteChase { EvadeTime = 9 }.ToSettings());
        Assert.Throws<RemoteException>(() => new RemoteChase { ArrestRadius = -1 }.ToSettings());
    }
}

public sealed class RemoteServerTests : IAsyncLifetime
{
    private const string Key = "00000000-0000-0000-0000-000000000000";

    private sealed class FakeBackend : IRemoteBackend
    {
        public List<string> Calls { get; } = [];
        private Task Call(string s) { Calls.Add(s); return Task.CompletedTask; }
        public Task<RemoteState> GetStateAsync(long epoch, long after) => Task.FromResult(
            new RemoteState("Running", 1, true, true, "Test", "/levels/italy/info.json", "Italy", 30814, 8, true, [], new(1, true, [])));
        public Task ServerActionAsync(string action) =>
            action == "start" ? throw new RemoteException("The server is already running.", 409) : Call(action);
        public Task CommandAsync(string command) => Call("command " + command);
        public Task KickAsync(string player, string? reason) => Call($"kick {player} {reason}");
        public Task AnnounceAsync(string text) => Call("announce " + text);
        public Task<RemoteConfig> GetConfigAsync() => Task.FromResult(RemoteConfig.From(new ServerConfig { AuthKey = Key }));
        public Task SaveConfigAsync(RemoteConfigEdit edit) => Call(edit.ToString());
        public Task<RemoteMap[]> GetMapsAsync() => Task.FromResult<RemoteMap[]>([]);
        public Task<RemoteMod[]> GetModsAsync() => Task.FromResult<RemoteMod[]>([]);
        public Task StartChaseAsync(RemoteChase chase) => Call("chase");
        public Task StopChaseAsync() => Call("stop chase");
        public Task SetBeamJoyGroupAsync(string player, string group) => Call($"group {player} {group}");
    }

    private readonly FakeBackend _backend = new();
    private readonly RemotePairing _pairing = new([], _ => { });
    private RemoteServer _server = null!;
    private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        _server = new RemoteServer(_backend, _pairing);
        await _server.StartAsync(IPAddress.Loopback, 0);
        _http = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new Uri($"http://127.0.0.1:{_server.Port}") };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
    }

    private async Task<HttpResponseMessage> Send(string path, string? json = null, string? token = null, bool header = true, string? host = null, string type = "application/json")
    {
        var m = new HttpRequestMessage(json is null ? HttpMethod.Get : HttpMethod.Post, path);
        if (json is not null) m.Content = new StringContent(json, Encoding.UTF8, type);
        if (header) m.Headers.Add(RemoteServer.HeaderName, "1");
        if (token is not null) m.Headers.Add("Cookie", $"{RemoteServer.CookieName}={token}");
        if (host is not null) m.Headers.Host = host;
        return await _http.SendAsync(m);
    }

    private string PairedToken() => _pairing.Pair(_pairing.NewCode(), "Phone")!;

    [Theory]
    [InlineData("/api/state", null)]
    [InlineData("/api/config", null)]
    [InlineData("/api/maps", null)]
    [InlineData("/api/mods", null)]
    [InlineData("/API/STATE", null)]
    [InlineData("/api/state/", null)]
    [InlineData("/api/server", "{\"text\":\"stop\"}")]
    [InlineData("/api/command", "{\"text\":\"status\"}")]
    [InlineData("/api/kick", "{\"player\":\"a\"}")]
    [InlineData("/api/announce", "{\"text\":\"hi\"}")]
    [InlineData("/api/config", "{\"name\":\"x\"}")]
    [InlineData("/api/chase/start", "{}")]
    [InlineData("/api/chase/stop", "{}")]
    [InlineData("/api/beamjoy/group", "{\"player\":\"a\",\"value\":\"owner\"}")]
    [InlineData("/api/unpair", "{}")]
    public async Task UnpairedDevicesAreRefused(string path, string? json)
    {
        PairedToken(); // someone else being paired makes no difference
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(path, json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(path, json, token: "0123456789")).StatusCode);
        Assert.Empty(_backend.Calls);
    }

    [Fact]
    public async Task PairingSetsAProtectedCookieThatWorksUntilRemoved()
    {
        string code = _pairing.NewCode();
        var res = await Send("/api/pair", $"{{\"code\":\"{code}\"}}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        string cookie = Assert.Single(res.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        string token = cookie.Split(';')[0].Split('=')[1];
        Assert.Equal(HttpStatusCode.OK, (await Send("/api/state", token: token)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/pair", $"{{\"code\":\"{code}\"}}")).StatusCode);

        _pairing.Remove(_pairing.Devices[0].Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("/api/state", token: token)).StatusCode);
    }

    [Fact]
    public async Task OtherWebsitesCannotActAsThePhone()
    {
        string token = PairedToken();
        const string json = "{\"text\":\"stop\"}";
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/server", json, token, header: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/server", json, token, type: "text/plain")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/server", json, token, host: "evil.example")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/", host: "evil.example")).StatusCode);
        Assert.Empty(_backend.Calls);
        Assert.Equal(HttpStatusCode.OK, (await Send("/api/server", json, token)).StatusCode);
        Assert.Equal("stop", Assert.Single(_backend.Calls));
    }

    [Fact]
    public async Task TheAuthKeyIsNeverSentAndCannotBeChanged()
    {
        string token = PairedToken();
        string body = await (await Send("/api/config", token: token)).Content.ReadAsStringAsync();
        Assert.DoesNotContain(Key, body);
        Assert.Contains("\"authKeySet\":true", body);
        await Send("/api/config", "{\"authKey\":\"stolen\",\"resourceFolder\":\"C:/\",\"maxCars\":2}", token);
        string edit = Assert.Single(_backend.Calls);
        Assert.DoesNotContain("stolen", edit);
        Assert.DoesNotContain("C:/", edit);
    }

    [Fact]
    public async Task BadRequestsGetAClearErrorAndDoNothing()
    {
        string token = PairedToken();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("/api/command", "{\"text\":\"lua\"}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send("/api/command", "{\"text\":\"a\\nb\"}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send("/api/command", "not json", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send("/api/config", "{\"port\":\"x\"}", token)).StatusCode);
        Assert.False((await Send("/api/announce", $"{{\"text\":\"{new string('a', 70_000)}\"}}", token)).IsSuccessStatusCode);
        var conflict = await Send("/api/server", "{\"text\":\"start\"}", token);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains("already running", await conflict.Content.ReadAsStringAsync());
        Assert.Empty(_backend.Calls);
    }

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/style.css", "text/css")]
    [InlineData("/icon.png", "image/png")]
    [InlineData("/manifest.webmanifest", "application/manifest+json")]
    public async Task ThePageLoadsWithSecurityHeaders(string path, string type)
    {
        var res = await Send(path);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(type, res.Content.Headers.ContentType!.MediaType);
        Assert.Contains("default-src 'none'", string.Join(';', res.Headers.GetValues("Content-Security-Policy")));
        Assert.True(res.Headers.CacheControl!.NoStore);
    }
}
