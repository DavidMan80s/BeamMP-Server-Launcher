using System.Collections.Specialized;
using System.ComponentModel;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace BeamMPServerLauncher.Views;

public sealed partial class DashboardPage : Page
{
    public AppState State => App.State;

    private readonly List<string> _history = [];
    private int _historyIndex;
    private readonly DispatcherTimer _uptimeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _warningAction;

    public DashboardPage()
    {
        InitializeComponent();
        _uptimeTimer.Tick += (_, _) => UpdateUptime();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        State.PropertyChanged += State_PropertyChanged;
        State.ConfigChanged += Refresh;
        State.ConsoleLines.CollectionChanged += ConsoleLines_CollectionChanged;
        State.Players.CollectionChanged += Players_CollectionChanged;
        _uptimeTimer.Start();
        State.RefreshLocalIp();
        Refresh();
        ScrollToEnd();
        UpdateConnect();
    }

    // ------------------------------------------------------------ connect card

    private async void LookUpWan_Click(object sender, RoutedEventArgs e) => await LookUpWanAsync();

    private async Task LookUpWanAsync()
    {
        LookUpWanButton.IsEnabled = false;
        WanText.Text = "Checking...";
        await State.LookUpPublicIpAsync();
        LookUpWanButton.IsEnabled = true;
        UpdateConnect();
    }

    private int Port => State.Config?.Port ?? 30814;
    private string? LanAddress => State.LocalIp is { } ip ? $"{ip}:{Port}" : null;
    private string? WanAddress => State.PublicIp is { } ip ? $"{ip}:{Port}" : null;

    private void UpdateConnect()
    {
        LanText.Text = LanAddress ?? "Not connected to a network";
        bool hide = State.Settings.HidePublicIp;
        bool lookedUp = State.PublicIpChecked;
        LookUpWanButton.Visibility = LookUpWanNote.Visibility = lookedUp ? Visibility.Collapsed : Visibility.Visible;
        WanText.Visibility = CopyWanButton.Visibility = HideWanButton.Visibility = lookedUp ? Visibility.Visible : Visibility.Collapsed;
        WanText.Text = WanAddress is null
            ? "Couldn't detect (offline?)"
            : hide ? $"•••.•••.•••.•••:{Port}" : WanAddress;
        HideWanIcon.Glyph = hide ? "\uED1A" : "\uE7B3"; // Hide / RedEye
        ConnectHintText.Text = State.Config?.Private == false
            ? $"Also listed in the server browser. Internet players need port {Port} (TCP+UDP) forwarded to {State.LocalIp ?? "this PC"}."
            : $"Private: players join with Direct Connect. Internet players need port {Port} (TCP+UDP) forwarded to {State.LocalIp ?? "this PC"}.";
    }

    private async void RefreshIp_Click(object sender, RoutedEventArgs e)
    {
        State.RefreshLocalIp();
        UpdateConnect();
        if (State.PublicIpChecked) await LookUpWanAsync(); // the public one only if they've already asked for it
    }

    private void HideWan_Click(object sender, RoutedEventArgs e)
    {
        State.Settings.HidePublicIp = !State.Settings.HidePublicIp;
        State.Settings.Save();
        UpdateConnect();
    }

    private void CopyIp_Click(object sender, RoutedEventArgs e)
    {
        string? text = (sender as FrameworkElement)?.Tag as string == "wan" ? WanAddress : LanAddress;
        if (text is null) return;
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        State.PropertyChanged -= State_PropertyChanged;
        State.ConfigChanged -= Refresh;
        State.ConsoleLines.CollectionChanged -= ConsoleLines_CollectionChanged;
        State.Players.CollectionChanged -= Players_CollectionChanged;
        _uptimeTimer.Stop();
    }

    private void State_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.ServerState)) Refresh();
    }

    private void ConsoleLines_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add) ScrollToEnd();
    }

    private void Players_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshPlayers();

    private void ScrollToEnd()
    {
        if (AutoScrollToggle.IsChecked == true && State.ConsoleLines.Count > 0)
            ConsoleList.ScrollIntoView(State.ConsoleLines[^1]);
    }

    private void Refresh()
    {
        var state = State.ServerState;
        bool running = State.Server.IsRunning;

        StatusText.Text = state switch
        {
            ServerState.Starting => "Starting...",
            ServerState.Running => "Running",
            ServerState.Stopping => "Stopping...",
            _ => "Stopped",
        };
        StatusDot.Fill = (Brush)Application.Current.Resources[state switch
        {
            ServerState.Running => "SystemFillColorSuccessBrush",
            ServerState.Starting or ServerState.Stopping => "SystemFillColorCautionBrush",
            _ => "SystemFillColorNeutralBrush",
        }];

        StartButton.IsEnabled = !running && State.HasServerExe;
        StopButton.IsEnabled = state is ServerState.Running or ServerState.Starting;
        RestartButton.IsEnabled = state == ServerState.Running;
        KillButton.IsEnabled = running;
        CommandBox.IsEnabled = running;

        var cfg = State.Config;
        if (cfg is not null)
        {
            ServerNameText.Text = cfg.Name;
            string? folder = MapInfo.FolderFromConfigValue(cfg.Map);
            var builtIn = MapCatalog.BuiltIn.FirstOrDefault(m => m.FolderName == folder);
            MapText.Text = $"Map: {builtIn?.DisplayName ?? folder ?? cfg.Map}";
            NetworkText.Text = $"Port {cfg.Port} · {(cfg.Private ? "Private (direct connect only)" : "Public (on server list)")}";
            CarsText.Text = $"Max {cfg.MaxCars} car{(cfg.MaxCars == 1 ? "" : "s")} per player";
        }
        else
        {
            ServerNameText.Text = "No configuration loaded";
            MapText.Text = "";
            NetworkText.Text = "";
            CarsText.Text = "";
        }

        UpdateWarning();
        UpdateConnect();
        RefreshPlayers();
        UpdateUptime();
    }

    private void RefreshPlayers()
    {
        int max = State.Config?.MaxPlayers ?? 0;
        PlayerCountText.Text = max > 0 ? $"{State.Players.Count} / {max}" : State.Players.Count.ToString();
        NoPlayersText.Visibility = State.Players.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateUptime()
    {
        if (State.Server.StartedAt is { } started)
        {
            var up = DateTime.Now - started;
            UptimeText.Text = $"Up for {(int)up.TotalHours}h {up.Minutes:00}m {up.Seconds:00}s";
        }
        else UptimeText.Text = State.HasServerExe ? "Ready to start" : "Server not set up";
    }

    private void UpdateWarning()
    {
        string? message = null, action = null;
        _warningAction = null;
        if (!State.HasServerExe)
        {
            message = "No BeamMP-Server.exe selected yet.";
            action = "Go to Setup";
            _warningAction = () => App.MainWindow.Navigate("Setup");
        }
        else if (State.ConfigError is { } err)
        {
            message = err;
        }
        else if (State.Config is { } cfg && string.IsNullOrWhiteSpace(cfg.AuthKey))
        {
            message = "No AuthKey set. The server will refuse to start without one.";
            action = "Open settings";
            _warningAction = () => App.MainWindow.Navigate("Config");
        }

        WarningBar.IsOpen = message is not null;
        WarningBar.Message = message ?? "";
        WarningActionButton.Content = action;
        WarningActionButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void WarningAction_Click(object sender, RoutedEventArgs e) => _warningAction?.Invoke();

    // ------------------------------------------------------------ actions

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (State.Config is { } cfg)
        {
            var problems = cfg.Validate();
            if (problems.Count > 0 && !await Dialogs.ConfirmAsync(XamlRoot, "Start anyway?",
                    "The configuration has problems:\n\n• " + string.Join("\n• ", problems), "Start anyway"))
                return;
        }
        try
        {
            State.StartServer();
        }
        catch (Exception ex)
        {
            await Dialogs.ErrorAsync(XamlRoot, "Could not start the server", ex.Message);
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (State.Players.Count > 0 && !await Dialogs.ConfirmAsync(XamlRoot, "Stop the server?",
                $"{State.Players.Count} player(s) are connected and will be disconnected.", "Stop server"))
            return;
        await State.StopServerAsync();
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await State.RestartServerAsync();
        }
        catch (Exception ex)
        {
            await Dialogs.ErrorAsync(XamlRoot, "Could not restart the server", ex.Message);
        }
    }

    private async void Kill_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.ConfirmAsync(XamlRoot, "Force close the server?",
                "This ends the process immediately without a clean shutdown. Use Stop unless the server is stuck.", "Force close"))
        {
            State.AddConsoleLine("[Launcher] Force closing the server.");
            State.KillServer();
        }
    }

    private async void Kick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name }) return;
        string? reason = await Dialogs.PromptAsync(XamlRoot, $"Kick {name}", "Reason (optional)", "", "Kick");
        if (reason is null) return;
        Send(string.IsNullOrWhiteSpace(reason) ? $"kick {name}" : $"kick {name} {reason.Trim()}");
    }

    private async void Say_Click(object sender, RoutedEventArgs e)
    {
        string? text = await Dialogs.PromptAsync(XamlRoot, "Send chat message", "Message to all players", "", "Send");
        if (!string.IsNullOrWhiteSpace(text)) Send($"say {text.Trim()}");
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string cmd }) Send(cmd);
    }

    private void Send_Click(object sender, RoutedEventArgs e) => SendFromBox();

    private void CommandBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                SendFromBox();
                e.Handled = true;
                break;
            case VirtualKey.Up when _history.Count > 0:
                _historyIndex = Math.Max(0, _historyIndex - 1);
                CommandBox.Text = _history[_historyIndex];
                CommandBox.SelectionStart = CommandBox.Text.Length;
                e.Handled = true;
                break;
            case VirtualKey.Down when _history.Count > 0:
                _historyIndex = Math.Min(_history.Count, _historyIndex + 1);
                CommandBox.Text = _historyIndex < _history.Count ? _history[_historyIndex] : "";
                CommandBox.SelectionStart = CommandBox.Text.Length;
                e.Handled = true;
                break;
        }
    }

    private void SendFromBox()
    {
        string cmd = CommandBox.Text.Trim();
        if (cmd.Length == 0) return;
        if (_history.Count == 0 || _history[^1] != cmd) _history.Add(cmd);
        _historyIndex = _history.Count;
        CommandBox.Text = "";
        Send(cmd);
    }

    private void Send(string command)
    {
        try
        {
            State.SendCommand(command);
        }
        catch (Exception ex)
        {
            State.AddConsoleLine($"[Launcher] Could not send command: {ex.Message}");
        }
    }

    private void CopyConsole_Click(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(string.Join(Environment.NewLine, State.ConsoleLines.Select(l => l.Text)));
        Clipboard.SetContent(package);
    }

    private void ClearConsole_Click(object sender, RoutedEventArgs e) => State.ConsoleLines.Clear();

    private async void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        string? log = State.HasServerFolder ? Path.Combine(State.ServerFolder!, "Server.log") : null;
        if (log is null || !File.Exists(log))
        {
            await Dialogs.ErrorAsync(XamlRoot, "No log yet", "Server.log is created the first time the server runs.");
            return;
        }
        Shell.Open(log);
    }

    // ------------------------------------------------------------ console colours

    public static Brush BrushFor(ConsoleLineKind kind) => (Brush)Application.Current.Resources[kind switch
    {
        ConsoleLineKind.Error => "SystemFillColorCriticalBrush",
        ConsoleLineKind.Warning => "SystemFillColorCautionBrush",
        ConsoleLineKind.Command => "AccentTextFillColorPrimaryBrush",
        ConsoleLineKind.Launcher => "AccentTextFillColorSecondaryBrush",
        ConsoleLineKind.Debug => "TextFillColorTertiaryBrush",
        _ => "TextFillColorPrimaryBrush",
    }];
}
