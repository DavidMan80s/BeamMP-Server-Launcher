using System.Globalization;
using System.Text.Json;

namespace BeamMPServerLauncher.Services;

/// <summary>A command a mod understands, for the help lists on the Mod controls page.</summary>
/// <param name="Usage">How it's typed, e.g. "/chaseme [minutes] [radius]" or "bj group &lt;name&gt; [group]".</param>
/// <param name="Description">What it does.</param>
/// <param name="Template">
/// Console commands only: the text to send. If it still needs arguments the launcher asks for them
/// in a prompt pre-filled with this text; when null, <see cref="Usage"/> is sent as-is.
/// </param>
public sealed record ModCommand(string Usage, string Description, string? Template = null)
{
    /// <summary>True when the launcher should ask for the rest of the command before sending it.</summary>
    public bool NeedsArguments => Template is not null && Template.EndsWith(' ');

    /// <summary>The text sent (or used to pre-fill the prompt).</summary>
    public string CommandText => Template ?? Usage;
}

/// <summary>Help content for a mod the launcher knows about.</summary>
public sealed record ModGuide
{
    /// <summary>Matches <see cref="LibraryMod.Id"/>.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Paths relative to the Resources folder whose presence means "installed".</summary>
    public required string[] DetectPaths { get; init; }
    /// <summary>Prefix used when announcing a command in chat, e.g. "[Chase Mode]".</summary>
    public required string ChatTag { get; init; }
    public required string Summary { get; init; }
    public ModCommand[] ChatCommands { get; init; } = [];
    public ModCommand[] ConsoleCommands { get; init; } = [];

    public bool IsInstalled(string resourcesRoot) =>
        DetectPaths.Any(p => Directory.Exists(Path.Combine(resourcesRoot, p)) || File.Exists(Path.Combine(resourcesRoot, p)));

    /// <summary>Chat line used by the Announce button.</summary>
    public string Announcement(ModCommand c) => $"{ChatTag} {c.Usage} - {c.Description}";
}

/// <summary>
/// Commands of the known mods, taken from their source code and docs
/// (Chase Mode: Resources/Server/chases/chases.lua and README; BeamJoy Revived: services/*.lua,
/// locales/en-US.json and beamjoy.net/docs). Update when a mod changes its commands.
/// </summary>
public static class ModGuides
{
    public static readonly ModGuide ChaseMode = new()
    {
        Id = "chase-mode",
        Name = "Chase Mode",
        DetectPaths = ["Server/chases"],
        ChatTag = "[Chase Mode]",
        Summary = "One player is the fugitive, everyone else is police. The fugitive is arrested when a police car stays within the arrest " +
                  "radius while they're slow enough, or escapes by staying beyond the evasion radius long enough. Needs at least 2 players.",
        ChatCommands =
        [
            new("/chaseme", "become the fugitive and start a chase (evasion is active straight away)"),
            new("/chaseme <minutes>", "start a chase with a survival phase of that many minutes before evasion starts"),
            new("/chaseme <minutes> <radius>", "as above, with a custom evasion/visibility radius in metres"),
            new("/stopchase", "end the current chase (fugitive only)"),
        ],
    };

    public static readonly ModGuide BeamJoy = new()
    {
        Id = "beamjoy-revived",
        Name = "BeamJoy Revived",
        DetectPaths = ["Server/BeamJoyServer"],
        ChatTag = "[BeamJoy]",
        Summary = "All-in-one plugin with races, derbies, hunter/infected, deliveries, permissions and moderation. Most features are " +
                  "used from its in-game menus; staff can also use the chat commands below. Nobody is owner on a fresh install: " +
                  "set yourself with the Set group button (player must have joined once).",
        ConsoleCommands =
        [
            new("bj help", "show BeamJoy's console commands"),
            new("bj list", "list players with group, vehicles and mute state"),
            new("bj say <message>", "send a message to all players", "bj say "),
            new("bj group <name> [group]", "show or set a player's group (default, vip, mod, admin, owner)", "bj group "),
            new("bj kick <name> [reason]", "kick a player", "bj kick "),
            new("bj ban <name> [reason]", "ban a player", "bj ban "),
            new("bj tempban <name> <seconds> [reason]", "ban a player for a number of seconds", "bj tempban "),
            new("bj mute <name> [reason]", "mute a player", "bj mute "),
            new("bj unmute <name>", "unmute a player", "bj unmute "),
            new("bj whitelist [set|add|remove] [true|false|name]", "show or change the whitelist", "bj whitelist"),
            new("bj map [map_name]", "show or change the current map", "bj map"),
            new("bj env time [dawn|noon|dusk|night]", "show or set the time of day", "bj env time "),
            new("bj env timeplay [true|false]", "show or toggle the day/night cycle", "bj env timeplay"),
            new("bj env timesync [true|false]", "show or toggle time sync", "bj env timesync"),
            new("bj ownerpassword <password>", "set the owner password players redeem with /login", "bj ownerpassword "),
            new("bj staffpassword <password>", "set the staff password players redeem with /login", "bj staffpassword "),
            new("bj plugin [list | install <id>]", "list or install BeamJoy plugins", "bj plugin list"),
            new("bj update [check | channel [release | development]]", "update BeamJoy from GitHub (check only looks)", "bj update check"),
            new("bj stop", "stop the server properly, with a countdown for players"),
        ],
        ChatCommands =
        [
            new("/help", "list the chat commands you can use"),
            new("/login <password>", "become staff or owner with the password set by the server"),
            new("/nickname <name>", "guests only: change your nickname (/nick works too)"),
            new("/race <ready|leave|cancel|retire>", "manage the race you're in"),
            new("/derby <join|leave|ready|cancel>", "join or manage a derby"),
            new("/hunter <join|leave|ready|cancel>", "join or manage a hunter session"),
            new("/infected <join|leave|ready|cancel>", "join or manage an infected session"),
            new("/votemap <map_name|join|cancel>", "start, join or cancel a vote to change map"),
            new("/votekick <player_name|join|cancel>", "start, join or cancel a vote to kick a player"),
            new("/map <map_name>", "staff: switch map"),
            new("/kick <player_name> [reason]", "staff: kick a player"),
            new("/mute <player_name> [reason]", "staff: mute a player"),
            new("/unmute <player_name>", "staff: unmute a player"),
            new("/ban <player_name> [reason]", "staff: ban a player"),
            new("/tempban <player_name> <seconds> [reason]", "staff: temporarily ban a player"),
            new("/unban <exact_player_name>", "staff: unban a player"),
            new("/setgroup <player_name> <group>", "staff: set a player's group"),
            new("/freeze <player_name>", "staff: toggle freeze on a player's vehicle"),
            new("/engine <player_name>", "staff: toggle a player's engine"),
            new("/tp <player_name>", "staff: teleport to a player"),
            new("/tpfrom <player_name>", "staff: bring a player to you"),
            new("/bjupdate [check]", "owner: update BeamJoy"),
        ],
    };

    public static readonly ModGuide[] All = [BeamJoy, ChaseMode];

    public static readonly string[] BeamJoyGroups = ["default", "vip", "mod", "admin", "owner"];
}

/// <summary>Settings for a Chase Mode chase, mirroring its in-game panel (defaults from chases.lua).</summary>
public sealed class ChaseSettings
{
    public int SurvivalMinutes { get; set; }          // 0 = evasion active immediately
    public int EvadeRadius { get; set; } = 300;       // m
    public int PoliceVisibilityRadius { get; set; } = 300; // m
    public int ArrestRadius { get; set; } = 8;        // m
    public int ArrestSpeed { get; set; } = 5;         // km/h
    public int ArrestTime { get; set; } = 8;          // s
    public int EvadeTime { get; set; } = 45;          // s (mod ignores < 10)
    public bool ShowNicknames { get; set; } = true;

    /// <summary>
    /// Lua for the "chases" plugin state. It calls the same function the mod's own UI uses
    /// (chasesStartChaseFromUIFunc), so the chase starts exactly as if the fugitive pressed Start.
    /// </summary>
    public string StartChaseLua(int fugitivePlayerId)
    {
        string json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["survivalTime"] = SurvivalMinutes,
            ["evadeRadius"] = EvadeRadius,
            ["policeVisibilityRadius"] = PoliceVisibilityRadius,
            ["arrestRadius"] = ArrestRadius,
            ["arrestSpeed"] = ArrestSpeed,
            ["arrestTime"] = ArrestTime,
            ["evadeTime"] = EvadeTime,
            ["showNicknames"] = ShowNicknames,
        });
        // JSON from numbers/bools only contains no quotes that need escaping inside a Lua '...' string.
        return $"chasesStartChaseFromUIFunc({fugitivePlayerId.ToString(CultureInfo.InvariantCulture)}, '{json}')";
    }

    /// <summary>endChase is what the mod runs on arrest/escape; "system" marks it as stopped by an admin.</summary>
    public const string StopChaseLua = "endChase('Stopped by the server', 'system')";
    public const string LuaStateId = "chases";
}
