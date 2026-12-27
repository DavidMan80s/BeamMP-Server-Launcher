using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// Launcher preferences, stored as JSON in %LOCALAPPDATA%\BeamMPServerLauncher\settings.json, away from the exe so
/// replacing or updating the launcher keeps them. The previous version is kept as settings.json.bak and used if the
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
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamMPServerLauncher");

    private string _folder = DefaultFolder;

    public static AppSettings Load(string? folder = null)
    {
        folder ??= DefaultFolder;
        string path = Path.Combine(folder, FileName);
        var settings = Read(path) ?? Read(path + ".bak") ?? new AppSettings();
        settings._folder = folder;
        settings.RemoteDevices ??= [];
        settings.Theme ??= "Default";
        settings.RemoteBindAddress ??= "0.0.0.0";
        return settings;
    }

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
