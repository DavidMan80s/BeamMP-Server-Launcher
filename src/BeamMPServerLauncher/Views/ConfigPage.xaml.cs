using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using Windows.UI;
using Windows.UI.Text;

namespace BeamMPServerLauncher.Views;

public sealed partial class ConfigPage : Page
{
    private AppState State => App.State;
    private bool _loading;
    private bool _dirty;
    private string _map = "";

    public ConfigPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        State.ConfigChanged += OnConfigChanged;
        LoadFromConfig();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        State.ConfigChanged -= OnConfigChanged;
    }

    private void OnConfigChanged()
    {
        // Another page (e.g. Maps) saved the config: reload unless the user has edits in progress.
        if (!_dirty) LoadFromConfig();
    }

    private void LoadFromConfig()
    {
        _loading = true;
        var cfg = State.Config;
        Form.IsEnabled = cfg is not null;
        FilePathText.Text = State.ConfigPath ?? "No server folder selected.";

        if (cfg is null)
        {
            ShowStatus(InfoBarSeverity.Warning, State.ConfigError ?? (State.HasServerFolder
                ? "ServerConfig.toml doesn't exist yet. Use Setup > Create config, or start the server once."
                : "Choose your server folder on the Setup page first."));
        }
        else
        {
            StatusBar.IsOpen = false;
            NameBox.Text = cfg.Name;
            DescriptionBox.Text = cfg.Description;
            TagsBox.Text = cfg.Tags;
            AuthKeyBox.Password = cfg.AuthKey;
            PrivateToggle.IsOn = cfg.Private;
            GuestsToggle.IsOn = cfg.AllowGuests;
            MaxPlayersBox.Value = cfg.MaxPlayers;
            MaxCarsBox.Value = cfg.MaxCars;
            PortBox.Value = cfg.Port;
            IpBox.Text = cfg.IP;
            InfoPacketToggle.IsOn = cfg.InformationPacket;
            LogChatToggle.IsOn = cfg.LogChat;
            DebugToggle.IsOn = cfg.Debug;
            ScaredToggle.IsOn = cfg.ImScaredOfUpdates;
            ReminderBox.Text = cfg.UpdateReminderTime;
            ResourceBox.Text = cfg.ResourceFolder;
            _map = cfg.Map;
        }
        UpdateMapRow();
        UpdateNamePreview();
        _loading = false;
        SetDirty(false);
    }

    private void UpdateMapRow()
    {
        string? folder = MapInfo.FolderFromConfigValue(_map);
        var builtIn = MapCatalog.BuiltIn.FirstOrDefault(m => m.FolderName == folder);
        MapRow.Header = builtIn?.DisplayName ?? folder ?? "(none)";
        MapRow.Description = _map;
    }

    private void WriteToConfig(ServerConfig cfg)
    {
        cfg.Name = NameBox.Text;
        cfg.Description = DescriptionBox.Text;
        cfg.Tags = string.Join(',', ServerTags.Split(TagsBox.Text));
        cfg.AuthKey = AuthKeyBox.Password.Trim();
        cfg.Private = PrivateToggle.IsOn;
        cfg.AllowGuests = GuestsToggle.IsOn;
        cfg.MaxPlayers = ToInt(MaxPlayersBox.Value, cfg.MaxPlayers);
        cfg.MaxCars = ToInt(MaxCarsBox.Value, cfg.MaxCars);
        cfg.Port = ToInt(PortBox.Value, cfg.Port);
        cfg.IP = IpBox.Text.Trim();
        cfg.InformationPacket = InfoPacketToggle.IsOn;
        cfg.LogChat = LogChatToggle.IsOn;
        cfg.Debug = DebugToggle.IsOn;
        cfg.ImScaredOfUpdates = ScaredToggle.IsOn;
        cfg.UpdateReminderTime = ReminderBox.Text.Trim();
        cfg.ResourceFolder = ResourceBox.Text.Trim();
        cfg.Map = _map;
    }

    private static int ToInt(double value, int fallback) => double.IsNaN(value) ? fallback : (int)Math.Round(value);

    private void Field_Changed(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, NameBox)) UpdateNamePreview();
        if (!_loading) SetDirty(true);
    }

    private void Number_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading) SetDirty(true);
    }

    private void SetDirty(bool dirty)
    {
        _dirty = dirty;
        SaveButton.IsEnabled = dirty && State.Config is not null;
        RevertButton.IsEnabled = dirty;
        DirtyText.Text = dirty
            ? (State.Server.IsRunning ? "Unsaved changes. Restart the server after saving to apply them." : "Unsaved changes")
            : "";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var cfg = State.Config;
        if (cfg is null) return;
        WriteToConfig(cfg);

        var problems = cfg.Validate();
        if (problems.Count > 0 && !await Dialogs.ConfirmAsync(XamlRoot, "Save anyway?",
                "Some settings look wrong:\n\n• " + string.Join("\n• ", problems), "Save anyway"))
            return;

        try
        {
            State.SaveConfig();
            SetDirty(false);
            ShowStatus(InfoBarSeverity.Success, State.Server.IsRunning
                ? "Saved. Restart the server from the Dashboard for the changes to take effect."
                : "Saved. A backup of the previous file was kept as ServerConfig.toml.bak.");
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, $"Could not save: {ex.Message}");
        }
    }

    private void Revert_Click(object sender, RoutedEventArgs e) => Reload_Click(sender, e);

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        _dirty = false;
        State.ReloadConfig(); // raises ConfigChanged, which reloads the form now that it isn't dirty
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (State.HasConfigFile) Shell.Open(State.ConfigPath!);
    }

    private void ChooseMap_Click(object sender, RoutedEventArgs e)
    {
        if (_dirty)
        {
            ShowStatus(InfoBarSeverity.Informational, "Save or discard your changes before picking a map.");
            return;
        }
        App.MainWindow.Navigate("Maps");
    }

    private async void BrowseResources_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker(App.MainWindow.AppWindow.Id);
        var result = await picker.PickSingleFolderAsync();
        if (result is null) return;
        string path = result.Path;
        // Prefer a relative path when the folder is inside the server folder.
        if (State.ServerFolder is { } root)
        {
            string rel = Path.GetRelativePath(root, path);
            if (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel)) path = rel;
        }
        ResourceBox.Text = path;
    }

    // ------------------------------------------------------------ tags

    private void TagsFlyout_Opening(object sender, object e)
    {
        TagsFlyout.Items.Clear();
        var selected = new HashSet<string>(ServerTags.Split(TagsBox.Text), StringComparer.OrdinalIgnoreCase);
        foreach (var (group, tags) in ServerTags.Groups)
        {
            var sub = new MenuFlyoutSubItem { Text = group };
            foreach (string tag in tags)
            {
                var item = new ToggleMenuFlyoutItem { Text = tag, IsChecked = selected.Contains(tag) };
                item.Click += (_, _) => ToggleTag(tag, item.IsChecked);
                sub.Items.Add(item);
            }
            TagsFlyout.Items.Add(sub);
        }
    }

    private void ToggleTag(string tag, bool on)
    {
        var tags = ServerTags.Split(TagsBox.Text);
        tags.RemoveAll(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase));
        if (on) tags.Add(tag);
        TagsBox.Text = ServerTags.Join(tags);
    }

    // ------------------------------------------------------------ name preview

    private void UpdateNamePreview()
    {
        NamePreview.Inlines.Clear();
        foreach (var inline in ColorCodes.ToInlines(NameBox.Text))
            NamePreview.Inlines.Add(inline);
    }

    private void ShowStatus(InfoBarSeverity severity, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }
}

/// <summary>Renders BeamMP's ^-style formatting codes (same scheme as the in-game server list) as XAML runs.</summary>
internal static class ColorCodes
{
    private static readonly Dictionary<char, Color> Colors = new()
    {
        ['0'] = Color.FromArgb(255, 0, 0, 0), ['1'] = Color.FromArgb(255, 0, 0, 170),
        ['2'] = Color.FromArgb(255, 0, 170, 0), ['3'] = Color.FromArgb(255, 0, 170, 170),
        ['4'] = Color.FromArgb(255, 170, 0, 0), ['5'] = Color.FromArgb(255, 170, 0, 170),
        ['6'] = Color.FromArgb(255, 255, 170, 0), ['7'] = Color.FromArgb(255, 170, 170, 170),
        ['8'] = Color.FromArgb(255, 85, 85, 85), ['9'] = Color.FromArgb(255, 85, 85, 255),
        ['a'] = Color.FromArgb(255, 85, 255, 85), ['b'] = Color.FromArgb(255, 85, 255, 255),
        ['c'] = Color.FromArgb(255, 255, 85, 85), ['d'] = Color.FromArgb(255, 255, 85, 255),
        ['e'] = Color.FromArgb(255, 255, 255, 85), ['f'] = Color.FromArgb(255, 255, 255, 255),
    };

    public static IEnumerable<Inline> ToInlines(string text)
    {
        Color color = Colors['f'];
        bool bold = false, italic = false, underline = false, strike = false;
        var sb = new System.Text.StringBuilder();

        Inline? Flush()
        {
            if (sb.Length == 0) return null;
            var run = new Run
            {
                Text = sb.ToString(),
                Foreground = new SolidColorBrush(color),
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = italic ? FontStyle.Italic : FontStyle.Normal,
                TextDecorations = (underline ? TextDecorations.Underline : TextDecorations.None)
                                  | (strike ? TextDecorations.Strikethrough : TextDecorations.None),
            };
            sb.Clear();
            return run;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '^' && i + 1 < text.Length)
            {
                char code = char.ToLowerInvariant(text[i + 1]);
                bool known = true;
                Inline? done = null;
                if (Colors.TryGetValue(code, out var c)) { done = Flush(); color = c; }
                else if (code == 'l') { done = Flush(); bold = true; }
                else if (code == 'o') { done = Flush(); italic = true; }
                else if (code == 'n') { done = Flush(); underline = true; }
                else if (code == 'm') { done = Flush(); strike = true; }
                else if (code == 'r') { done = Flush(); color = Colors['f']; bold = italic = underline = strike = false; }
                else if (code == 'p') { done = Flush(); if (done is not null) yield return done; yield return new LineBreak(); i++; continue; }
                else known = false;

                if (known)
                {
                    if (done is not null) yield return done;
                    i++;
                    continue;
                }
            }
            sb.Append(text[i]);
        }
        if (Flush() is { } last) yield return last;
    }
}
