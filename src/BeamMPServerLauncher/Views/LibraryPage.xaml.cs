using BeamMPServerLauncher.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace BeamMPServerLauncher.Views;

/// <summary>One card on the Get mods page.</summary>
public sealed partial class LibraryItem(LibraryMod mod) : ObservableObject
{
    public LibraryMod Mod { get; } = mod;
    public Uri RepoUri => new(Mod.RepositoryUrl);
    public Uri ReleasesUri => new(Mod.ReleasesUrl);
    public Uri DocsUri => new(Mod.DocsUrl ?? Mod.RepositoryUrl);
    public Visibility DocsVisibility => Mod.DocsUrl is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility CreditsVisibility => Mod.Credits is null ? Visibility.Collapsed : Visibility.Visible;
    public string LicenseNoteText => Mod.LicenseNote is null ? "" : $" ({Mod.LicenseNote})";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText), nameof(UninstallVisibility), nameof(CanInstall), nameof(StatusText))]
    public partial InstalledLibraryMod? Installed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText), nameof(CanInstall), nameof(StatusText))]
    public partial ModLibrary.Release? Latest { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanInstall))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial double Progress { get; set; } = -1;

    public bool IsIdle => !IsBusy;
    public bool UpdateAvailable => Installed is not null && Latest is not null && Latest.Version != Installed.Version;
    public bool CanInstall => !IsBusy && (Installed is null || UpdateAvailable);
    public Visibility UninstallVisibility => Installed is null ? Visibility.Collapsed : Visibility.Visible;

    public string ActionText => Installed is null ? "Install" : UpdateAvailable ? $"Update to {Latest!.Version}" : "Up to date";

    public string StatusText
    {
        get
        {
            if (Progress >= 0) return $"Downloading... {Progress:P0}";
            if (Error is not null) return Error;
            string latest = Latest is null ? "checking latest version..." : $"latest release {Latest.Version}";
            return Installed is null
                ? $"Not installed · {latest}"
                : $"Installed {Installed.Version} on {Installed.InstalledAt:d} · {latest}";
        }
    }
}

public sealed partial class LibraryPage : Page
{
    private AppState State => App.State;
    private readonly List<LibraryItem> _items = ModLibrary.Mods.Select(m => new LibraryItem(m)).ToList();

    public LibraryPage()
    {
        InitializeComponent();
        ModsRepeater.ItemsSource = _items;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        if (State.ResourcesRoot is null)
            Show(InfoBarSeverity.Warning, "Choose your server folder on the Setup page first.");
        LoadRecords();
        await Task.WhenAll(_items.Select(CheckLatestAsync));
    }

    private void LoadRecords()
    {
        var records = State.ResourcesRoot is { } root ? ModLibrary.LoadRecords(root) : [];
        foreach (var item in _items)
            item.Installed = records.GetValueOrDefault(item.Mod.Id);
    }

    private static async Task CheckLatestAsync(LibraryItem item)
    {
        try
        {
            item.Error = null;
            item.Latest = await ModLibrary.GetLatestReleaseAsync(item.Mod);
        }
        catch (Exception ex)
        {
            item.Error = $"Couldn't check GitHub: {ex.Message}";
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryItem item } || State.ResourcesRoot is not { } root) return;
        if (State.Server.IsRunning)
        {
            Show(InfoBarSeverity.Warning, "Stop the server before installing or updating mods, then start it again to load them.");
            return;
        }

        var mod = item.Mod;
        bool isUpdate = item.Installed is not null;
        if (!await Dialogs.ConfirmAsync(XamlRoot, $"{(isUpdate ? "Update" : "Install")} {mod.Name}?",
                $"{mod.Name} by {mod.Author} will be downloaded from {mod.RepositoryUrl}/releases and unpacked into your server's Resources folder.\n\n" +
                $"Licence: {mod.License}.{(mod.LicenseNote is null ? "" : " " + mod.LicenseNote)}\n\n" +
                "This is third-party code that runs on your server and on players' games. Only continue if you trust it.",
                isUpdate ? "Update" : "Install"))
            return;

        item.IsBusy = true;
        item.Progress = 0;
        try
        {
            item.Latest ??= await ModLibrary.GetLatestReleaseAsync(mod);
            var progress = new Progress<double>(v => item.Progress = v);
            item.Installed = await ModLibrary.InstallAsync(mod, item.Latest, root, progress);
            item.Progress = -1;
            Show(InfoBarSeverity.Success, $"{mod.Name} {item.Latest.Version} installed: {string.Join(", ", item.Installed.Items)}.");
            if (mod.AfterInstall is not null)
                await Dialogs.InfoAsync(XamlRoot, $"{mod.Name} installed", mod.AfterInstall);
        }
        catch (Exception ex)
        {
            item.Progress = -1;
            Show(InfoBarSeverity.Error, $"Couldn't install {mod.Name}: {ex.Message}");
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryItem item } || State.ResourcesRoot is not { } root || item.Installed is null) return;
        if (State.Server.IsRunning)
        {
            Show(InfoBarSeverity.Warning, "Stop the server before uninstalling mods.");
            return;
        }
        if (!await Dialogs.ConfirmAsync(XamlRoot, $"Uninstall {item.Mod.Name}?",
                "These items will be moved to the Recycle Bin:\n\n• " + string.Join("\n• ", item.Installed.Items) +
                "\n\nData the mod created separately (for example BeamJoyData) is kept.", "Uninstall"))
            return;

        item.IsBusy = true;
        try
        {
            await Task.Run(() => ModLibrary.Uninstall(item.Mod, root));
            item.Installed = null;
            Show(InfoBarSeverity.Success, $"{item.Mod.Name} uninstalled.");
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Couldn't uninstall {item.Mod.Name}: {ex.Message}");
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private void Show(InfoBarSeverity severity, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }
}
