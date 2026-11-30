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
        _ => kind.ToString(),
    };

    /// <summary>Order groups appear in when results tie.</summary>
    public static int SortOrder(this EntityKind kind) => kind switch
    {
        EntityKind.Item => 0,
        EntityKind.Npc => 1,
        EntityKind.Quest => 2,
        EntityKind.Zone => 3,
        EntityKind.Spell => 4,
        EntityKind.Object => 5,
        EntityKind.Faction => 6,
        _ => 99,
    };
}
