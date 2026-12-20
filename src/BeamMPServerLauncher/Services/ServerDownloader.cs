using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// Fetches the official Windows build of BeamMP-Server from its GitHub releases
/// (https://github.com/BeamMP/BeamMP-Server/releases). Nothing is bundled with
/// this app; the download only happens when the user asks for it.
/// </summary>
public sealed class ServerDownloader
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/BeamMP/BeamMP-Server/releases/latest";
    public const string ReleasesPageUrl = "https://github.com/BeamMP/BeamMP-Server/releases";
    public const string VcRedistUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // GitHub's API requires a User-Agent. Deliberately generic: no user details are sent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BeamMPServerLauncher");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public sealed record ReleaseInfo(string Version, string DownloadUrl, long Size, string PageUrl);

    public async Task<ReleaseInfo> GetLatestAsync(CancellationToken ct = default)
    {
        var release = await Http.GetFromJsonAsync<GitHubRelease>(LatestReleaseUrl, ct)
                      ?? throw new InvalidOperationException("GitHub returned an empty response.");
        var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(ServerProcess.ExeName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"The latest release ({release.TagName}) has no {ServerProcess.ExeName}.");
        return new ReleaseInfo(release.TagName.TrimStart('v'), asset.BrowserDownloadUrl, asset.Size, release.HtmlUrl);
    }

    /// <summary>Downloads the exe into <paramref name="serverFolder"/>, keeping the old one as .old.</summary>
    public async Task DownloadAsync(ReleaseInfo release, string serverFolder, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(serverFolder);
        string target = Path.Combine(serverFolder, ServerProcess.ExeName);
        string tmp = target + ".download";

        using (var response = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? release.Size;
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var file = File.Create(tmp);
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await source.ReadAsync(buffer, ct)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (total > 0) progress?.Report((double)read / total);
            }
        }

        if (new FileInfo(tmp).Length != release.Size && release.Size > 0)
        {
            File.Delete(tmp);
            throw new IOException("The download was incomplete. Please try again.");
        }

        if (File.Exists(target))
            File.Replace(tmp, target, target + ".old", ignoreMetadataErrors: true);
        else
            File.Move(tmp, target);
    }

    /// <summary>Runs "BeamMP-Server.exe --version" and returns e.g. "3.9.3", or null.</summary>
    public static async Task<string?> GetInstalledVersionAsync(string serverFolder)
    {
        string exe = Path.Combine(serverFolder, ServerProcess.ExeName);
        if (!File.Exists(exe)) return null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "--version")
            {
                WorkingDirectory = serverFolder,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            if (p is null) return null;
            string output = await p.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await p.WaitForExitAsync(cts.Token);
            var m = System.Text.RegularExpressions.Regex.Match(output, @"v?(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool IsNewer(string latest, string? installed) =>
        installed is null ||
        (Version.TryParse(latest, out var l) && Version.TryParse(installed, out var i) && l > i);

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
        [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = ReleasesPageUrl;
        [JsonPropertyName("assets")] public List<GitHubAsset> Assets { get; set; } = [];
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = "";
    }
}
