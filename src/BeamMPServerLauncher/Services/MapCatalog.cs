using System.IO.Compression;

namespace BeamMPServerLauncher.Services;

public sealed record MapInfo(string FolderName, string DisplayName, bool IsModMap, string? SourceZip = null)
{
    public string ConfigValue => $"/levels/{FolderName}/info.json";
    public string Source => IsModMap ? $"Mod: {Path.GetFileName(SourceZip)}" : "BeamNG.drive (built in)";

    /// <summary>Extracts the level folder name from a Map value like /levels/italy/info.json.</summary>
    public static string? FolderFromConfigValue(string mapValue)
    {
        var parts = mapValue.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "levels" ? parts[1] : null;
    }
}

public static class MapCatalog
{
    /// <summary>Vanilla levels listed at https://docs.beammp.com/server/server-maintenance/</summary>
    public static readonly MapInfo[] BuiltIn =
    [
        new("gridmap_v2", "Grid Map v2", false),
        new("automation_test_track", "Automation Test Track", false),
        new("derby", "Derby Arenas", false),
        new("driver_training", "Driver Training", false),
        new("east_coast_usa", "East Coast, USA", false),
        new("hirochi_raceway", "Hirochi Raceway", false),
        new("industrial", "Industrial Site", false),
        new("italy", "Italy", false),
        new("johnson_valley", "Johnson Valley", false),
        new("jungle_rock_island", "Jungle Rock Island", false),
        new("small_island", "Small Island, USA", false),
        new("smallgrid", "Small Grid", false),
        new("snowy_mountain", "Snowy Mountain", false),
        new("utah", "Utah, USA", false),
        new("west_coast_usa", "West Coast, USA", false),
    ];

    /// <summary>
    /// Looks inside each client mod zip for levels/&lt;name&gt;/ folders, so map mods can be
    /// picked from a list instead of typing the path by hand.
    /// </summary>
    public static List<MapInfo> ScanModMaps(string clientModsFolder)
    {
        var result = new List<MapInfo>();
        if (!Directory.Exists(clientModsFolder)) return result;

        foreach (string zip in Directory.EnumerateFiles(clientModsFolder, "*.zip"))
        {
            try
            {
                using var archive = ZipFile.OpenRead(zip);
                var levels = archive.Entries
                    .Select(e => e.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
                    .Where(p => p.Length >= 2 && p[0].Equals("levels", StringComparison.OrdinalIgnoreCase))
                    .Select(p => p[1])
                    .Distinct(StringComparer.OrdinalIgnoreCase);
                foreach (string level in levels)
                    result.Add(new MapInfo(level, Prettify(level), true, zip));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // Not a readable zip; ignore it here, the Mods page shows it anyway.
            }
        }
        return result;
    }

    private static string Prettify(string folder) =>
        string.Join(' ', folder.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
}
