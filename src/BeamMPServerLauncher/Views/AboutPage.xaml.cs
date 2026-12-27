using System.Reflection;
using BeamMPServerLauncher.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BeamMPServerLauncher.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"Version {version?.ToString(3) ?? "?"}";
    }

    private void OpenAppData_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppSettings.DefaultFolder);
        Shell.Open(AppSettings.DefaultFolder);
    }
}
