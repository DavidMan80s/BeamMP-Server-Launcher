using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BeamMPServerLauncher.Controls;

/// <summary>A Windows 11 settings-style row: icon, title, description, and a control on the right.</summary>
public sealed partial class SettingRow : UserControl
{
    public SettingRow() => InitializeComponent();

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public string Header { get => (string)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    public static readonly DependencyProperty ActionProperty =
        DependencyProperty.Register(nameof(Action), typeof(object), typeof(SettingRow), new PropertyMetadata(null));
    public object? Action { get => GetValue(ActionProperty); set => SetValue(ActionProperty, value); }

    public Visibility HasGlyph(string glyph) => string.IsNullOrEmpty(glyph) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasDescription(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
}
