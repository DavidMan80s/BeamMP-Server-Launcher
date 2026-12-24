using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace BeamMPServerLauncher.Views;

public sealed class MapItem(MapInfo map, bool isCurrent)
{
    public MapInfo Map { get; } = map;
    public string Glyph => Map.IsModMap ? "\uE74C" : "\uE707";
    public Visibility CurrentVisibility => isCurrent ? Visibility.Visible : Visibility.Collapsed;
}

public sealed partial class MapsPage : Page
{
    private AppState State => App.State;

    public MapsPage() => InitializeComponent();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        State.ConfigChanged += OnConfigChanged;
        await RefreshAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => State.ConfigChanged -= OnConfigChanged;

    // The map can also be changed from a paired phone.
    private async void OnConfigChanged() => await RefreshAsync();

    private async Task RefreshAsync()
    {
        string current = State.Config?.Map ?? "";
        CustomBox.Text = current;
        bool hasConfig = State.Config is not null;
        BuiltInGrid.IsEnabled = ModGrid.IsEnabled = CustomBox.IsEnabled = hasConfig;
        if (!hasConfig) Show(InfoBarSeverity.Warning, "Load a server config first (Setup page).");

        BuiltInGrid.ItemsSource = MapCatalog.BuiltIn.Select(m => new MapItem(m, m.ConfigValue == current)).ToList();

        // Scanning zips can take a moment with big map packs, so do it off the UI thread.
        string? clientFolder = State.ResourcesRoot is { } root ? Path.Combine(root, "Client") : null;
        var modMaps = clientFolder is null ? [] : await Task.Run(() => MapCatalog.ScanModMaps(clientFolder));
        ModGrid.ItemsSource = modMaps.Select(m => new MapItem(m, m.ConfigValue == current)).ToList();
        NoModMapsText.Visibility = modMaps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Map_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MapItem item) await SetMapAsync(item.Map.ConfigValue, item.Map.DisplayName);
    }

    private async void UseCustom_Click(object sender, RoutedEventArgs e)
    {
        string value = CustomBox.Text.Trim();
        if (!value.StartsWith("/levels/", StringComparison.Ordinal))
        {
            Show(InfoBarSeverity.Error, "The path should start with /levels/ and usually ends with /info.json.");
            return;
        }
        await SetMapAsync(value, MapInfo.FolderFromConfigValue(value) ?? value);
    }

    private async Task SetMapAsync(string value, string displayName)
    {
        var cfg = State.Config;
        if (cfg is null) return;
        if (cfg.Map == value)
        {
            Show(InfoBarSeverity.Informational, $"{displayName} is already the current map.");
            return;
        }
        try
        {
            cfg.Map = value;
            State.SaveConfig();
            Show(InfoBarSeverity.Success, State.Server.IsRunning
                ? $"Map set to {displayName}. Restart the server from the Dashboard to load it."
                : $"Map set to {displayName}.");
        }
        catch (Exception ex)
        {
            Show(InfoBarSeverity.Error, $"Could not save the config: {ex.Message}");
        }
    }

    private void Show(InfoBarSeverity severity, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }
}
