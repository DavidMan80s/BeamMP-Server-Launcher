using System.Collections.Specialized;
using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Remote;

/// <summary>Connects the phone page to <see cref="AppState"/>. Every call is run on the UI thread, like a button click.</summary>
public sealed class AppRemoteBackend : IRemoteBackend
{
    private readonly AppState _state;
    private readonly RemoteConsoleLog _log = new();

    public AppRemoteBackend(AppState state)
    {
        _state = state;
        foreach (var line in state.ConsoleLines) _log.Add(line.Text, line.Kind.ToString());
        state.ConsoleLines.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) _log.Clear();
            else if (e.Action == NotifyCollectionChangedAction.Add)
                foreach (ConsoleLine line in e.NewItems!) _log.Add(line.Text, line.Kind.ToString());
        };
    }

    public Task<RemoteState> GetStateAsync(long epoch, long after) => _state.OnUiAsync(() =>
    {
        var c = _state.Config;
        string? folder = c is null ? null : MapInfo.FolderFromConfigValue(c.Map);
        return new RemoteState(
            _state.ServerState.ToString(),
            _state.Server.StartedAt is { } t ? (long)(DateTime.Now - t).TotalSeconds : 0,
            _state.HasServerExe, c is not null, c?.Name, c?.Map,
            MapCatalog.BuiltIn.FirstOrDefault(m => m.FolderName == folder)?.DisplayName ?? folder,
            c?.Port ?? 0, c?.MaxPlayers ?? 0, c?.Private ?? false,
            _state.Players.Select(p => new RemotePlayer(p.Id, p.Name)).ToArray(),
            _log.Read(epoch, after, c?.AuthKey));
    });

    public Task ServerActionAsync(string action) => _state.OnUiAsync(() =>
    {
        var s = _state.ServerState;
        switch (action)
        {
            case "start":
                if (s != ServerState.Stopped) throw new RemoteException("The server is already running.", 409);
                Try(_state.StartServer);
                break;
            case "stop":
                if (s is not (ServerState.Running or ServerState.Starting)) throw new RemoteException("The server isn't running.", 409);
                _ = InBackground(_state.StopServerAsync);
                break;
            case "restart":
                if (s != ServerState.Running) throw new RemoteException("The server isn't running.", 409);
                _ = InBackground(_state.RestartServerAsync);
                break;
            case "kill":
                if (s == ServerState.Stopped) throw new RemoteException("The server isn't running.", 409);
                _state.KillServer();
                break;
            default:
                throw new RemoteException("Unknown action.");
        }
    });

    public Task CommandAsync(string command) =>
        // "exit" typed as a plain command would look like a crash and could trigger the automatic restart.
        command.Equals("exit", StringComparison.OrdinalIgnoreCase)
            ? ServerActionAsync("stop")
            : WhileRunning(() => _state.SendCommand(command));

    public Task KickAsync(string player, string? reason) => WhileRunning(() =>
    {
        if (_state.Players.All(p => p.Name != player)) throw new RemoteException($"{player} isn't online.", 409);
        _state.SendCommand($"kick {player} {reason}".TrimEnd());
    });

    public Task AnnounceAsync(string text) => WhileRunning(() => _state.Announce(text));

    public Task<RemoteConfig> GetConfigAsync() => _state.OnUiAsync(() => RemoteConfig.From(LoadConfig()));

    public Task SaveConfigAsync(RemoteConfigEdit edit) => _state.OnUiAsync(() =>
    {
        // Work on a fresh copy of the file, so a rejected edit never touches the shared config.
        var c = LoadConfig();
        edit.ApplyTo(c);
        Try(() => c.Save(_state.ConfigPath!));
        _state.ReloadConfig();
    });

    public async Task<RemoteMap[]> GetMapsAsync()
    {
        var (current, client) = await _state.OnUiAsync(() =>
            (_state.Config?.Map, _state.ResourcesRoot is { } r ? Path.Combine(r, "Client") : null));
        var mods = client is null ? [] : await Task.Run(() => MapCatalog.ScanModMaps(client));
        return MapCatalog.BuiltIn.Concat(mods)
            .Select(m => new RemoteMap(m.ConfigValue, m.DisplayName, m.IsModMap, m.ConfigValue == current)).ToArray();
    }

    public Task<RemoteMod[]> GetModsAsync() => _state.OnUiAsync(() =>
    {
        if (_state.ResourcesRoot is not { } root) return [];
        return ModGuides.All.Where(g => g.IsInstalled(root)).Select(g => new RemoteMod(
            g.Id, g.Name, g.Summary,
            g.ChatCommands.Select(c => new RemoteModCommand(c.Usage, c.Description, g.Announcement(c), false)).ToArray(),
            g.ConsoleCommands.Select(c => new RemoteModCommand(c.Usage, c.Description, c.CommandText, c.NeedsArguments)).ToArray(),
            g == ModGuides.BeamJoy ? ModGuides.BeamJoyGroups : [])).ToArray();
    });

    public Task StartChaseAsync(RemoteChase chase) => WhileRunning(() =>
    {
        RequireMod(ModGuides.ChaseMode);
        var settings = chase.ToSettings();
        if (_state.Players.Count < 2) throw new RemoteException("Chase Mode needs at least 2 players online.", 409);
        if (_state.Players.All(p => p.Id != chase.PlayerId)) throw new RemoteException("That player isn't online any more.", 409);
        _state.RunPluginLua(ChaseSettings.LuaStateId, settings.StartChaseLua(chase.PlayerId));
    });

    public Task StopChaseAsync() => WhileRunning(() =>
    {
        RequireMod(ModGuides.ChaseMode);
        _state.RunPluginLua(ChaseSettings.LuaStateId, ChaseSettings.StopChaseLua);
    });

    public Task SetBeamJoyGroupAsync(string player, string group) => WhileRunning(() =>
    {
        RequireMod(ModGuides.BeamJoy);
        if (player.Contains(' ')) throw new RemoteException("BeamMP names have no spaces.");
        if (!ModGuides.BeamJoyGroups.Contains(group)) throw new RemoteException("Unknown group.");
        _state.SendCommand($"bj group {player} {group}");
    });

    // ------------------------------------------------------------ helpers

    private void RequireMod(ModGuide guide)
    {
        if (_state.ResourcesRoot is not { } root || !guide.IsInstalled(root))
            throw new RemoteException($"{guide.Name} isn't installed.", 409);
    }

    private ServerConfig LoadConfig()
    {
        if (!_state.HasConfigFile) throw new RemoteException("There's no ServerConfig.toml yet. Create it on the PC first.", 409);
        try { return ServerConfig.Load(_state.ConfigPath!); }
        catch (Exception ex) { throw new RemoteException($"Could not read {ServerConfig.FileName}: {ex.Message}", 500); }
    }

    private Task WhileRunning(Action action) => _state.OnUiAsync(() =>
    {
        if (_state.ServerState != ServerState.Running) throw new RemoteException("The server isn't running.", 409);
        Try(action);
    });

    private static void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is not RemoteException) { throw new RemoteException(ex.Message, 500); }
    }

    /// <summary>Stopping can take 20 seconds; the phone follows progress through the state and console instead of waiting.</summary>
    private async Task InBackground(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { _state.AddConsoleLine($"[Launcher] {ex.Message}"); }
    }
}
