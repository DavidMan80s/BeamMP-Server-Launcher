using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Models;

/// <summary>
/// Typed view of the keys BeamMP-Server v3.x writes to ServerConfig.toml.
/// Defaults match a freshly generated file. Anything not listed here
/// (comments, plugin sections, future keys) is preserved untouched by <see cref="TomlDocument"/>.
/// </summary>
public sealed class ServerConfig
{
    public const string FileName = "ServerConfig.toml";
    private const string General = "General";
    private const string Misc = "Misc";

    // Limits from https://docs.beammp.com/server/manual/
    public const int NameMaxLength = 250;
    public const int DescriptionMaxLength = 1000;
    public const int MapMaxLength = 100;
    public const int TagsMaxLength = 100;

    public string Name { get; set; } = "BeamMP Server";
    public int Port { get; set; } = 30814;
    public string AuthKey { get; set; } = "";
    public bool AllowGuests { get; set; } = true;
    public bool LogChat { get; set; } = true;
    public bool Debug { get; set; }
    public string IP { get; set; } = "::";
    public bool Private { get; set; } = true;
    public bool InformationPacket { get; set; } = true;
    public string Map { get; set; } = "/levels/gridmap_v2/info.json";
    public string Description { get; set; } = "BeamMP Default Description";
    public int MaxCars { get; set; } = 1;
    public int MaxPlayers { get; set; } = 8;
    public string ResourceFolder { get; set; } = "Resources";
    public string Tags { get; set; } = "Freeroam";
    public bool ImScaredOfUpdates { get; set; }
    public string UpdateReminderTime { get; set; } = "30s";

    private TomlDocument _document = TomlDocument.Empty();

    public static ServerConfig Load(string path)
    {
        var doc = TomlDocument.Load(path);
        var defaults = new ServerConfig();
        return new ServerConfig
        {
            _document = doc,
            Name = doc.GetString(General, nameof(Name)) ?? defaults.Name,
            Port = (int)(doc.GetInt(General, nameof(Port)) ?? defaults.Port),
            AuthKey = doc.GetString(General, nameof(AuthKey)) ?? defaults.AuthKey,
            AllowGuests = doc.GetBool(General, nameof(AllowGuests)) ?? defaults.AllowGuests,
            LogChat = doc.GetBool(General, nameof(LogChat)) ?? defaults.LogChat,
            Debug = doc.GetBool(General, nameof(Debug)) ?? defaults.Debug,
            IP = doc.GetString(General, nameof(IP)) ?? defaults.IP,
            Private = doc.GetBool(General, nameof(Private)) ?? defaults.Private,
            InformationPacket = doc.GetBool(General, nameof(InformationPacket)) ?? defaults.InformationPacket,
            Map = doc.GetString(General, nameof(Map)) ?? defaults.Map,
            Description = doc.GetString(General, nameof(Description)) ?? defaults.Description,
            MaxCars = (int)(doc.GetInt(General, nameof(MaxCars)) ?? defaults.MaxCars),
            MaxPlayers = (int)(doc.GetInt(General, nameof(MaxPlayers)) ?? defaults.MaxPlayers),
            ResourceFolder = doc.GetString(General, nameof(ResourceFolder)) ?? defaults.ResourceFolder,
            Tags = doc.GetString(General, nameof(Tags)) ?? defaults.Tags,
            ImScaredOfUpdates = doc.GetBool(Misc, nameof(ImScaredOfUpdates)) ?? defaults.ImScaredOfUpdates,
            UpdateReminderTime = doc.GetString(Misc, nameof(UpdateReminderTime)) ?? defaults.UpdateReminderTime,
        };
    }

    /// <summary>Writes only the values that differ from the file, so the rest of it stays byte-for-byte identical.</summary>
    public void Save(string path)
    {
        Apply(General, nameof(Name), Name);
        Apply(General, nameof(Port), (long)Port);
        Apply(General, nameof(AuthKey), AuthKey);
        Apply(General, nameof(AllowGuests), AllowGuests);
        Apply(General, nameof(LogChat), LogChat);
        Apply(General, nameof(Debug), Debug);
        Apply(General, nameof(IP), IP);
        Apply(General, nameof(Private), Private);
        Apply(General, nameof(InformationPacket), InformationPacket);
        Apply(General, nameof(Map), Map);
        Apply(General, nameof(Description), Description);
        Apply(General, nameof(MaxCars), (long)MaxCars);
        Apply(General, nameof(MaxPlayers), (long)MaxPlayers);
        Apply(General, nameof(ResourceFolder), ResourceFolder);
        Apply(General, nameof(Tags), Tags);
        Apply(Misc, nameof(ImScaredOfUpdates), ImScaredOfUpdates);
        Apply(Misc, nameof(UpdateReminderTime), UpdateReminderTime);
        _document.Save(path);
    }

    private void Apply(string section, string key, object value)
    {
        object? existing = _document.Get(section, key);
        if (existing is not null && existing.Equals(value)) return;
        _document.Set(section, key, value);
    }

    /// <summary>Returns human-readable problems, empty if the config looks valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(AuthKey))
            errors.Add("AuthKey is empty. The server will not start without one (get it from keymaster.beammp.com).");
        if (Port is < 1024 or > 65535)
            errors.Add("Port must be between 1024 and 65535.");
        if (MaxPlayers < 1) errors.Add("Max players must be at least 1.");
        if (MaxCars < 1) errors.Add("Max cars per player must be at least 1.");
        if (Name.Length > NameMaxLength) errors.Add($"Name is longer than {NameMaxLength} characters.");
        if (Description.Length > DescriptionMaxLength) errors.Add($"Description is longer than {DescriptionMaxLength} characters.");
        if (Map.Length > MapMaxLength) errors.Add($"Map path is longer than {MapMaxLength} characters.");
        if (Tags.Length > TagsMaxLength) errors.Add($"Tags are longer than {TagsMaxLength} characters.");
        if (!Map.StartsWith("/levels/", StringComparison.Ordinal))
            errors.Add("Map should look like /levels/<name>/info.json.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(UpdateReminderTime, @"^\d+(\.\d+)?(s|min|h|d)$"))
            errors.Add("Update reminder time must be a number followed by s, min, h or d (e.g. 30s).");
        return errors;
    }
}
