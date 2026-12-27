using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// Launcher preferences, stored as JSON in %LOCALAPPDATA%\BeamMPServerLauncher\settings.json, away from the exe so
/// replacing or updating the launcher keeps them. The Store version uses its package's LocalState folder instead, which
/// Windows keeps across updates, and starts with a copy of the exe version's settings if there are any. The previous version is kept as settings.json.bak and used if the
/// main file is damaged. Settings must stay readable across versions: add properties, don't rename or repurpose them.
/// </summary>
public sealed class AppSettings
{
    public string? ServerFolder { get; set; }
    public bool ConfirmExitWhileRunning { get; set; } = true;
    public bool AutoRestartOnCrash { get; set; }
    public int ConsoleMaxLines { get; set; } = 2000;
    public string Theme { get; set; } = "Default"; // Default | Light | Dark
    /// <summary>Mask the public IP on the Dashboard (handy when streaming).</summary>
    public bool HidePublicIp { get; set; }

    // Phone control (off by default)
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 8080;
    /// <summary>Which of this PC's addresses to answer on. 0.0.0.0 = all. Not shown in the UI.</summary>
    public string RemoteBindAddress { get; set; } = "0.0.0.0";
    public List<Remote.RemoteDevice> RemoteDevices { get; set; } = [];

    /// <summary>Settings written by a newer version, kept so that going back and forth loses nothing.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Unknown { get; set; }

    private const string FileName = "settings.json";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Set BEAMMP_LAUNCHER_DATA_DIR to keep settings elsewhere, e.g. to test without touching the real ones.</summary>
    public static string DefaultFolder { get; } =
        Environment.GetEnvironmentVariable("BEAMMP_LAUNCHER_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : PackageFamilyName() is { } package
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", package, "LocalState")
                : ExeFolder;

    /// <summary>Where the plain exe version keeps its settings.</summary>
    private static string ExeFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamMPServerLauncher");

    private string _folder = DefaultFolder;

    public static AppSettings Load(string? folder = null)
    {
        if (folder is null)
        {
            folder = DefaultFolder;
            if (PackageFamilyName() is not null) CopyIfNew(ExeFolder, folder);
        }
        string path = Path.Combine(folder, FileName);
        var settings = Read(path) ?? Read(path + ".bak") ?? new AppSettings();
        settings._folder = folder;
        settings.RemoteDevices ??= [];
        settings.Theme ??= "Default";
        settings.RemoteBindAddress ??= "0.0.0.0";
        return settings;
    }

    /// <summary>Copies another version's settings into <paramref name="to"/>, unless it already has its own.</summary>
    public static void CopyIfNew(string from, string to)
    {
        string source = Path.Combine(from, FileName), target = Path.Combine(to, FileName);
        try
        {
            if (File.Exists(target) || File.Exists(target + ".bak") || Read(source) is null) return;
            Directory.CreateDirectory(to);
            File.Copy(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Start with defaults instead.
        }
    }

    /// <summary>Set when running as an installed (Store) package, null for the plain exe.</summary>
    private static string? PackageFamilyName()
    {
        uint length = 256;
        var name = new char[length];
        return GetCurrentPackageFamilyName(ref length, name) == 0 ? new string(name, 0, (int)length - 1) : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFamilyName(ref uint length, [Out] char[] name);

    private static AppSettings? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // damaged or unreadable: fall back rather than crash
        }
    }

    /// <summary>Writes a new file and swaps it in, so a crash or power cut can't leave half a settings file.</summary>
    public void Save()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, FileName), tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
        // Don't let a damaged file replace a good backup.
        if (Read(path) is not null) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
        else File.Move(tmp, path, overwrite: true);
        if (!File.Exists(path + ".bak")) File.Copy(path, path + ".bak"); // so even the first save is protected
    }
}
