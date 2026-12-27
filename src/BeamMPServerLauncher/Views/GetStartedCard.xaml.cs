using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace BeamMPServerLauncher.Views;

/// <summary>
/// Guided first-time setup at the top of the Setup page: install the server (or choose an existing one), create its
/// config, add the AuthKey. The step shown always follows from what's on disk, so it can be left and resumed.
/// </summary>
public sealed partial class GetStartedCard : UserControl
{
    private static AppState State => App.State;
    private readonly ServerDownloader _downloader = new();
    private string _target = ServerLocation.Recommended;
    private bool _busy;

    /// <summary>Raised after a step changed something the Setup page shows.</summary>
    public event Action? Changed;
    /// <summary>Raised once the server is ready to start.</summary>
    public event Action? Finished;

    public GetStartedCard() => InitializeComponent();

    /// <summary>Shows the step that's needed next, or hides the card when there's nothing left to do.</summary>
    public void Refresh()
    {
        if (_busy) return;
        Visibility = State.NeedsSetup ? Visibility.Visible : Visibility.Collapsed;
        if (!State.NeedsSetup) return;

        bool install = !State.HasServerExe, prepare = !install && !State.HasConfigFile;
        InstallPanel.Visibility = Show(install);
        PreparePanel.Visibility = Show(prepare);
        KeyPanel.Visibility = Show(!install && !prepare);
        StepText.Text = install ? "Step 1 of 3" : prepare ? "Step 2 of 3" : "Step 3 of 3";

        if (install)
        {
            if (State.HasServerFolder) _target = State.ServerFolder!;
            bool missing = !string.IsNullOrEmpty(State.ServerFolder) && !State.HasServerFolder;
            TitleText.Text = missing ? "Your server folder can't be found" : "Set up your BeamMP server";
            BodyText.Text = missing
                ? $"{State.ServerFolder} isn't there. If it's on another drive, connect it and reopen the launcher. Otherwise find it with 'I already have a server', or install a new one."
                : "This launcher manages BeamMP-Server, a separate free program made by the BeamMP team. The launcher can download the official version from GitHub and set it up for you.";
            ShowTarget();
        }
        else if (prepare)
        {
            bool vc = ServerInstaller.HasVcRuntime();
            TitleText.Text = vc ? "Create the server's settings" : "One Microsoft component is missing";
            BodyText.Text = vc
                ? "The server is in place. The launcher will run it once, briefly, so it can create its settings file."
                : "BeamMP-Server needs the Microsoft Visual C++ Redistributable (x64). Download and install it, then click Continue.";
            VcLink.Visibility = Show(!vc);
        }
        else
        {
            TitleText.Text = "Add your AuthKey";
            BodyText.Text = "BeamMP needs every server to have a free key. Sign in to Keymaster with your BeamMP account, create a key, and paste it here. Keep it private: it identifies your server.";
            NameBox.Text = State.Config?.Name ?? "";
        }
    }

    private static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    private void ShowTarget()
    {
        TargetBox.Text = _target;
        string? problem = ServerLocation.Problem(_target);
        InstallButton.IsEnabled = problem is null;
        InstallButton.Content = File.Exists(Path.Combine(_target, ServerProcess.ExeName)) ? "Use the server in this folder" : "Install it for me";
        if (problem is null) ProblemBar.IsOpen = false;
        else ShowProblem(problem + " Choose a different one.");
    }

    private async void Change_Click(object sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync() is not { } folder) return;
        _target = folder;
        ShowTarget();
    }

    private async void Existing_Click(object sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync() is not { } folder) return;
        if (!File.Exists(Path.Combine(folder, ServerProcess.ExeName)))
        {
            ShowProblem($"There's no {ServerProcess.ExeName} in {folder}. Choose the folder that contains it.");
            return;
        }
        ProblemBar.IsOpen = false;
        State.ServerFolder = folder;
        Done(); // a server that already works stays where it is, even if we'd have suggested somewhere else
    }

    private static async Task<string?> PickFolderAsync() =>
        (await new FolderPicker(App.MainWindow.AppWindow.Id).PickSingleFolderAsync())?.Path;

    private async void Install_Click(object sender, RoutedEventArgs e) => await RunAsync("Couldn't install the server", async () =>
    {
        string folder = _target;
        if (!File.Exists(Path.Combine(folder, ServerProcess.ExeName)))
        {
            Report("Finding the latest official release...", null);
            var release = await _downloader.GetLatestAsync();
            Report($"Downloading BeamMP-Server {release.Version}...", 0);
            await _downloader.DownloadAsync(release, folder, new Progress<double>(v => Progress.Value = v));
        }
        State.ServerFolder = folder;
        State.ReloadConfig();
        if (ServerInstaller.HasVcRuntime()) await CreateConfigAsync();
    });

    private async void Prepare_Click(object sender, RoutedEventArgs e) => await RunAsync("Couldn't create the settings", async () =>
    {
        if (ServerInstaller.HasVcRuntime()) await CreateConfigAsync();
        else ShowProblem("The Visual C++ Redistributable still isn't installed. Run the file you downloaded from Microsoft, then try again.");
    });

    private async Task CreateConfigAsync()
    {
        Report("Creating the server's settings...", null);
        bool ok = await ServerInstaller.CreateConfigAsync(State.ServerFolder!);
        State.ReloadConfig();
        if (!ok) ShowProblem($"The server didn't create {ServerConfig.FileName}. Your antivirus may have blocked BeamMP-Server.exe. Check it, then try again.");
    }

    private async void Finish_Click(object sender, RoutedEventArgs e) => await RunAsync("Couldn't save the settings", () =>
    {
        string key = KeyBox.Password.Trim(), name = NameBox.Text.Trim();
        if (!Guid.TryParseExact(key, "D", out _))
            ShowProblem("That doesn't look like an AuthKey. It should have five groups of letters and numbers separated by dashes. Copy the whole key from Keymaster.");
        else if (name.Length == 0)
            ShowProblem("Give your server a name.");
        else
        {
            var cfg = ServerConfig.Load(State.ConfigPath!);
            cfg.AuthKey = key;
            cfg.Name = name;
            cfg.Save(State.ConfigPath!);
            State.ReloadConfig();
            KeyBox.Password = "";
        }
        return Task.CompletedTask;
    });

    private async Task RunAsync(string failure, Func<Task> work)
    {
        if (_busy) return;
        _busy = true;
        ProblemBar.IsOpen = false;
        InstallButton.IsEnabled = ChangeButton.IsEnabled = ExistingButton.IsEnabled = PrepareButton.IsEnabled = FinishButton.IsEnabled = false;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            ShowProblem(ex is HttpRequestException
                ? $"{failure}: GitHub couldn't be reached. Check your internet connection and try again."
                : $"{failure}: {ex.Message}");
        }
        finally
        {
            _busy = false;
            InstallButton.IsEnabled = ChangeButton.IsEnabled = ExistingButton.IsEnabled = PrepareButton.IsEnabled = FinishButton.IsEnabled = true;
            ProgressPanel.Visibility = Visibility.Collapsed;
            Done();
        }
    }

    private void Done()
    {
        string? problem = ProblemBar.IsOpen ? ProblemBar.Message : null;
        Refresh();
        if (problem is not null) ShowProblem(problem);
        Changed?.Invoke();
        if (!State.NeedsSetup) Finished?.Invoke();
    }

    private void Report(string text, double? value)
    {
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = text;
        Progress.IsIndeterminate = value is null;
        Progress.Value = value ?? 0;
    }

    private void ShowProblem(string message)
    {
        ProblemBar.Message = message;
        ProblemBar.IsOpen = true;
    }
}
