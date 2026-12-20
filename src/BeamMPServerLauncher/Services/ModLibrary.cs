using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace BeamMPServerLauncher.Services;

/// <summary>A third-party BeamMP mod the launcher can fetch from its author's GitHub releases.</summary>
public sealed record LibraryMod
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Author { get; init; }
    public required string AuthorUrl { get; init; }
    /// <summary>Extra credit line, e.g. who the project was forked from.</summary>
    public string? Credits { get; init; }
    public required string Description { get; init; }
    /// <summary>"owner/repo" on GitHub.</summary>
    public required string Repository { get; init; }
    /// <summary>Regex matched against release asset names to pick the download.</summary>
    public required string AssetPattern { get; init; }
    public required string License { get; init; }
    public string? LicenseNote { get; init; }
    public string? DocsUrl { get; init; }
    /// <summary>Shown after a successful install (first-run steps, commands...).</summary>
    public string? AfterInstall { get; init; }

    public string RepositoryUrl => $"https://github.com/{Repository}";
    public string ReleasesUrl => $"{RepositoryUrl}/releases";
}

/// <summary>What the launcher installed for one library mod, so it can update or uninstall it later.</summary>
public sealed class InstalledLibraryMod
{
    public string Version { get; set; } = "";
    public DateTime InstalledAt { get; set; }
    /// <summary>Top-level items relative to the Resources folder, e.g. "Client/BJ.zip", "Server/BeamJoyServer".</summary>
    public List<string> Items { get; set; } = [];
}

/// <summary>
/// The curated list of mods offered on the "Get mods" page, plus the installer.
/// Nothing here is bundled with the app: each mod is downloaded from its author's own
/// GitHub release when the user clicks Install. See docs/DECISIONS.md and CREDITS.md.
/// </summary>
public static class ModLibrary
{
    public static readonly LibraryMod[] Mods =
    [
        new()
        {
            Id = "beamjoy-revived",
            Name = "BeamJoy Revived",
            Author = "foodcache3",
            AuthorUrl = "https://github.com/foodcache3",
            Credits = "Continuation of BeamJoy Sandbox by my-name-is-samael (github.com/my-name-is-samael/BeamJoy-sandbox).",
            Description = "All-in-one server plugin: races, derbies, hunter and infected modes, deliveries and bus routes, drift and drag, " +
                          "pit stops, permissions, moderation and Discord integration. Players get the client part automatically.",
            Repository = "foodcache3/BeamJoy-Revived",
            AssetPattern = @"^BeamJoy-Revived-.*\.zip$",
            License = "GPL-3.0",
            LicenseNote = "The repository's LICENSE file is GPL-3.0 (the project website mentions MIT).",
            DocsUrl = "https://beamjoy.net/docs/",
            AfterInstall =
                "Restart the server to load BeamJoy.\n\n" +
                "Nobody has admin rights on a fresh install. With you connected to the server, run this in the Dashboard console:\n" +
                "    bj group <YourPlayerName> owner\n\n" +
                "Not compatible with other BeamJoy versions: remove any older BeamJoy plugin first. Full guide: beamjoy.net/docs/first-boot/",
        },
        new()
        {
            Id = "chase-mode",
            Name = "Chase Mode",
            Author = "NikolasSnorkell",
            AuthorUrl = "https://github.com/NikolasSnorkell",
            Description = "Police-chase game mode: one player becomes the fugitive and everyone else hunts them down, with an in-game UI.",
            Repository = "NikolasSnorkell/BeamMP_Chase_Mode",
            AssetPattern = @"\.zip$",
            License = "No licence declared",
            LicenseNote = "The author hasn't published a licence, so all rights stay with them. The launcher only downloads it from the author's own release.",
            DocsUrl = "https://github.com/NikolasSnorkell/BeamMP_Chase_Mode#readme",
            AfterInstall =
                "Restart the server to load Chase Mode.\n\n" +
                "In game chat:\n" +
                "    /chaseme [minutes] [radius]   become the fugitive\n" +
                "    /stopchase                     end your chase",
        },
    ];

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BeamMPServerLauncher"); // generic, no user details
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public sealed record Release(string Version, string AssetName, string DownloadUrl, long Size, string PageUrl);

    public static async Task<Release> GetLatestReleaseAsync(LibraryMod mod, CancellationToken ct = default)
    {
        var release = await Http.GetFromJsonAsync<GitHubRelease>($"https://api.github.com/repos/{mod.Repository}/releases/latest", ct)
                      ?? throw new InvalidOperationException("GitHub returned an empty response.");
        var regex = new Regex(mod.AssetPattern, RegexOptions.IgnoreCase);
        var asset = release.Assets.FirstOrDefault(a => regex.IsMatch(a.Name))
                    ?? throw new InvalidOperationException($"The latest {mod.Name} release ({release.TagName}) has no downloadable zip.");
        return new Release(release.TagName.TrimStart('v', 'V'), asset.Name, asset.BrowserDownloadUrl, asset.Size, release.HtmlUrl);
    }

    // ------------------------------------------------------------ install records

    private const string RecordFile = "launcher-mods.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Install records live next to the Resources folder they describe.</summary>
    public static Dictionary<string, InstalledLibraryMod> LoadRecords(string resourcesRoot)
    {
        string path = Path.Combine(resourcesRoot, RecordFile);
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Dictionary<string, InstalledLibraryMod>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return [];
    }

    private static void SaveRecords(string resourcesRoot, Dictionary<string, InstalledLibraryMod> records)
    {
        Directory.CreateDirectory(resourcesRoot);
        File.WriteAllText(Path.Combine(resourcesRoot, RecordFile), JsonSerializer.Serialize(records, JsonOptions));
    }

    // ------------------------------------------------------------ install / uninstall

    /// <summary>Downloads the release zip and unpacks it into the Resources folder.</summary>
    public static async Task<InstalledLibraryMod> InstallAsync(LibraryMod mod, Release release, string resourcesRoot,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"BeamMPServerLauncher-{mod.Id}-{Guid.NewGuid():N}.zip");
        try
        {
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
            if (release.Size > 0 && new FileInfo(tmp).Length != release.Size)
                throw new IOException("The download was incomplete. Please try again.");

            var items = await Task.Run(() => ExtractRelease(tmp, resourcesRoot), ct);
            var record = new InstalledLibraryMod { Version = release.Version, InstalledAt = DateTime.Now, Items = items };
            var records = LoadRecords(resourcesRoot);
            records[mod.Id] = record;
            SaveRecords(resourcesRoot, records);
            return record;
        }
        finally
        {
            try { File.Delete(tmp); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Maps a release zip onto the BeamMP Resources layout:
    ///   Client/**            -> Resources/Client/**
    ///   Server/&lt;plugin&gt;/**   -> Resources/Server/&lt;plugin&gt;/**
    ///   *.zip at the root    -> Resources/Client/   (some mods ship the client zip at the top level)
    /// A single wrapping folder (e.g. "Resources/" or "MyMod-1.0/") is unwrapped first.
    /// Anything else (READMEs, release notes) is skipped. Existing files are overwritten,
    /// but nothing else is deleted, so plugin data folders survive updates.
    /// Returns the top-level items written, relative to <paramref name="resourcesRoot"/>.
    /// </summary>
    internal static List<string> ExtractRelease(string zipPath, string resourcesRoot)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var files = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
        string prefix = FindWrapperPrefix(files.Select(e => Normalize(e.FullName)).ToList());

        string root = Path.GetFullPath(resourcesRoot);
        var plan = new List<(ZipArchiveEntry Entry, string Relative, string TopItem)>();
        foreach (var entry in files)
        {
            string path = Normalize(entry.FullName);
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) continue;
            path = path[prefix.Length..];
            var parts = path.Split('/');

            string? relative = null, top = null;
            if (parts.Length >= 2 && parts[0].Equals("Client", StringComparison.OrdinalIgnoreCase))
            {
                relative = "Client/" + string.Join('/', parts[1..]);
                top = "Client/" + parts[1];
            }
            else if (parts.Length >= 3 && parts[0].Equals("Server", StringComparison.OrdinalIgnoreCase))
            {
                relative = "Server/" + string.Join('/', parts[1..]);
                top = "Server/" + parts[1];
            }
            else if (parts.Length == 1 && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                relative = top = "Client/" + parts[0];
            }
            if (relative is null) continue;

            // Zip-slip guard: never write outside the Resources folder.
            string dest = Path.GetFullPath(Path.Combine(root, relative));
            if (!dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"The archive contains an unsafe path: {entry.FullName}");
            plan.Add((entry, dest, top!));
        }

        if (plan.Count == 0)
            throw new InvalidDataException("The download doesn't contain any BeamMP Client or Server files.");

        foreach (var (entry, dest, _) in plan)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }
        return plan.Select(p => p.TopItem).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    /// <summary>Returns "X/" when every file sits in one folder that isn't Client or Server itself.</summary>
    private static string FindWrapperPrefix(List<string> paths)
    {
        string prefix = "";
        for (int depth = 0; depth < 3; depth++)
        {
            var firsts = paths.Select(p => p[prefix.Length..]).Select(p => p.Contains('/') ? p[..p.IndexOf('/')] : null).ToList();
            if (firsts.Any(f => f is null)) break; // a file at this level
            var distinct = firsts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinct.Count != 1 || distinct[0]!.Equals("Client", StringComparison.OrdinalIgnoreCase)
                                    || distinct[0]!.Equals("Server", StringComparison.OrdinalIgnoreCase))
                break;
            prefix += distinct[0] + "/";
        }
        return prefix;
    }

    /// <summary>Moves everything the launcher installed for this mod to the Recycle Bin.</summary>
    public static void Uninstall(LibraryMod mod, string resourcesRoot)
    {
        var records = LoadRecords(resourcesRoot);
        if (!records.TryGetValue(mod.Id, out var record)) return;
        foreach (string item in record.Items)
        {
            string full = Path.GetFullPath(Path.Combine(resourcesRoot, item));
            if (!full.StartsWith(Path.GetFullPath(resourcesRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                continue;
            if (File.Exists(full) || Directory.Exists(full)) RecycleBin.Send(full);
        }
        records.Remove(mod.Id);
        SaveRecords(resourcesRoot, records);
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
        [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = "";
        [JsonPropertyName("assets")] public List<GitHubAsset> Assets { get; set; } = [];
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = "";
    }
}
