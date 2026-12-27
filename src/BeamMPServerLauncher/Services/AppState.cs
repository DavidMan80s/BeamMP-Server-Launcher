using System.Collections.ObjectModel;
using BeamMPServerLauncher.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;

namespace BeamMPServerLauncher.Services;

public enum ConsoleLineKind { Info, Warning, Error, Command, Launcher, Debug }

public sealed record ConsoleLine(string Text, ConsoleLineKind Kind);

public sealed partial class Player(int id, string name) : ObservableObject
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public DateTime JoinedAt { get; } = DateTime.Now;
}

/// <summary>
/// Shared state for the whole app: settings, the selected server folder, the
/// loaded config, the running server process, its console output and players.
/// Everything observable here is only modified on the UI thread.
/// </summary>
public sealed partial class AppState : ObservableObject, IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private bool _stopRequested;

    public AppSettings Settings { get; }
    public ServerProcess Server { get; } = new();
    public ObservableCollection<ConsoleLine> ConsoleLines { get; } = [];
    public ObservableCollection<Player> Players { get; } = [];

    [ObservableProperty] public partial ServerState ServerState { get; set; } = ServerState.Stopped;
    [ObservableProperty] public partial ServerConfig? Config { get; set; }
    [ObservableProperty] public partial string? ConfigError { get; set; }
    [ObservableProperty] public partial string? LocalIp { get; set; }
    [ObservableProperty] public partial string? PublicIp { get; set; }
    /// <summary>True once a public-IP lookup has finished (successfully or not) this session.</summary>
    [ObservableProperty] public partial bool PublicIpChecked { get; set; }

    /// <summary>Re-reads the LAN address. Nothing leaves the PC.</summary>
    public void RefreshLocalIp() => LocalIp = NetworkInfo.GetLocalIPv4();

    /// <summary>
    /// Asks an outside service for the WAN address. Only call this from the user's own click: the service sees their
    /// IP address, so the privacy policy promises it never happens by itself.
    /// </summary>
    public async Task LookUpPublicIpAsync()
    {
        PublicIp = await NetworkInfo.GetPublicIPv4Async();
        PublicIpChecked = true;
    }

    /// <summary>Raised after the config is (re)loaded or saved, so pages can refresh.</summary>
    public event Action? ConfigChanged;

    public AppState(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        Settings = AppSettings.Load();
        Server.OutputReceived += line => RunOnUi(() => AddConsoleLine(line));
        Server.StateChanged += state => RunOnUi(() => HandleServerStateChanged(state));
        Server.PlayerJoined += (id, name) => RunOnUi(() =>
        {
            RemovePlayer(name);
            Players.Add(new Player(id, name));
        });
        Server.PlayerLeft += name => RunOnUi(() => RemovePlayer(name));
        UseLauncherFolderIfServer();
        ReloadConfig();
    }

    /// <summary>
    /// If the launcher was started from a folder that contains BeamMP-Server.exe, that folder becomes the
    /// server folder (and is saved), so dropping the launcher next to the server just works.
    /// </summary>
    private void UseLauncherFolderIfServer()
    {
        // Environment.ProcessPath, not AppContext.BaseDirectory: the single-file build runs its managed code
        // from a temp extraction folder, but ProcessPath is the real BeamMPServerLauncher.exe.
        try
        {
            string? folder = Path.GetDirectoryName(Environment.ProcessPath);
            if (folder is null || !File.Exists(Path.Combine(folder, ServerProcess.ExeName))) return;
            folder = Path.GetFullPath(folder).TrimEnd('\\');
            string? saved = Settings.ServerFolder is { Length: > 0 } f ? Path.GetFullPath(f).TrimEnd('\\') : null;
            if (string.Equals(folder, saved, StringComparison.OrdinalIgnoreCase)) return;
            Settings.ServerFolder = folder;
            Settings.Save();
            AddConsoleLine($"[Launcher] Found {ServerProcess.ExeName} next to the launcher, so using this folder as the server folder: {folder}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Unreadable folder or odd saved path: keep the saved setting.
        }
    }

    public string? ServerFolder
    {
        get => Settings.ServerFolder;
        set
        {
            if (Settings.ServerFolder == value) return;
            Settings.ServerFolder = value;
            Settings.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasServerFolder));
            ReloadConfig();
        }
    }

    public bool HasServerFolder => !string.IsNullOrEmpty(ServerFolder) && Directory.Exists(ServerFolder);
    public bool HasServerExe => HasServerFolder && File.Exists(Path.Combine(ServerFolder!, ServerProcess.ExeName));
    public string? ConfigPath => HasServerFolder ? Path.Combine(ServerFolder!, ServerConfig.FileName) : null;
    public bool HasConfigFile => ConfigPath is not null && File.Exists(ConfigPath);

    /// <summary>True until there's a server, a config and an AuthKey. An unreadable config is not a setup problem.</summary>
    public bool NeedsSetup => !HasServerExe || !HasConfigFile || (Config is not null && string.IsNullOrWhiteSpace(Config.AuthKey));

    public string? ResourcesRoot => HasServerFolder
        ? ModManager.ResolveResourcesRoot(ServerFolder!, Config?.ResourceFolder ?? "Resources")
        : null;

    public void ReloadConfig()
    {
        ConfigError = null;
        if (!HasConfigFile)
        {
            Config = null;
        }
        else
        {
            try
            {
                Config = ServerConfig.Load(ConfigPath!);
            }
            catch (Exception ex)
            {
                Config = null;
                ConfigError = $"Could not read {ServerConfig.FileName}: {ex.Message}";
            }
        }
        OnPropertyChanged(nameof(HasServerExe));
        OnPropertyChanged(nameof(HasConfigFile));
        ConfigChanged?.Invoke();
    }

    public void SaveConfig()
    {
        if (Config is null || ConfigPath is null) return;
        Config.Save(ConfigPath);
        OnPropertyChanged(nameof(HasConfigFile));
        ConfigChanged?.Invoke();
    }

    // ------------------------------------------------------------ server control

    public void StartServer()
    {
        if (!HasServerExe) throw new InvalidOperationException("Choose a folder containing BeamMP-Server.exe first (Setup page).");
        _stopRequested = false;
        Players.Clear();
        Server.Start(ServerFolder!);
    }

    public async Task StopServerAsync()
    {
        _stopRequested = true;
        await Server.StopAsync(TimeSpan.FromSeconds(20));
    }

    /// <summary>Ends the process immediately (no clean shutdown); auto-restart stays off.</summary>
    public void KillServer()
    {
        _stopRequested = true;
        Server.Kill();
    }

    public async Task RestartServerAsync()
    {
        await StopServerAsync();
        StartServer();
    }

    public void SendCommand(string command)
    {
        AddConsoleLine("> " + command);
        Server.SendCommand(command);
    }

    /// <summary>
    /// Sends a chat message to every player. With BeamJoy installed it uses <c>bj say</c>, because BeamJoy also
    /// handles the built-in <c>say</c> and players would see the message twice.
    /// </summary>
    public void Announce(string message)
    {
        message = message.ReplaceLineEndings(" ").Trim();
        if (message.Length == 0) return;
        bool beamJoy = ResourcesRoot is { } root && ModGuides.BeamJoy.IsInstalled(root);
        SendCommand((beamJoy ? "bj say " : "say ") + message);
    }

    /// <summary>
    /// Runs one line of Lua inside a server plugin's Lua state (the plugin's folder name), using the
    /// console's <c>lua &lt;state&gt;</c> mode and detaching again with <c>:exit</c>.
    /// </summary>
    public void RunPluginLua(string stateId, string lua)
    {
        lua = lua.ReplaceLineEndings(" ");
        AddConsoleLine($"> lua {stateId}: {lua}");
        Server.SendCommand("lua " + stateId);
        Server.SendCommand(lua);
        Server.SendCommand(":exit");
    }

    private void HandleServerStateChanged(ServerState state)
    {
        ServerState = state;
        if (state != ServerState.Stopped) return;

        Players.Clear();
        if (!_stopRequested && Settings.AutoRestartOnCrash && HasServerExe)
        {
            AddConsoleLine("[Launcher] Server stopped unexpectedly. Restarting in 5 seconds...");
            _ = Task.Delay(5000).ContinueWith(_ => RunOnUi(() =>
            {
                if (Server.IsRunning || _stopRequested) return;
                try { StartServer(); }
                catch (Exception ex) { AddConsoleLine($"[Launcher] Restart failed: {ex.Message}"); }
            }));
        }
    }

    private void RemovePlayer(string name)
    {
        var existing = Players.FirstOrDefault(p => p.Name == name);
        if (existing is not null) Players.Remove(existing);
    }

    // Lua plugins (e.g. BeamJoy) print ANSI colour codes; the console colours lines itself.
    [System.Text.RegularExpressions.GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial System.Text.RegularExpressions.Regex AnsiEscape();

    public void AddConsoleLine(string text)
    {
        if (text.Contains('\x1B')) text = AnsiEscape().Replace(text, "");
        ConsoleLines.Add(new ConsoleLine(text, Classify(text)));
        int max = Math.Max(100, Settings.ConsoleMaxLines);
        while (ConsoleLines.Count > max) ConsoleLines.RemoveAt(0);
    }

    private static ConsoleLineKind Classify(string line)
    {
        if (line.StartsWith("[Launcher]", StringComparison.Ordinal)) return ConsoleLineKind.Launcher;
        if (line.StartsWith("> ", StringComparison.Ordinal)) return ConsoleLineKind.Command;
        if (line.Contains("[ERROR]", StringComparison.Ordinal) || line.Contains("[FATAL]", StringComparison.Ordinal)) return ConsoleLineKind.Error;
        if (line.Contains("[WARN]", StringComparison.Ordinal)) return ConsoleLineKind.Warning;
        if (line.Contains("[DEBUG]", StringComparison.Ordinal)) return ConsoleLineKind.Debug;
        return ConsoleLineKind.Info;
    }

    public void RunOnUi(Action action)
    {
        if (_dispatcher.HasThreadAccess) action();
        else _dispatcher.TryEnqueue(() => action());
    }

    /// <summary>Runs <paramref name="func"/> on the UI thread and passes its result or exception back to the caller.</summary>
    public Task<T> OnUiAsync<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Run()
        {
            try { tcs.SetResult(func()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }
        if (_dispatcher.HasThreadAccess) Run();
        else if (!_dispatcher.TryEnqueue(Run)) tcs.SetException(new InvalidOperationException("The launcher is closing."));
        return tcs.Task;
    }

    public Task OnUiAsync(Action action) => OnUiAsync(() => { action(); return true; });

    public void Dispose() => Server.Dispose();
}
