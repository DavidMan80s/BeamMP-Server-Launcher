using BeamMPServerLauncher.Remote;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace BeamMPServerLauncher;

public partial class App : Application
{
    public static AppState State { get; private set; } = null!;
    public static RemoteAccess Remote { get; private set; } = null!;
    public static MainWindow MainWindow { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        // Can only be set here. Colours looked up in code (console text, status dots) follow this, not the window's theme.
        if (Enum.TryParse(AppSettings.Load().Theme, out ApplicationTheme theme)) RequestedTheme = theme;
        UnhandledException += (_, e) =>
        {
            // Last-chance log so crashes can be reported; the job object still stops the server.
            try
            {
                string dir = AppSettings.DefaultFolder;
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"), $"[{DateTime.Now:u}] {e.Exception}\n\n");
            }
            catch { /* nothing more we can do */ }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        State = new AppState(DispatcherQueue.GetForCurrentThread());
        Remote = new RemoteAccess(State);
        MainWindow = new MainWindow();
        MainWindow.Activate();
        if (State.Settings.RemoteEnabled) _ = Remote.ApplyAsync();
    }
}
