using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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
