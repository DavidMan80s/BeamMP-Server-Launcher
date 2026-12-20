namespace BeamMPServerLauncher.Services;

public sealed record ClientMod(string FileName, string FullPath, long SizeBytes, bool Enabled, IReadOnlyList<string> Levels)
{
    public string SizeText => SizeBytes switch
    {
        >= 1L << 30 => $"{SizeBytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{SizeBytes / (double)(1L << 20):0.0} MB",
        _ => $"{SizeBytes / 1024.0:0} KB",
    };
    public string Kind => Levels.Count > 0 ? $"Map ({string.Join(", ", Levels)})" : "Mod";
}

public sealed record ServerPlugin(string Name, string FullPath, bool Enabled, int LuaFileCount)
{
    public string Summary => $"{LuaFileCount} Lua file{(LuaFileCount == 1 ? "" : "s")}";
}

/// <summary>
/// Manages the Resources folder layout BeamMP-Server uses:
///   Resources/Client  - .zip mods sent to players (vehicles, maps...)
///   Resources/Server  - one sub-folder per server-side Lua plugin
/// Disabled items are moved to sibling "Client.disabled" / "Server.disabled"
/// folders that the server does not read, so nothing is ever deleted to disable it.
/// </summary>
public sealed class ModManager(string resourcesRoot)
{
    public string ClientFolder => Path.Combine(resourcesRoot, "Client");
    public string ServerFolder => Path.Combine(resourcesRoot, "Server");
    public string ClientDisabledFolder => Path.Combine(resourcesRoot, "Client.disabled");
    public string ServerDisabledFolder => Path.Combine(resourcesRoot, "Server.disabled");

    public static string ResolveResourcesRoot(string serverFolder, string resourceFolderSetting) =>
        Path.GetFullPath(Path.IsPathRooted(resourceFolderSetting)
            ? resourceFolderSetting
            : Path.Combine(serverFolder, resourceFolderSetting));

    public List<ClientMod> GetClientMods()
    {
        var list = new List<ClientMod>();
        AddClientMods(list, ClientFolder, true);
        AddClientMods(list, ClientDisabledFolder, false);
        return list.OrderBy(m => m.FileName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddClientMods(List<ClientMod> list, string folder, bool enabled)
    {
        if (!Directory.Exists(folder)) return;
        var levelsByZip = MapCatalog.ScanModMaps(folder)
            .GroupBy(m => m.SourceZip!)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(m => m.FolderName).ToList());
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.zip"))
        {
            list.Add(new ClientMod(file.Name, file.FullName, file.Length, enabled,
                levelsByZip.GetValueOrDefault(file.FullName, [])));
        }
    }

    public List<ServerPlugin> GetServerPlugins()
    {
        var list = new List<ServerPlugin>();
        AddPlugins(list, ServerFolder, true);
        AddPlugins(list, ServerDisabledFolder, false);
        return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddPlugins(List<ServerPlugin> list, string folder, bool enabled)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories())
        {
            int lua = dir.EnumerateFiles("*.lua", System.IO.SearchOption.AllDirectories).Count();
            list.Add(new ServerPlugin(dir.Name, dir.FullName, enabled, lua));
        }
    }

    /// <summary>Copies .zip files into Resources/Client. Returns the names that were skipped.</summary>
    public List<string> AddClientMods(IEnumerable<string> zipPaths, bool overwrite)
    {
        Directory.CreateDirectory(ClientFolder);
        var skipped = new List<string>();
        foreach (string path in zipPaths)
        {
            string name = Path.GetFileName(path);
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add($"{name} (only .zip files are accepted)");
                continue;
            }
            string dest = Path.Combine(ClientFolder, name);
            if (File.Exists(dest) && !overwrite)
            {
                skipped.Add($"{name} (already installed)");
                continue;
            }
            File.Copy(path, dest, overwrite);
        }
        return skipped;
    }

    /// <summary>Copies a plugin folder into Resources/Server.</summary>
    public void AddServerPlugin(string sourceFolder)
    {
        var source = new DirectoryInfo(sourceFolder);
        if (!source.EnumerateFiles("*.lua", System.IO.SearchOption.AllDirectories).Any())
            throw new InvalidOperationException("That folder has no .lua files, so it doesn't look like a BeamMP server plugin.");
        string dest = Path.Combine(ServerFolder, source.Name);
        if (Directory.Exists(dest))
            throw new InvalidOperationException($"A plugin named '{source.Name}' is already installed.");
        CopyDirectory(source.FullName, dest);
    }

    public void SetEnabled(ClientMod mod, bool enabled)
    {
        if (mod.Enabled == enabled) return;
        string folder = enabled ? ClientFolder : ClientDisabledFolder;
        Directory.CreateDirectory(folder);
        File.Move(mod.FullPath, Path.Combine(folder, mod.FileName));
    }

    public void SetEnabled(ServerPlugin plugin, bool enabled)
    {
        if (plugin.Enabled == enabled) return;
        string folder = enabled ? ServerFolder : ServerDisabledFolder;
        Directory.CreateDirectory(folder);
        Directory.Move(plugin.FullPath, Path.Combine(folder, plugin.Name));
    }

    /// <summary>Removes by sending to the Recycle Bin, so mistakes can be undone.</summary>
    public static void Recycle(ClientMod mod) => RecycleBin.Send(mod.FullPath);

    public static void Recycle(ServerPlugin plugin) => RecycleBin.Send(plugin.FullPath);

    private static void CopyDirectory(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)));
        foreach (string dir in Directory.EnumerateDirectories(source))
            CopyDirectory(dir, Path.Combine(dest, Path.GetFileName(dir)));
    }
}
