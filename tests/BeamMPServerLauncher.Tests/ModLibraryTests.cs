using System.IO.Compression;
using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Tests;

public class ModLibraryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("modlib-test").FullName;
    private string Resources => Path.Combine(_dir, "Resources");

    public void Dispose() => Directory.Delete(_dir, true);

    private string MakeZip(params string[] entries)
    {
        string path = Path.Combine(_dir, Guid.NewGuid() + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (string e in entries)
        {
            var entry = zip.CreateEntry(e);
            if (!e.EndsWith('/')) using (var w = new StreamWriter(entry.Open())) w.Write("x");
        }
        return path;
    }

    [Fact]
    public void BeamJoy_style_layout_maps_client_and_server()
    {
        // Same shape as BeamJoy-Revived-2.3.0.zip
        string zip = MakeZip("Client/", "Client/BJ.zip", "RELEASE_NOTES.md", "Server/", "Server/BeamJoyServer/BeamJoyServer.lua",
            "Server/BeamJoyServer/api/BeamJoyAPI.lua", "Server/BeamJoyServerHooks/BeamJoyServerHooks.lua");
        var items = ModLibrary.ExtractRelease(zip, Resources);

        Assert.Equal(["Client/BJ.zip", "Server/BeamJoyServer", "Server/BeamJoyServerHooks"], items.Order());
        Assert.True(File.Exists(Path.Combine(Resources, "Client", "BJ.zip")));
        Assert.True(File.Exists(Path.Combine(Resources, "Server", "BeamJoyServer", "api", "BeamJoyAPI.lua")));
        Assert.False(File.Exists(Path.Combine(Resources, "RELEASE_NOTES.md")));
    }

    [Fact]
    public void Chase_style_layout_puts_root_zip_in_client_and_skips_loose_server_files()
    {
        // Same shape as Chases_mode_server_client.zip
        string zip = MakeZip("Chases_Mode.zip", "Server/", "Server/chases/", "Server/chases/chases.lua", "Server/README.md");
        var items = ModLibrary.ExtractRelease(zip, Resources);

        Assert.Equal(["Client/Chases_Mode.zip", "Server/chases"], items.Order());
        Assert.True(File.Exists(Path.Combine(Resources, "Client", "Chases_Mode.zip")));
        Assert.True(File.Exists(Path.Combine(Resources, "Server", "chases", "chases.lua")));
        Assert.False(File.Exists(Path.Combine(Resources, "Server", "README.md")));
    }

    [Fact]
    public void Single_wrapper_folder_is_unwrapped()
    {
        string zip = MakeZip("Resources/Client/mod.zip", "Resources/Server/plug/main.lua");
        var items = ModLibrary.ExtractRelease(zip, Resources);
        Assert.Equal(["Client/mod.zip", "Server/plug"], items.Order());
    }

    [Fact]
    public void Update_overwrites_files_but_keeps_other_plugin_data()
    {
        string data = Path.Combine(Resources, "Server", "BeamJoyServer", "userdata.json");
        Directory.CreateDirectory(Path.GetDirectoryName(data)!);
        File.WriteAllText(data, "keep me");
        ModLibrary.ExtractRelease(MakeZip("Server/BeamJoyServer/BeamJoyServer.lua"), Resources);
        Assert.Equal("keep me", File.ReadAllText(data));
    }

    [Fact]
    public void Zip_slip_paths_are_rejected()
    {
        string zip = MakeZip("Server/evil/../../../../outside.lua", "Server/ok/main.lua");
        Assert.Throws<InvalidDataException>(() => ModLibrary.ExtractRelease(zip, Resources));
        Assert.False(File.Exists(Path.Combine(_dir, "outside.lua")));
    }

    [Fact]
    public void Archive_without_beammp_files_is_rejected()
    {
        Assert.Throws<InvalidDataException>(() => ModLibrary.ExtractRelease(MakeZip("README.md", "docs/a.txt"), Resources));
    }

    [Fact]
    public void Catalog_entries_are_complete()
    {
        Assert.NotEmpty(ModLibrary.Mods);
        Assert.All(ModLibrary.Mods, m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Author));
            Assert.False(string.IsNullOrWhiteSpace(m.License));
            Assert.Matches(@"^[\w.-]+/[\w.-]+$", m.Repository);
        });
        Assert.Equal(ModLibrary.Mods.Length, ModLibrary.Mods.Select(m => m.Id).Distinct().Count());
    }
}
