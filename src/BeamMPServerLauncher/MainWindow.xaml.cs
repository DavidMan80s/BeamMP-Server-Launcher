using BeamMPServerLauncher.Services;
using BeamMPServerLauncher.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace BeamMPServerLauncher;

public sealed partial class MainWindow : Window
{
    private static readonly Dictionary<string, Type> Pages = new()
    {
        ["Dashboard"] = typeof(DashboardPage),
        ["Config"] = typeof(ConfigPage),
        ["Maps"] = typeof(MapsPage),
        ["Mods"] = typeof(ModsPage),
        ["ModControls"] = typeof(ModControlsPage),
        ["Library"] = typeof(LibraryPage),
        ["Setup"] = typeof(SetupPage),
        ["About"] = typeof(AboutPage),
    };

    private bool _closeConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 820));
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico")); // a Store app doesn't start in its own folder
        AppWindow.Closing += AppWindow_Closing;

        ApplyTheme(App.State.Settings.Theme);
        App.State.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppState.ServerState)) UpdateTitleStatus();
        };
        UpdateTitleStatus();

        // First run: send the user to the guided setup until the server is ready to start.
        Navigate(App.State.NeedsSetup ? "Setup" : "Dashboard");
    }

    public void Navigate(string tag)
    {
        var item = NavView.MenuItems.Concat(NavView.FooterMenuItems)
            .OfType<NavigationViewItem>()
            .FirstOrDefault(i => (string)i.Tag == tag);
        if (item is not null) NavView.SelectedItem = item; // triggers SelectionChanged
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag } && Pages.TryGetValue(tag, out var page)
            && ContentFrame.CurrentSourcePageType != page)
        {
            ContentFrame.Navigate(page, null, new EntranceNavigationTransitionInfo());
        }
    }

    public void ApplyTheme(string theme)
    {
        AppWindow.TitleBar.PreferredTheme = theme switch // minimise, maximise and close buttons
        {
            "Light" => TitleBarTheme.Light,
            "Dark" => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
        if (Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
        }
    }

    private void UpdateTitleStatus()
    {
        var state = App.State.ServerState;
        TitleStatusText.Text = state switch
        {
            ServerState.Starting => "Starting...",
            ServerState.Running => "Running",
            ServerState.Stopping => "Stopping...",
            _ => "Stopped",
        };
        string brushKey = state switch
        {
            ServerState.Running => "SystemFillColorSuccessBrush",
            ServerState.Starting or ServerState.Stopping => "SystemFillColorCautionBrush",
            _ => "SystemFillColorNeutralBrush",
        };
        TitleStatusDot.Fill = (Brush)Application.Current.Resources[brushKey];
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeConfirmed || !App.State.Server.IsRunning) return;
        args.Cancel = true;

        if (App.State.Settings.ConfirmExitWhileRunning)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = "The server is still running",
                Content = "Closing the launcher will shut the BeamMP server down and disconnect all players.",
                PrimaryButtonText = "Stop server and exit",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }

        TitleStatusText.Text = "Stopping server...";
        await App.State.StopServerAsync();
        _closeConfirmed = true;
        App.State.Dispose();
        Close();
    }
}
