using BeamMPServerLauncher.Models;
using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Tests;

public class TomlDocumentTests
{
    // Shape of the file BeamMP-Server v3.9.3 generates (AuthKey replaced with a dummy).
    private const string Sample = """
        # This is the BeamMP-Server config file.
        # Help & Documentation: `https://docs.beammp.com/server/server-maintenance/`
        [General]
        Port = 30814
        # AuthKey has to be filled out in order to run the server
        AuthKey = "00000000-0000-0000-0000-000000000000"
        AllowGuests = true
        LogChat = true
        Debug = false
        IP = "::"
        Private = true
        InformationPacket = true
        Name = "My Test Server"
        Tags = "Freeroam"
        MaxCars = 1
        MaxPlayers = 3
        Map = "/levels/west_coast_usa/info.json"
        Description = "BeamMP Default Description"
        ResourceFolder = "Resources"

        [Misc]
        # Hides the periodic update message.
        ImScaredOfUpdates = true
        UpdateReminderTime = "30s"

        """;

    [Fact]
    public void Unchanged_document_round_trips_exactly()
    {
        var doc = TomlDocument.Parse(Sample);
        Assert.Equal(Sample, doc.ToString());
    }

    [Fact]
    public void Crlf_line_endings_are_preserved()
    {
        string crlf = Sample.Replace("\r\n", "\n").Replace("\n", "\r\n");
        var doc = TomlDocument.Parse(crlf);
        doc.Set("General", "Port", 40000L);
        Assert.Contains("Port = 40000\r\n", doc.ToString());
        Assert.DoesNotContain("\r\r", doc.ToString());
    }

    [Fact]
    public void Reads_typed_values()
    {
        var doc = TomlDocument.Parse(Sample);
        Assert.Equal(30814, doc.GetInt("General", "Port"));
        Assert.Equal(true, doc.GetBool("General", "AllowGuests"));
        Assert.Equal("::", doc.GetString("General", "IP"));
        Assert.Equal("30s", doc.GetString("Misc", "UpdateReminderTime"));
        Assert.Null(doc.Get("General", "UpdateReminderTime")); // wrong section
    }

    [Fact]
    public void Set_only_changes_the_value_and_keeps_comments()
    {
        var doc = TomlDocument.Parse(Sample);
        doc.Set("General", "Name", "My \"Cool\" Server");
        string result = doc.ToString();
        Assert.Contains("Name = \"My \\\"Cool\\\" Server\"", result);
        Assert.Contains("# AuthKey has to be filled out in order to run the server", result);
        Assert.Equal("My \"Cool\" Server", TomlDocument.Parse(result).GetString("General", "Name"));
        // Every other line is untouched.
        var before = Sample.Split('\n');
        var after = result.Split('\n');
        Assert.Equal(before.Length, after.Length);
        Assert.Single(before.Zip(after), p => p.First != p.Second);
    }

    [Fact]
    public void Trailing_comment_on_a_value_line_is_kept()
    {
        var doc = TomlDocument.Parse("[General]\nMaxCars = 1 # per player\nName = \"a\" # the name\n");
        doc.Set("General", "MaxCars", 4L);
        doc.Set("General", "Name", "b");
        Assert.Equal("[General]\nMaxCars = 4 # per player\nName = \"b\" # the name\n", doc.ToString());
    }

    [Fact]
    public void Missing_key_is_added_to_its_section()
    {
        var doc = TomlDocument.Parse(Sample);
        doc.Set("Misc", "SendErrors", false);
        var reparsed = TomlDocument.Parse(doc.ToString());
        Assert.Equal(false, reparsed.GetBool("Misc", "SendErrors"));
        Assert.Null(reparsed.Get("General", "SendErrors"));
    }

    [Fact]
    public void Missing_section_is_appended()
    {
        var doc = TomlDocument.Parse("[General]\nPort = 1\n");
        doc.Set("Misc", "UpdateReminderTime", "1h");
        Assert.Equal("[General]\nPort = 1\n\n[Misc]\nUpdateReminderTime = \"1h\"\n", doc.ToString());
    }

    [Fact]
    public void Plugin_sections_and_arrays_are_left_alone()
    {
        const string text = "[General]\nPort = 1\n\n[MyPlugin]\nList = [1, 2, 3]\nPort = 99\n";
        var doc = TomlDocument.Parse(text);
        doc.Set("General", "Port", 2L);
        Assert.Equal(text.Replace("Port = 1\n", "Port = 2\n"), doc.ToString());
        Assert.Equal(99, doc.GetInt("MyPlugin", "Port"));
    }

    [Fact]
    public void Literal_and_escaped_strings_are_read()
    {
        var doc = TomlDocument.Parse("[General]\nAuthKey = 'abc-123'\nDescription = \"line^pnext \\u00e9\"\n");
        Assert.Equal("abc-123", doc.GetString("General", "AuthKey"));
        Assert.Equal("line^pnext é", doc.GetString("General", "Description"));
    }

    [Fact]
    public void Save_writes_atomically_and_keeps_a_backup()
    {
        string dir = Directory.CreateTempSubdirectory("toml-test").FullName;
        try
        {
            string path = Path.Combine(dir, "ServerConfig.toml");
            File.WriteAllText(path, Sample);
            var doc = TomlDocument.Load(path);
            doc.Set("General", "MaxPlayers", 10L);
            doc.Save(path);
            Assert.Equal(10, TomlDocument.Load(path).GetInt("General", "MaxPlayers"));
            Assert.Equal(Sample, File.ReadAllText(path + ".bak"));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

public class ServerConfigTests
{
    [Fact]
    public void Load_edit_save_changes_only_edited_lines()
    {
        string dir = Directory.CreateTempSubdirectory("cfg-test").FullName;
        try
        {
            string path = Path.Combine(dir, ServerConfig.FileName);
            string original = "# header\n[General]\nName = \"Old\"\nPort = 30814\nMap = \"/levels/italy/info.json\"\n\n[Misc]\nImScaredOfUpdates = false\nUpdateReminderTime = \"30s\"\n";
            File.WriteAllText(path, original);

            var cfg = ServerConfig.Load(path);
            Assert.Equal("Old", cfg.Name);
            Assert.Equal("/levels/italy/info.json", cfg.Map);
            cfg.Name = "New";
            cfg.Save(path);

            string saved = File.ReadAllText(path);
            // Keys that were missing from the file get added, but nothing existing is reordered or lost.
            Assert.StartsWith("# header\n[General]\nName = \"New\"\nPort = 30814\nMap = \"/levels/italy/info.json\"\n", saved);
            Assert.Contains("[Misc]\nImScaredOfUpdates = false\nUpdateReminderTime = \"30s\"", saved);
            Assert.Equal("New", ServerConfig.Load(path).Name);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("30s", true)]
    [InlineData("0.5min", true)]
    [InlineData("2h", true)]
    [InlineData("30", false)]
    [InlineData("1 day", false)]
    public void Validates_update_reminder_time(string value, bool valid)
    {
        var cfg = new ServerConfig { AuthKey = "x", UpdateReminderTime = value };
        Assert.Equal(valid, !cfg.Validate().Any(e => e.Contains("reminder", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Map_folder_is_extracted_from_config_value()
    {
        Assert.Equal("italy", MapInfo.FolderFromConfigValue("/levels/italy/info.json"));
        Assert.Null(MapInfo.FolderFromConfigValue("italy"));
    }

    [Fact]
    public void Tags_split_and_join()
    {
        Assert.Equal(["Freeroam", "Racing"], ServerTags.Split(" Freeroam, Racing ,,"));
        Assert.Equal("A,B", ServerTags.Join(["A", "B"]));
    }
}
