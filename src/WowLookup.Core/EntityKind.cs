namespace WowLookup.Core;

/// <summary>Every kind of thing the app can look up. The number is stored in the database, so never renumber.</summary>
public enum EntityKind
{
    Item = 1,
    Npc = 2,
    Quest = 3,
    Zone = 4,
    Spell = 5,
    Object = 6,
    Faction = 7,
    Instance = 8,
    Class = 9,
    Profession = 10,

    /// <summary>A list to browse (all zones, all dungeons ...). Has a page but no search entry.</summary>
    Directory = 11,
}

public static class EntityKindExtensions
{
    /// <summary>Plural label used for result group headings.</summary>
    public static string GroupLabel(this EntityKind kind) => kind switch
    {
        EntityKind.Item => "Items",
        EntityKind.Npc => "NPCs",
        EntityKind.Quest => "Quests",
        EntityKind.Zone => "Zones",
        EntityKind.Spell => "Spells",
        EntityKind.Object => "Objects",
        EntityKind.Faction => "Factions",
        EntityKind.Instance => "Dungeons and raids",
        EntityKind.Class => "Classes",
        EntityKind.Profession => "Professions",
        _ => kind.ToString(),
    };

    /// <summary>Order groups appear in when results tie.</summary>
    public static int SortOrder(this EntityKind kind) => kind switch
    {
        EntityKind.Item => 0,
        EntityKind.Npc => 1,
        EntityKind.Quest => 2,
        EntityKind.Zone => 3,
        EntityKind.Instance => 4,
        EntityKind.Spell => 5,
        EntityKind.Object => 6,
        EntityKind.Faction => 7,
        EntityKind.Class => 8,
        EntityKind.Profession => 9,
        _ => 99,
    };
}
