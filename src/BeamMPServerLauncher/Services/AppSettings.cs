using System.Text.Json;

namespace BeamMPServerLauncher.Services;

/// <summary>
/// Launcher preferences, stored as JSON in %LOCALAPPDATA%\BeamMPServerLauncher\settings.json.
/// (The app is unpackaged, so Windows.Storage.ApplicationData is not available.)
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

    /// <summary>Set BEAMMP_LAUNCHER_DATA_DIR to keep settings elsewhere, e.g. to test without touching the real ones.</summary>
    private static readonly string Folder =
        Environment.GetEnvironmentVariable("BEAMMP_LAUNCHER_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamMPServerLauncher");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupt or unreadable settings: start fresh rather than crash.
        }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
    }
}
