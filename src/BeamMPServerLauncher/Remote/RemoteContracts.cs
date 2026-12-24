using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Remote;

/// <summary>
/// What a paired phone can do. <see cref="RemoteServer"/> handles HTTP and access control and calls this;
/// the app's implementation is <see cref="AppRemoteBackend"/>. Tests use a fake.
/// </summary>
public interface IRemoteBackend
{
    /// <param name="epoch">Console epoch the phone last saw (0 = none).</param>
    /// <param name="after">Last console line number the phone has.</param>
    Task<RemoteState> GetStateAsync(long epoch, long after);
    Task ServerActionAsync(string action);
    Task CommandAsync(string command);
    Task KickAsync(string player, string? reason);
    Task AnnounceAsync(string text);
    Task<RemoteConfig> GetConfigAsync();
    Task SaveConfigAsync(RemoteConfigEdit edit);
    Task<RemoteMap[]> GetMapsAsync();
    Task<RemoteMod[]> GetModsAsync();
    Task StartChaseAsync(RemoteChase chase);
    Task StopChaseAsync();
    Task SetBeamJoyGroupAsync(string player, string group);
}

/// <summary>A problem the phone should show to the user as-is.</summary>
public sealed class RemoteException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed record RemotePlayer(int Id, string Name);
public sealed record RemoteLine(long N, string Text, string Kind);
public sealed record RemoteConsole(long Epoch, bool Reset, RemoteLine[] Lines);

public sealed record RemoteState(
    string State, long UptimeSeconds, bool HasServer, bool HasConfig, string? Name, string? Map, string? MapName,
    int Port, int MaxPlayers, bool Private, RemotePlayer[] Players, RemoteConsole Console);

public sealed record RemoteMap(string Value, string Name, bool IsMod, bool IsCurrent);
public sealed record RemoteModCommand(string Usage, string Description, string Text, bool NeedsArguments);
public sealed record RemoteMod(string Id, string Name, string Summary, RemoteModCommand[] ChatCommands, RemoteModCommand[] ConsoleCommands, string[] Groups);
public sealed record RemoteTagGroup(string Group, string[] Tags);

/// <summary>Editable settings. The AuthKey itself is never included, only whether one is set.</summary>
public sealed record RemoteConfig(
    bool AuthKeySet, string Name, string Description, string Tags, string Map, bool Private, bool AllowGuests,
    int MaxPlayers, int MaxCars, int Port, bool InformationPacket, bool LogChat, bool Debug, bool ImScaredOfUpdates,
    string UpdateReminderTime, RemoteTagGroup[] TagGroups)
{
    public static RemoteConfig From(ServerConfig c) => new(
        !string.IsNullOrWhiteSpace(c.AuthKey), c.Name, c.Description, c.Tags, c.Map, c.Private, c.AllowGuests,
        c.MaxPlayers, c.MaxCars, c.Port, c.InformationPacket, c.LogChat, c.Debug, c.ImScaredOfUpdates,
        c.UpdateReminderTime, ServerTags.Groups.Select(g => new RemoteTagGroup(g.Group, g.Tags)).ToArray());
}

/// <summary>
/// Changed settings from the phone; null means "leave alone". AuthKey, ResourceFolder and IP are deliberately
/// missing: they can only be changed on the PC, and unknown JSON fields are ignored.
/// </summary>
public sealed record RemoteConfigEdit
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? Tags { get; init; }
    public string? Map { get; init; }
    public bool? Private { get; init; }
    public bool? AllowGuests { get; init; }
    public int? MaxPlayers { get; init; }
    public int? MaxCars { get; init; }
    public int? Port { get; init; }
    public bool? InformationPacket { get; init; }
    public bool? LogChat { get; init; }
    public bool? Debug { get; init; }
    public bool? ImScaredOfUpdates { get; init; }
    public string? UpdateReminderTime { get; init; }

    /// <summary>
    /// Applies the edit to a freshly loaded config. Throws if it introduces a problem; problems that were
    /// already in the file don't block an unrelated change.
    /// </summary>
    public void ApplyTo(ServerConfig c)
    {
        var before = c.Validate();
        if (Name is not null) c.Name = RemoteText.Line(Name, ServerConfig.NameMaxLength, "Name");
        if (Description is not null) c.Description = Description.ReplaceLineEndings("\n");
        if (Tags is not null) c.Tags = ServerTags.Join(ServerTags.Split(RemoteText.Line(Tags, 1000, "Tags")));
        if (Map is not null) c.Map = RemoteText.Line(Map, 1000, "Map");
        c.Private = Private ?? c.Private;
        c.AllowGuests = AllowGuests ?? c.AllowGuests;
        c.MaxPlayers = MaxPlayers ?? c.MaxPlayers;
        c.MaxCars = MaxCars ?? c.MaxCars;
        c.Port = Port ?? c.Port;
        c.InformationPacket = InformationPacket ?? c.InformationPacket;
        c.LogChat = LogChat ?? c.LogChat;
        c.Debug = Debug ?? c.Debug;
        c.ImScaredOfUpdates = ImScaredOfUpdates ?? c.ImScaredOfUpdates;
        if (UpdateReminderTime is not null) c.UpdateReminderTime = RemoteText.Line(UpdateReminderTime, 20, "Update reminder time");
        var added = c.Validate().Except(before).ToArray();
        if (added.Length > 0) throw new RemoteException(string.Join(" ", added));
    }
}

public sealed record RemoteChase
{
    public int PlayerId { get; init; }
    public int SurvivalMinutes { get; init; }
    public int EvadeRadius { get; init; } = 300;
    public int PoliceVisibilityRadius { get; init; } = 300;
    public int ArrestRadius { get; init; } = 8;
    public int ArrestSpeed { get; init; } = 5;
    public int ArrestTime { get; init; } = 8;
    public int EvadeTime { get; init; } = 45;
    public bool ShowNicknames { get; init; } = true;

    public ChaseSettings ToSettings()
    {
        // Same limits as the Mod controls page.
        static int In(int v, int min, string what) =>
            v >= min && v <= 100000 ? v : throw new RemoteException($"{what} must be between {min} and 100000.");
        return new ChaseSettings
        {
            SurvivalMinutes = In(SurvivalMinutes, 0, "Survival time"),
            EvadeRadius = In(EvadeRadius, 1, "Evasion radius"),
            PoliceVisibilityRadius = In(PoliceVisibilityRadius, 1, "Police visibility"),
            ArrestRadius = In(ArrestRadius, 0, "Arrest radius"),
            ArrestSpeed = In(ArrestSpeed, 0, "Arrest speed"),
            ArrestTime = In(ArrestTime, 1, "Arrest time"),
            EvadeTime = In(EvadeTime, 10, "Evasion time"),
            ShowNicknames = ShowNicknames,
        };
    }
}

public static class RemoteText
{
    /// <summary>One trimmed line. Control characters are refused, so a value can't smuggle in a second command.</summary>
    public static string Line(string? text, int max, string what)
    {
        text = (text ?? "").Trim();
        if (text.Length > max) throw new RemoteException($"{what} is longer than {max} characters.");
        if (text.Any(ch => char.IsControl(ch) || ch is '\u2028' or '\u2029')) throw new RemoteException($"{what} must be a single line.");
        return text;
    }

    public static string Required(string? text, int max, string what)
    {
        text = Line(text, max, what);
        return text.Length > 0 ? text : throw new RemoteException($"{what} is empty.");
    }

    /// <summary>
    /// Console command typed on the phone. "lua" is refused: server Lua can run programs on this PC, which is
    /// far more than managing the game server.
    /// </summary>
    public static string Command(string? text)
    {
        text = Required(text, 500, "Command");
        string first = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0];
        if (first.Equals("lua", StringComparison.OrdinalIgnoreCase))
            throw new RemoteException("The lua console is only available on the PC.", 403);
        return text;
    }
}

/// <summary>Recent console lines, numbered so a phone can ask for only what it hasn't seen. Not thread-safe.</summary>
public sealed class RemoteConsoleLog(int capacity = 500)
{
    private readonly Queue<RemoteLine> _lines = new();
    private long _next = 1;
    private long _epoch = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

    public void Add(string text, string kind)
    {
        _lines.Enqueue(new RemoteLine(_next++, text.Length > 2000 ? text[..2000] + "…" : text, kind));
        while (_lines.Count > capacity) _lines.Dequeue();
    }

    public void Clear()
    {
        _lines.Clear();
        _next = 1;
        _epoch++;
    }

    /// <summary>Lines after <paramref name="after"/>, with <paramref name="secret"/> (the AuthKey) masked.</summary>
    public RemoteConsole Read(long epoch, long after, string? secret)
    {
        bool reset = epoch != _epoch;
        var lines = _lines.Where(l => reset || l.N > after);
        if (secret is { Length: >= 8 })
            lines = lines.Select(l => l with { Text = l.Text.Replace(secret, "••••••••", StringComparison.OrdinalIgnoreCase) });
        return new RemoteConsole(_epoch, reset, lines.ToArray());
    }
}
