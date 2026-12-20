namespace BeamMPServerLauncher.Services;

/// <summary>Official server tags from https://docs.beammp.com/server/server-maintenance/</summary>
public static class ServerTags
{
    public static readonly (string Group, string[] Tags)[] Groups =
    [
        ("Gameplay", ["Freeroam", "Roleplay", "Economy", "Traffic", "Challenge", "Drift"]),
        ("Racing", ["Racing", "Racing:NASCAR", "Racing:Track", "Racing:Drag", "Racing:Rally", "Touge"]),
        ("Off-roading", ["Offroad", "Crawling", "Rally", "Dakar"]),
        ("Destruction", ["Derby", "Arena"]),
        ("Weather / time", ["Snow/Ice", "Rain", "Night", "Weather"]),
        ("Gamemodes", ["Gamemode", "Gamemode:Racing", "Gamemode:Rally", "Gamemode:Drag", "Gamemode:Derby",
                       "Gamemode:Infection", "Gamemode:Cops-Robbers", "Gamemode:Delivery", "Gamemode:Sumo"]),
        ("Community / events", ["Scenarios", "Events", "Leaderboard"]),
        ("Mods", ["Modded", "Mod:BeamPaint", "Mod:BeamJoy", "Mod:CEI"]),
        ("Languages", ["Lang:English", "Lang:Russian", "Lang:French", "Lang:Spanish", "Lang:Portuguese",
                       "Lang:German", "Lang:Polish", "Lang:Arabic"]),
        ("Other", ["Vanilla", "Moderated", "Mature/18+"]),
    ];

    public static IEnumerable<string> All => Groups.SelectMany(g => g.Tags);

    public static List<string> Split(string tags) =>
        tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public static string Join(IEnumerable<string> tags) => string.Join(',', tags);
}
