using System.Diagnostics;
using BeamMPServerLauncher.Remote;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;

namespace BeamMPServerLauncher.Views;

/// <summary>Small helpers for the ContentDialogs used across pages.</summary>
internal static class Dialogs
{
    private static bool _open;

    /// <summary>
    /// WinUI throws (and crashes the app) if a second ContentDialog opens while one is showing,
    /// so a request that arrives while a dialog is already open is treated as cancelled.
    /// </summary>
    private static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (_open) return ContentDialogResult.None;
        _open = true;
        try { return await dialog.ShowAsync(); }
        finally { _open = false; }
    }

    public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string message, string confirmText)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = confirmText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public static Task InfoAsync(XamlRoot root, string title, string message) => ErrorAsync(root, title, message);

    /// <summary>A message with an OK button (used for errors and plain information).</summary>
    public static async Task ErrorAsync(XamlRoot root, string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        await ShowAsync(dialog);
    }

    /// <summary>
    /// Shows a QR code that opens the phone page and pairs the phone. Closes itself once a phone has paired.
    /// Returns a message if the code stopped working first, otherwise null.
    /// </summary>
    public static async Task<string?> PairPhoneAsync(XamlRoot root, RemotePairing pairing, string url)
    {
        if (_open) return null;
        string code = pairing.NewCode();
        using var data = QRCodeGenerator.GenerateQrCode($"{url}/#pair={code}", QRCodeGenerator.ECCLevel.M);
        using var stream = new MemoryStream(new PngByteQRCode(data).GetGraphic(10));
        var image = new BitmapImage();
        await image.SetSourceAsync(stream.AsRandomAccessStream());

        var qr = new Image { Source = image, Width = 260, Height = 260, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(qr, "QR code to pair a phone");
        var panel = new StackPanel { Spacing = 12, MinWidth = 340 };
        panel.Children.Add(new TextBlock { Text = "Connect the phone to the same network as this PC, then scan this with its camera.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(qr);
        panel.Children.Add(new TextBlock
        {
            Text = $"Or open {url} and type the code {code[..4]} {code[4..]}",
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "The code works once and lasts 5 minutes. Don't show it on stream: a paired phone can control the server.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
        });

        var dialog = new ContentDialog { XamlRoot = root, Title = "Pair a phone", Content = panel, CloseButtonText = "Cancel" };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => { if (pairing.Status != PairingStatus.Waiting) dialog.Hide(); };
        timer.Start();
        await ShowAsync(dialog);
        timer.Stop();
        pairing.CancelCode();
        return pairing.Status switch
        {
            PairingStatus.Expired => "The pairing code expired. Choose 'Pair a phone' for a new one.",
            PairingStatus.TooManyAttempts => "Pairing was cancelled after too many wrong codes. Choose 'Pair a phone' for a new one.",
            _ => null,
        };
    }

    /// <summary>Returns the entered text, or null if cancelled.</summary>
    public static async Task<string?> PromptAsync(XamlRoot root, string title, string label, string initial, string confirmText)
    {
        var box = new TextBox { Header = label, Text = initial, MinWidth = 360 };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = box,
            PrimaryButtonText = confirmText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await ShowAsync(dialog) == ContentDialogResult.Primary ? box.Text : null;
    }
}

internal static class Shell
{
    /// <summary>Opens a file, folder or URL with its default Windows handler.</summary>
    public static void Open(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    public static void ShowInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
}
