using WowLookup.Core.Lua;

namespace WowLookup.Core.ForeverDb;

/// <summary>Which ForeverDB data an import came from.</summary>
/// <param name="DataVersion">ForeverDB's data version, e.g. "2026-11-30.70807d98". Changes whenever the data changes.</param>
/// <param name="GameBuild">The WoW Forever client build the data was read from, e.g. "1.60.1.71139".</param>
/// <param name="AddonVersion">The addon's version, e.g. "0.78.0".</param>
public sealed record ForeverDbInfo(string Folder, string DataVersion, string GameBuild, string AddonVersion);

/// <summary>Finds and checks the ForeverDB addon folder on the PC.</summary>
public static class ForeverDbFolder
{
    /// <summary>Credit line ForeverDB's licence asks for wherever its data is shown.</summary>
    public const string Credit = "Data from ForeverDB.net (https://foreverdb.net)";

    /// <summary>
    /// True when the folder looks like ForeverDB: it has ForeverDB.toc and Data\Meta.lua.
    /// Accepts the ForeverDB folder itself or a folder that contains it (such as AddOns).
    /// </summary>
    public static string? Resolve(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return null;

        foreach (var candidate in new[] { path, Path.Combine(path, "ForeverDB") })
        {
            if (File.Exists(Path.Combine(candidate, "ForeverDB.toc")) &&
                File.Exists(Path.Combine(candidate, "Data", "Meta.lua")))
            {
                return Path.GetFullPath(candidate);
            }
        }
        return null;
    }

    /// <summary>
    /// Look for ForeverDB in the usual World of Warcraft install places. Every game version lives in its own
    /// folder such as "_classic_era_" or "_anniversary_", so each "_name_" folder under the install is checked.
    /// </summary>
    public static string? FindInstalled(IEnumerable<string>? extraInstallRoots = null)
    {
        var roots = new List<string>();
        if (extraInstallRoots is not null) roots.AddRange(extraInstallRoots);

        foreach (var drive in SafeDrives())
        {
            roots.Add(Path.Combine(drive, "Program Files (x86)", "World of Warcraft"));
            roots.Add(Path.Combine(drive, "Program Files", "World of Warcraft"));
            roots.Add(Path.Combine(drive, "World of Warcraft"));
            roots.Add(Path.Combine(drive, "Games", "World of Warcraft"));
        }

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;

            IEnumerable<string> flavours;
            try
            {
                flavours = Directory.EnumerateDirectories(root, "_*_");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            // Prefer a folder whose name mentions Forever.
            foreach (var flavour in flavours.OrderByDescending(f => Path.GetFileName(f).Contains("forever", StringComparison.OrdinalIgnoreCase)))
            {
                var found = Resolve(Path.Combine(flavour, "Interface", "AddOns"));
                if (found is not null) return found;
            }
        }

        return null;
    }

    /// <summary>Read the data version, game build and addon version from Data\Meta.lua.</summary>
    public static ForeverDbInfo ReadInfo(string folder)
    {
        var meta = LuaDataReader.ReadFile(Path.Combine(folder, "Data", "Meta.lua"));
        if (meta.GetValueOrDefault("meta") is not LuaTable table)
            throw new FormatException("ForeverDB's Data\\Meta.lua has no meta table.");

        return new ForeverDbInfo(
            folder,
            table.String("version") ?? "unknown",
            table.String("build") ?? "unknown",
            table.String("addon") ?? "unknown");
    }

    private static IEnumerable<string> SafeDrives()
    {
        try
        {
            return DriveInfo.GetDrives()
                .Where(d => d.DriveType is DriveType.Fixed && d.IsReady)
                .Select(d => d.RootDirectory.FullName)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
