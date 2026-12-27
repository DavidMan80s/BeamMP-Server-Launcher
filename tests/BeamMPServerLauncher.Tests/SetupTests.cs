using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bmpl-settings-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public AppSettingsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void SettingsFromV020AreKept()
    {
        File.WriteAllText(FilePath, """
            { "ServerFolder": "D:\\Games\\Server", "ConfirmExitWhileRunning": false, "AutoRestartOnCrash": true,
              "ConsoleMaxLines": 500, "Theme": "Dark", "HidePublicIp": true, "RemoteEnabled": true, "RemotePort": 9000,
              "RemoteBindAddress": "0.0.0.0",
              "RemoteDevices": [ { "Id": "abc", "Name": "Phone", "TokenHash": "FF" } ] }
            """);
        AppSettings.Load(_dir).Save();
        var s = AppSettings.Load(_dir);
        Assert.Equal(@"D:\Games\Server", s.ServerFolder);
        Assert.False(s.ConfirmExitWhileRunning);
        Assert.True(s.AutoRestartOnCrash);
        Assert.Equal(500, s.ConsoleMaxLines);
        Assert.Equal("Dark", s.Theme);
        Assert.True(s.HidePublicIp);
        Assert.True(s.RemoteEnabled);
        Assert.Equal(9000, s.RemotePort);
        Assert.Equal("Phone", Assert.Single(s.RemoteDevices).Name);
    }

    [Fact]
    public void SettingsFromANewerVersionSurviveASave()
    {
        File.WriteAllText(FilePath, """{ "Theme": "Light", "FutureOption": { "a": 1 } }""");
        AppSettings.Load(_dir).Save();
        Assert.Contains("FutureOption", File.ReadAllText(FilePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"ServerFolder\": \"C:")]
    [InlineData("\0\0\0\0")]
    public void DamagedFileFallsBackToTheBackup(string damaged)
    {
        var s = AppSettings.Load(_dir);
        s.ServerFolder = @"C:\One"; s.Save();
        s.ServerFolder = @"C:\Two"; s.Save();
        File.WriteAllText(FilePath, damaged);

        var recovered = AppSettings.Load(_dir);
        Assert.Equal(@"C:\One", recovered.ServerFolder);

        recovered.Save(); // must not replace the good backup with the damaged file
        File.WriteAllText(FilePath, damaged);
        Assert.Equal(@"C:\One", AppSettings.Load(_dir).ServerFolder);
    }

    [Fact]
    public void EvenTheFirstSaveHasABackup()
    {
        var s = AppSettings.Load(_dir);
        s.ServerFolder = @"C:\One"; s.Save();
        File.WriteAllText(FilePath, "");
        Assert.Equal(@"C:\One", AppSettings.Load(_dir).ServerFolder);
    }

    [Fact]
    public void StoreVersionCopiesExistingSettingsOnlyOnce()
    {
        string store = Path.Combine(_dir, "store");
        AppSettings.CopyIfNew(_dir, store); // nothing to copy
        Assert.False(Directory.Exists(store));

        var exe = AppSettings.Load(_dir);
        exe.ServerFolder = @"C:\One"; exe.Save();
        AppSettings.CopyIfNew(_dir, store);
        Assert.Equal(@"C:\One", AppSettings.Load(store).ServerFolder);

        exe.ServerFolder = @"C:\Two"; exe.Save();
        AppSettings.CopyIfNew(_dir, store);
        Assert.Equal(@"C:\One", AppSettings.Load(store).ServerFolder);
    }

    [Fact]
    public void MissingFileGivesDefaultsAndNullsAreRepaired()
    {
        Assert.Null(AppSettings.Load(_dir).ServerFolder);
        File.WriteAllText(FilePath, """{ "RemoteDevices": null, "Theme": null, "RemoteBindAddress": null }""");
        var s = AppSettings.Load(_dir);
        Assert.Empty(s.RemoteDevices);
        Assert.Equal("Default", s.Theme);
        Assert.Equal("0.0.0.0", s.RemoteBindAddress);
    }
}

public class ServerLocationTests
{
    private static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    [Fact]
    public void RecommendedFolderIsFine() => Assert.Null(ServerLocation.Problem(ServerLocation.Recommended));

    [Fact]
    public void ProtectedAndHiddenFoldersAreRefused()
    {
        Assert.Contains("protects", ServerLocation.Problem(Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), "BeamMP")));
        Assert.Contains("protects", ServerLocation.Problem(Folder(Environment.SpecialFolder.Windows).ToUpperInvariant() + "\\"));
        Assert.Contains("app-data", ServerLocation.Problem(Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "x")));
    }

    [Theory]
    [InlineData(@"\\nas\share\server", "network")]
    [InlineData(@"C:\", "whole drive")]
    public void NetworkFoldersAndDriveRootsAreRefused(string path, string reason) =>
        Assert.Contains(reason, ServerLocation.Problem(path));

    [Fact]
    public void SimilarNamesAreNotMistakenForProtectedFolders() =>
        Assert.Null(ServerLocation.Problem(Folder(Environment.SpecialFolder.ProgramFiles) + "-BeamMP"));
}
