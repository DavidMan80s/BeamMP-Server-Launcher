using System.ComponentModel;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace BeamMPServerLauncher.Views;

/// <summary>
/// Per-mod controls and command help for the known mods (see <see cref="ModGuides"/>).
/// The cards are built in code because each mod has its own controls.
/// </summary>
public sealed partial class ModControlsPage : Page
{
    private static AppState State => App.State;

    /// <summary>Buttons that only work while the server is running.</summary>
    private readonly List<Control> _serverControls = [];
    private readonly ChaseSettings _chase = new();

    public ModControlsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        State.PropertyChanged += State_PropertyChanged;
        Build();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => State.PropertyChanged -= State_PropertyChanged;

    private void State_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.ServerState)) UpdateEnabled();
    }

    private bool IsRunning => State.ServerState == ServerState.Running;

    private void UpdateEnabled()
    {
        ServerBar.IsOpen = !IsRunning && GuidesPanel.Children.Count > 0 && State.ResourcesRoot is not null;
        foreach (var c in _serverControls) c.IsEnabled = IsRunning;
    }

    private void Build()
    {
        GuidesPanel.Children.Clear();
        _serverControls.Clear();

        string? root = State.ResourcesRoot;
        var installed = root is null ? [] : ModGuides.All.Where(g => g.IsInstalled(root)).ToArray();
        if (installed.Length == 0)
        {
            var empty = Card();
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = root is null
                    ? "Choose your server folder on the Setup page first."
                    : "None of the mods the launcher knows about are installed in this server.",
                TextWrapping = TextWrapping.Wrap,
            });
            var get = new Button { Content = "Go to Get mods" };
            get.Click += (_, _) => App.MainWindow.Navigate("Library");
            panel.Children.Add(get);
            empty.Child = panel;
            GuidesPanel.Children.Add(empty);
            UpdateEnabled();
            return;
        }

        foreach (var guide in installed)
            GuidesPanel.Children.Add(BuildGuide(guide));
        UpdateEnabled();
    }

    private Border BuildGuide(ModGuide guide)
    {
        var card = Card();
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = guide.Name, Style = Res<Style>("SubtitleTextBlockStyle") });
        panel.Children.Add(new TextBlock { Text = guide.Summary, TextWrapping = TextWrapping.Wrap });

        if (guide == ModGuides.ChaseMode) panel.Children.Add(BuildChaseControls());
        if (guide == ModGuides.BeamJoy) panel.Children.Add(BuildBeamJoyControls());

        if (guide.ConsoleCommands.Length > 0)
            panel.Children.Add(CommandList(guide, "Console commands (run on the server)", guide.ConsoleCommands, chat: false));
        if (guide.ChatCommands.Length > 0)
            panel.Children.Add(CommandList(guide, "Chat commands (players type these in game)", guide.ChatCommands, chat: true));

        card.Child = panel;
        return card;
    }

    // ----- Chase Mode -----

    private UIElement BuildChaseControls()
    {
        var panel = Section("Run a chase from here");
        panel.Children.Add(Hint("Pick the fugitive and press Start: it runs the same server function as the mod's in-game Start button, " +
                                "so players don't need to type anything. Everyone else becomes police. Needs at least 2 players."));

        var fugitive = new ComboBox
        {
            Header = "Fugitive",
            PlaceholderText = "Nobody online",
            ItemsSource = State.Players,
            DisplayMemberPath = nameof(Player.Name),
            MinWidth = 200,
        };

        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Number(int col, int row, string header, int value, int min, Action<int> set, string tip)
        {
            var box = new NumberBox
            {
                Header = header, Value = value, Minimum = min, Maximum = 100000,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            };
            ToolTipService.SetToolTip(box, tip);
            box.ValueChanged += (_, a) => { if (!double.IsNaN(a.NewValue)) set((int)a.NewValue); };
            Grid.SetColumn(box, col);
            Grid.SetRow(box, row);
            grid.Children.Add(box);
        }

        Number(0, 0, "Survival time (min)", _chase.SurvivalMinutes, 0, v => _chase.SurvivalMinutes = v,
            "0 = the fugitive can escape straight away. Otherwise they must survive this long before escaping counts.");
        Number(1, 0, "Arrest radius (m)", _chase.ArrestRadius, 0, v => _chase.ArrestRadius = v,
            "How close a police car must stay to arrest.");
        Number(2, 0, "Arrest speed (km/h)", _chase.ArrestSpeed, 0, v => _chase.ArrestSpeed = v,
            "The fugitive must be at or below this speed to be arrested.");
        Number(3, 0, "Arrest time (s)", _chase.ArrestTime, 1, v => _chase.ArrestTime = v,
            "How long police must hold the arrest conditions.");
        Number(0, 1, "Evasion radius (m)", _chase.EvadeRadius, 1, v => _chase.EvadeRadius = v,
            "The fugitive escapes by staying further than this from all police.");
        Number(1, 1, "Evasion time (s)", _chase.EvadeTime, 10, v => _chase.EvadeTime = v,
            "How long the fugitive must stay out of the evasion radius (minimum 10).");
        Number(2, 1, "Police visibility (m)", _chase.PoliceVisibilityRadius, 1, v => _chase.PoliceVisibilityRadius = v,
            "Police can see the fugitive within this distance.");

        var nicks = new ToggleSwitch { Header = "Show nicknames", IsOn = _chase.ShowNicknames };
        nicks.Toggled += (_, _) => _chase.ShowNicknames = nicks.IsOn;
        Grid.SetColumn(nicks, 3);
        Grid.SetRow(nicks, 1);
        grid.Children.Add(nicks);

        var start = new Button { Content = "Start chase", Style = Res<Style>("AccentButtonStyle") };
        start.Click += async (_, _) =>
        {
            if (fugitive.SelectedItem is not Player p)
            {
                await Dialogs.InfoAsync(XamlRoot, "Pick a fugitive", "Choose which online player is the fugitive first.");
                return;
            }
            if (State.Players.Count < 2)
            {
                await Dialogs.InfoAsync(XamlRoot, "Not enough players", "Chase Mode needs at least 2 players online: one fugitive and at least one police car.");
                return;
            }
            State.RunPluginLua(ChaseSettings.LuaStateId, _chase.StartChaseLua(p.Id));
        };
        var stop = new Button { Content = "Stop chase" };
        ToolTipService.SetToolTip(stop, "Ends the running chase for everyone.");
        stop.Click += (_, _) => State.RunPluginLua(ChaseSettings.LuaStateId, ChaseSettings.StopChaseLua);
        _serverControls.Add(start);
        _serverControls.Add(stop);
        _serverControls.Add(fugitive);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(start);
        row.Children.Add(stop);

        panel.Children.Add(fugitive);
        panel.Children.Add(grid);
        panel.Children.Add(row);
        return panel;
    }

    // ----- BeamJoy -----

    private UIElement BuildBeamJoyControls()
    {
        var panel = Section("Player groups");
        panel.Children.Add(Hint("Set a player's BeamJoy group (owner gets every permission). The player must have joined this server at least once."));

        var player = new ComboBox
        {
            Header = "Player",
            IsEditable = true,
            PlaceholderText = "Pick or type a name",
            ItemsSource = State.Players,
            DisplayMemberPath = nameof(Player.Name),
            MinWidth = 220,
        };
        var group = new ComboBox { Header = "Group", ItemsSource = ModGuides.BeamJoyGroups, SelectedItem = "owner", MinWidth = 140 };
        var set = new Button { Content = "Set group", Style = Res<Style>("AccentButtonStyle"), VerticalAlignment = VerticalAlignment.Bottom };
        set.Click += async (_, _) =>
        {
            string name = (player.SelectedItem as Player)?.Name ?? player.Text?.Trim() ?? "";
            if (name.Length == 0 || name.Contains(' '))
            {
                await Dialogs.InfoAsync(XamlRoot, "Pick a player", "Choose or type the player's name (BeamMP names have no spaces).");
                return;
            }
            State.SendCommand($"bj group {name} {group.SelectedItem}");
        };
        _serverControls.Add(set);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(player);
        row.Children.Add(group);
        row.Children.Add(set);
        panel.Children.Add(row);
        return panel;
    }

    // ----- command lists -----

    private UIElement CommandList(ModGuide guide, string title, ModCommand[] commands, bool chat)
    {
        var expander = new Expander
        {
            Header = $"{title} · {commands.Length}",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = guide == ModGuides.ChaseMode || !chat,
        };

        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        for (int i = 0; i < commands.Length; i++)
        {
            var c = commands[i];
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var usage = new TextBlock
            {
                Text = c.Usage,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                IsTextSelectionEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 420,
                TextWrapping = TextWrapping.Wrap,
            };
            var desc = new TextBlock { Text = c.Description, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var button = new Button { Content = chat ? "Announce" : (c.NeedsArguments ? "Run…" : "Run"), MinWidth = 96 };
            ToolTipService.SetToolTip(button, chat
                ? $"Post in chat: {guide.Announcement(c)}"
                : c.NeedsArguments ? $"Asks for the rest, then runs: {c.CommandText}…" : $"Runs: {c.CommandText}");
            button.Click += async (_, _) =>
            {
                if (chat)
                {
                    State.Announce(guide.Announcement(c));
                    return;
                }
                string command = c.CommandText;
                if (c.NeedsArguments)
                {
                    var text = await Dialogs.PromptAsync(XamlRoot, guide.Name, c.Usage, c.CommandText, "Run");
                    if (string.IsNullOrWhiteSpace(text) || text.Trim() == c.CommandText.Trim()) return;
                    command = text.Trim();
                }
                State.SendCommand(command);
            };
            _serverControls.Add(button);

            Grid.SetRow(usage, i);
            Grid.SetRow(desc, i);
            Grid.SetColumn(desc, 1);
            Grid.SetRow(button, i);
            Grid.SetColumn(button, 2);
            grid.Children.Add(usage);
            grid.Children.Add(desc);
            grid.Children.Add(button);
        }

        if (chat)
        {
            var custom = new Button { Content = "Announce a custom message…" };
            custom.Click += async (_, _) =>
            {
                var text = await Dialogs.PromptAsync(XamlRoot, "Announce", "Message for all players", guide.ChatTag + " ", "Send");
                if (!string.IsNullOrWhiteSpace(text) && text.Trim() != guide.ChatTag) State.Announce(text);
            };
            _serverControls.Add(custom);
            var outer = new StackPanel { Spacing = 12 };
            outer.Children.Add(grid);
            outer.Children.Add(custom);
            expander.Content = outer;
        }
        else
        {
            expander.Content = grid;
        }
        return expander;
    }

    // ----- helpers -----

    private static Border Card() => new() { Style = Res<Style>("CardBorderStyle"), Padding = new Thickness(20) };

    private static StackPanel Section(string title)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
        return panel;
    }

    private static TextBlock Hint(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, Style = Res<Style>("SettingDescriptionStyle") };

    private static T Res<T>(string key) => (T)Application.Current.Resources[key];
}
