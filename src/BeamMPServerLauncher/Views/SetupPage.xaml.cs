using System.Diagnostics;
using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Remote;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;

namespace BeamMPServerLauncher.Views;

public sealed partial class SetupPage : Page
{
    private AppState State => App.State;
    private readonly ServerDownloader _downloader = new();
    private ServerDownloader.ReleaseInfo? _latest;
    private string? _installedVersion;
    private bool _loading;

    public SetupPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _loading = true;
        var s = State.Settings;
        ConfirmExitToggle.IsOn = s.ConfirmExitWhileRunning;
        AutoRestartToggle.IsOn = s.AutoRestartOnCrash;
        MaxLinesBox.Value = s.ConsoleMaxLines;
        ThemeBox.SelectedItem = s.Theme;
        _loading = false;
        App.Remote.Changed += RefreshRemote;
        RefreshRemote();

        if (!State.HasServerFolder)
            Show(InfoBarSeverity.Informational, "Welcome! Choose the folder with BeamMP-Server.exe, or an empty folder to download the server into.");
        await RefreshAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Remote.Changed -= RefreshRemote;

    private async Task RefreshAsync()
    {
        FolderBox.Text = State.ServerFolder ?? "";
        bool running = State.Server.IsRunning;

        // Executable
        _installedVersion = null;
        if (!State.HasServerFolder)
        {
            ExeRow.Description = "Choose a folder first.";
        }
        else if (!State.HasServerExe)
        {
            ExeRow.Description = "Not found in this folder. Download the official Windows build from GitHub.";
        }
        else
        {
            ExeRow.Description = "Found. Checking version...";
            VersionRing.IsActive = true;
            _installedVersion = await ServerDownloader.GetInstalledVersionAsync(State.ServerFolder!);
            VersionRing.IsActive = false;
            ExeRow.Description = _installedVersion is null ? "Found (version unknown)." : $"Installed version {_installedVersion}.";
        }
        CheckUpdateButton.IsEnabled = State.HasServerFolder;
        UpdateDownloadButton();
        DownloadButton.IsEnabled = !running;

        // Config
        if (State.HasConfigFile)
        {
            ConfigRow.Description = State.ConfigError ?? "Found. Edit it on the Server settings page.";
            CreateConfigButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            ConfigRow.Description = State.HasServerExe
                ? "Not created yet. The server writes it the first time it runs."
                : "Created by the server the first time it runs.";
            CreateConfigButton.Visibility = State.HasServerExe ? Visibility.Visible : Visibility.Collapsed;
            CreateConfigButton.IsEnabled = !running;
        }
    }

    private void UpdateDownloadButton()
    {
        if (!State.HasServerFolder)
        {
            DownloadButton.Visibility = Visibility.Collapsed;
        }
        else if (!State.HasServerExe)
        {
            DownloadButton.Content = "Download server";
            DownloadButton.Visibility = Visibility.Visible;
        }
        else if (_latest is not null && ServerDownloader.IsNewer(_latest.Version, _installedVersion))
        {
            DownloadButton.Content = $"Update to {_latest.Version}";
            DownloadButton.Visibility = Visibility.Visible;
        }
        else
        {
            DownloadButton.Visibility = Visibility.Collapsed;
        }
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (State.Server.IsRunning)
        {
            Show(InfoBarSeverity.Warning, "Stop the server before switching to a different folder.");
            return;
        }
        var picker = new FolderPicker(App.MainWindow.AppWindow.Id);
        var result = await picker.PickSingleFolderAsync();
        if (result is null) return;
        State.ServerFolder = result.Path;
        _latest = null;
        StatusBar.IsOpen = false;
        await RefreshAsync();
        if (!State.HasServerExe)
            Show(InfoBarSeverity.Informational, "No BeamMP-Server.exe here yet. Click 'Download server' to get the latest official release.");
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (State.HasServerFolder) Shell.Open(State.ServerFolder!);
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        VersionRing.IsActive = true;
        try
        {
            _latest = await _downloader.GetLatestAsync();
            if (!State.HasServerExe)
                Show(InfoBarSeverity.Informational, $"Latest release is {_latest.Version}.");
            else if (ServerDownloader.IsNewer(_latest.Version, _installedVersion))
                Show(InfoBarSeverity.Informational, $"Version {_latest.Version} is available (you have {_installedVersion ?? "an unknown version"}).");
            else
                Show(InfoBarSeverity.Success, $"You have the latest version ({_latest.Version}).");
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Couldn't check GitHub for updates: {ex.Message}");
        }
        finally
        {
            VersionRing.IsActive = false;
            CheckUpdateButton.IsEnabled = true;
            UpdateDownloadButton();
        }
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (!State.HasServerFolder) return;
        if (State.Server.IsRunning)
        {
            Show(InfoBarSeverity.Warning, "Stop the server before updating it.");
            return;
        }

        DownloadButton.IsEnabled = CheckUpdateButton.IsEnabled = false;
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        try
        {
            _latest ??= await _downloader.GetLatestAsync();
            var progress = new Progress<double>(v => DownloadProgress.Value = v);
            await _downloader.DownloadAsync(_latest, State.ServerFolder!, progress);
            Show(InfoBarSeverity.Success,
                $"BeamMP-Server {_latest.Version} downloaded from the official GitHub release." +
                (State.HasConfigFile ? "" : " Next: click 'Create config', then add your AuthKey on Server settings."));
            State.ReloadConfig();
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Download failed: {ex.Message}");
        }
        finally
        {
            DownloadProgress.Visibility = Visibility.Collapsed;
            DownloadButton.IsEnabled = CheckUpdateButton.IsEnabled = true;
            await RefreshAsync();
        }
    }

    /// <summary>
    /// Runs the server once so it generates its own ServerConfig.toml (with its built-in comments),
    /// then stops it as soon as the file appears. Without an AuthKey the server exits on its own anyway.
    /// </summary>
    private async void CreateConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!State.HasServerExe || State.Server.IsRunning) return;
        CreateConfigButton.IsEnabled = false;
        CreateRing.IsActive = true;
        string folder = State.ServerFolder!;
        string configPath = Path.Combine(folder, ServerConfig.FileName);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(folder, ServerProcess.ExeName))
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }) ?? throw new InvalidOperationException("The server could not be started.");
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!File.Exists(configPath) && !p.HasExited && DateTime.UtcNow < deadline)
                await Task.Delay(250);
            await Task.Delay(500); // let it finish writing the file
            if (!p.HasExited)
            {
                try { p.StandardInput.WriteLine("exit"); } catch (IOException) { }
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await p.WaitForExitAsync(cts.Token); }
                catch (OperationCanceledException) { p.Kill(entireProcessTree: true); }
            }

            State.ReloadConfig();
            if (State.HasConfigFile)
                Show(InfoBarSeverity.Success, "ServerConfig.toml created. Now add your AuthKey and server name on the Server settings page.");
            else
                Show(InfoBarSeverity.Error, "The server didn't create a config. Is the Visual C++ Redistributable installed?");
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Couldn't create the config: {ex.Message}");
        }
        finally
        {
            CreateRing.IsActive = false;
            await RefreshAsync();
        }
    }

    private void Pref_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        State.Settings.ConfirmExitWhileRunning = ConfirmExitToggle.IsOn;
        State.Settings.AutoRestartOnCrash = AutoRestartToggle.IsOn;
        State.Settings.Save();
    }

    private void MaxLines_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading || double.IsNaN(args.NewValue)) return;
        State.Settings.ConsoleMaxLines = (int)args.NewValue;
        State.Settings.Save();
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not string theme) return;
        State.Settings.Theme = theme;
        State.Settings.Save();
        App.MainWindow.ApplyTheme(theme);
    }

    // ------------------------------------------------------------ phone control

    private void RefreshRemote()
    {
        var s = State.Settings;
        _loading = true;
        RemoteToggle.IsOn = s.RemoteEnabled;
        RemotePortBox.Value = s.RemotePort;
        _loading = false;

        RemoteRow.Description = App.Remote switch
        {
            { Error: { } error } => $"Not running. {error}",
            { IsRunning: true, Url: { } url } => $"On at {url}. The phone must be on the same network. Don't forward this port on your router.",
            { IsRunning: true } => "On, but this PC doesn't seem to be connected to a network.",
            _ => "Serves a web page on your home network, so there's nothing to install on the phone. Windows may ask to allow the launcher through the firewall: allow private networks.",
        };
        PairButton.IsEnabled = App.Remote.IsRunning && App.Remote.Url is not null;

        var devices = App.Remote.Pairing.Devices;
        DevicesRow.Description = devices.Count == 0
            ? "None yet. Only paired phones can see or change anything."
            : "A paired phone has full control of the server from the launcher's page. Remove any you don't recognise.";
        DevicesPanel.Children.Clear();
        foreach (var d in devices)
        {
            var remove = new Button { Content = "Remove" };
            AutomationProperties.SetName(remove, $"Remove {d.Name}");
            remove.Click += (_, _) => App.Remote.Pairing.Remove(d.Id);
            DevicesPanel.Children.Add(new Controls.SettingRow
            {
                Glyph = "\uE8EA",
                Header = d.Name,
                Description = $"Paired {d.PairedAt.ToLocalTime():f}",
                Action = remove,
            });
        }
    }

    private async void Remote_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        State.Settings.RemoteEnabled = RemoteToggle.IsOn;
        State.Settings.Save();
        await App.Remote.ApplyAsync();
    }

    private async void RemotePort_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading) return;
        if (double.IsNaN(args.NewValue))
        {
            RefreshRemote(); // cleared: put the current port back
            return;
        }
        State.Settings.RemotePort = (int)args.NewValue;
        State.Settings.Save();
        if (State.Settings.RemoteEnabled) await App.Remote.ApplyAsync();
    }

    private async void Pair_Click(object sender, RoutedEventArgs e)
    {
        if (App.Remote.Url is not { } url) return;
        if (await Dialogs.PairPhoneAsync(XamlRoot, App.Remote.Pairing, url) is { } problem)
            Show(InfoBarSeverity.Warning, problem);
        else if (App.Remote.Pairing.Status == PairingStatus.Paired)
            Show(InfoBarSeverity.Success, "Phone paired. Tip: use 'Add to Home Screen' in its browser to open the page like an app.");
    }

    private void Show(InfoBarSeverity severity, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }
}
