using System.IO;
using System.Text.Json;

namespace WowLookup.App;

/// <summary>The few choices the app remembers, in "settings.json" beside the database (so it stays portable).</summary>
public sealed class AppSettings
{
    /// <summary>"A" (Alliance) or "H" (Horde): the faction whose quests, NPCs and items the pages show.</summary>
    public string Faction { get; set; } = "H";

    /// <summary>Your class, as the game's class id (1 Warrior, 4 Rogue, 11 Druid); 0 shows every class's quests and spells.</summary>
    public int ClassId { get; set; }

    /// <summary>How recipes were last sorted on a profession page: 0 by skill rank, 1 by type.</summary>
    public int RecipeSort { get; set; }

    private static string FilePath => Path.Combine(AppPaths.DataFolder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) is { } settings)
            {
                if (settings.Faction is not ("A" or "H")) settings.Faction = "H";
                return settings;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing or unreadable file means the defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not being able to save a setting isn't worth interrupting anyone for.
        }
    }
}
