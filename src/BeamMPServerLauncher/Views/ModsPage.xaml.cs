using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace BeamMPServerLauncher.Views;

public sealed partial class ModsPage : Page
{
    private AppState State => App.State;
    private ModManager? _mods;

    public ModsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        State.PropertyChanged += State_PropertyChanged;
        await RefreshAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        State.PropertyChanged -= State_PropertyChanged;
    }

    private void State_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.ServerState))
            ReloadModsButton.IsEnabled = State.ServerState == ServerState.Running;
    }

    private async Task RefreshAsync()
    {
        ReloadModsButton.IsEnabled = State.ServerState == ServerState.Running;
        _mods = State.ResourcesRoot is { } root ? new ModManager(root) : null;
        if (_mods is null)
        {
            Show(InfoBarSeverity.Warning, "Choose your server folder on the Setup page first.");
            ModsRepeater.ItemsSource = null;
            PluginsRepeater.ItemsSource = null;
            return;
        }

        var mods = _mods;
        var (clientMods, plugins) = await Task.Run(() => (mods.GetClientMods(), mods.GetServerPlugins()));
        ModsRepeater.ItemsSource = clientMods;
        PluginsRepeater.ItemsSource = plugins;
        NoModsText.Visibility = clientMods.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoPluginsText.Visibility = plugins.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------ client mods

    private async void AddMods_Click(object sender, RoutedEventArgs e)
    {
        if (_mods is null) return;
        var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id) { FileTypeFilter = { ".zip" } };
        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0) return;
        await AddZipsAsync(files.Select(f => f.Path).ToList());
    }

    private async Task AddZipsAsync(List<string> paths)
    {
        if (_mods is null) return;
        var mods = _mods;
        try
        {
            var skipped = await Task.Run(() => mods.AddClientMods(paths, overwrite: false));
            int added = paths.Count - skipped.Count;
            string msg = $"Added {added} mod{(added == 1 ? "" : "s")}.";
            if (skipped.Count > 0) msg += " Skipped: " + string.Join(", ", skipped);
            if (added > 0 && State.Server.IsRunning) msg += " Click 'Reload on server' (or restart) so players get them.";
            Show(skipped.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, msg);
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Could not add mods: {ex.Message}");
        }
        await RefreshAsync();
    }

    private async void ModToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch { Tag: ClientMod mod } toggle || toggle.IsOn == mod.Enabled || _mods is null) return;
        await RunAsync(() => _mods.SetEnabled(mod, toggle.IsOn),
            $"{mod.FileName} {(toggle.IsOn ? "enabled" : "disabled")}.", reloadHint: true);
    }

    private void ModShow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ClientMod mod }) Shell.ShowInExplorer(mod.FullPath);
    }

    private void ModProtect_Click(object sender, RoutedEventArgs e) => SetProtected(sender, true);
    private void ModUnprotect_Click(object sender, RoutedEventArgs e) => SetProtected(sender, false);

    private void SetProtected(object sender, bool value)
    {
        if (sender is not FrameworkElement { Tag: ClientMod mod }) return;
        if (State.ServerState != ServerState.Running)
        {
            Show(InfoBarSeverity.Informational, "Protecting a mod is done through the server console, so start the server first.");
            return;
        }
        // Protected mods are not sent to players; they must get them elsewhere (see BeamMP docs).
        State.SendCommand($"protectmod {mod.FileName} {(value ? "true" : "false")}");
        Show(InfoBarSeverity.Success, $"Sent 'protectmod {mod.FileName} {value.ToString().ToLowerInvariant()}' to the server. Check the Dashboard console for the result.");
    }

    private async void ModRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ClientMod mod }) return;
        if (!await Dialogs.ConfirmAsync(XamlRoot, "Remove mod?", $"{mod.FileName} will be moved to the Recycle Bin.", "Remove"))
            return;
        await RunAsync(() => ModManager.Recycle(mod), $"{mod.FileName} moved to the Recycle Bin.", reloadHint: true);
    }

    private void ReloadMods_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            State.SendCommand("reloadmods");
            Show(InfoBarSeverity.Success, "Asked the server to reload client mods.");
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, ex.Message);
        }
    }

    private void OpenClientFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(_mods?.ClientFolder);

    // ------------------------------------------------------------ server plugins

    private async void AddPlugin_Click(object sender, RoutedEventArgs e)
    {
        if (_mods is null) return;
        var picker = new FolderPicker(App.MainWindow.AppWindow.Id);
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        await AddPluginAsync(folder.Path);
    }

    private async Task AddPluginAsync(string path)
    {
        if (_mods is null) return;
        var mods = _mods;
        await RunAsync(() => mods.AddServerPlugin(path),
            $"Plugin '{Path.GetFileName(path)}' added." + (State.Server.IsRunning ? " Restart the server to load it." : ""));
    }

    private async void PluginToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch { Tag: ServerPlugin plugin } toggle || toggle.IsOn == plugin.Enabled || _mods is null) return;
        await RunAsync(() => _mods.SetEnabled(plugin, toggle.IsOn),
            $"Plugin '{plugin.Name}' {(toggle.IsOn ? "enabled" : "disabled")}." + (State.Server.IsRunning ? " Restart the server to apply." : ""));
    }

    private void PluginOpen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ServerPlugin plugin }) Shell.Open(plugin.FullPath);
    }

    private async void PluginRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ServerPlugin plugin }) return;
        if (!await Dialogs.ConfirmAsync(XamlRoot, "Remove plugin?", $"The folder '{plugin.Name}' will be moved to the Recycle Bin.", "Remove"))
            return;
        await RunAsync(() => ModManager.Recycle(plugin), $"Plugin '{plugin.Name}' moved to the Recycle Bin.");
    }

    private void OpenServerFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(_mods?.ServerFolder);

    // ------------------------------------------------------------ drag and drop

    private void Page_DragOver(object sender, DragEventArgs e)
    {
        if (_mods is null || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add to server";
        DropHint.Visibility = Visibility.Visible;
    }

    private async void Page_Drop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (_mods is null || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        var zips = items.OfType<StorageFile>().Select(f => f.Path).ToList();
        if (zips.Count > 0) await AddZipsAsync(zips);
        foreach (var folder in items.OfType<StorageFolder>()) await AddPluginAsync(folder.Path);
    }

    // ------------------------------------------------------------ helpers

    private async Task RunAsync(Action action, string success, bool reloadHint = false)
    {
        try
        {
            await Task.Run(action);
            Show(InfoBarSeverity.Success, success + (reloadHint && State.Server.IsRunning ? " Click 'Reload on server' to apply." : ""));
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, ex.Message);
        }
        await RefreshAsync();
    }

    private static void OpenFolder(string? folder)
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        Shell.Open(folder);
    }

    private void Show(InfoBarSeverity severity, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }
}
