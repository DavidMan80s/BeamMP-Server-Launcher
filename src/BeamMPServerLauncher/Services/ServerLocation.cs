namespace BeamMPServerLauncher.Services;

/// <summary>Where a BeamMP server should live, and which folders to steer people away from.</summary>
public static class ServerLocation
{
    /// <summary>
    /// A folder of its own in the user's profile: no admin rights needed, not synced by OneDrive, easy to find, and
    /// outside AppData, which Windows can redirect for Store apps and delete when the app is uninstalled.
    /// </summary>
    public static string Recommended =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "BeamMP-Server");

    /// <summary>Why <paramref name="folder"/> is a bad place for a server, or null if it's fine.</summary>
    public static string? Problem(string folder)
    {
        string path;
        try { path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return "That isn't a valid folder."; }

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
            return "That's a network folder. Use a folder on this PC.";
        if (string.Equals(path, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path) ?? ""), StringComparison.OrdinalIgnoreCase))
            return "That's a whole drive. Use a folder of its own, because the server keeps several files next to it.";
        if (Special(Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86))
            return "Windows protects that folder, so the server couldn't save its settings or logs there.";
        if (Special(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData))
            return "That's a hidden app-data folder, which Windows can clear when apps are removed.";
        if (new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Any(v => IsInside(path, Environment.GetEnvironmentVariable(v))))
            return "OneDrive syncs that folder. Syncing can lock the server's files, and would upload your AuthKey.";
        if (File.Exists(Path.Combine(path, "BeamNG.drive.exe")))
            return "That's the BeamNG.drive game folder. Keep the server in a folder of its own.";
        return null;

        bool Special(params Environment.SpecialFolder[] folders) => folders.Any(f => IsInside(path, Environment.GetFolderPath(f)));
    }

    private static bool IsInside(string path, string? parent)
    {
        if (string.IsNullOrEmpty(parent)) return false;
        parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        return path.Equals(parent, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
