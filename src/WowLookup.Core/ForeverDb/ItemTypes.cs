namespace WowLookup.Core.ForeverDb;

/// <summary>The game's names for item qualities, slots, classes, subclasses and the stats ForeverDB's gear data uses.</summary>
internal static class ItemTypes
{
    public static readonly string[] Qualities = { "Poor", "Common", "Uncommon", "Rare", "Epic", "Legendary", "Artifact" };

    public static string? Quality(int quality) => quality >= 0 && quality < Qualities.Length ? Qualities[quality] : null;

    /// <summary>The game's inventory type: where an item is worn.</summary>
    public static string? Slot(int inv) => inv switch
    {
        1 => "Head",
        2 => "Neck",
        3 => "Shoulder",
        4 => "Shirt",
        5 or 20 => "Chest",
        6 => "Waist",
        7 => "Legs",
        8 => "Feet",
        9 => "Wrist",
        10 => "Hands",
        11 => "Finger",
        12 => "Trinket",
        13 => "One-hand",
        14 => "Off hand",
        15 => "Ranged",
        16 => "Back",
        17 => "Two-hand",
        18 => "Bag",
        19 => "Tabard",
        21 => "Main hand",
        22 => "Off hand",
        23 => "Held in off hand",
        24 => "Ammo",
        25 => "Thrown",
        26 => "Ranged",
        28 => "Relic",
        _ => null,
    };

    /// <summary>The item's type in the game's words ("Mail", "One-handed sword", "Potion" ...).</summary>
    public static string? Type(int cls, int sub) => (cls, sub) switch
    {
        (2, 0) => "Axe",
        (2, 1) => "Two-handed axe",
        (2, 2) => "Bow",
        (2, 3) => "Gun",
        (2, 4) => "Mace",
        (2, 5) => "Two-handed mace",
        (2, 6) => "Polearm",
        (2, 7) => "Sword",
        (2, 8) => "Two-handed sword",
        (2, 10) => "Staff",
        (2, 13) => "Fist weapon",
        (2, 14) => "Weapon",
        (2, 15) => "Dagger",
        (2, 16) => "Thrown",
        (2, 17) => "Spear",
        (2, 18) => "Crossbow",
        (2, 19) => "Wand",
        (2, 20) => "Fishing pole",
        (4, 0) => null,
        (4, 1) => "Cloth",
        (4, 2) => "Leather",
        (4, 3) => "Mail",
        (4, 4) => "Plate",
        (4, 5) => "Buckler",
        (4, 6) => "Shield",
        (4, 7) => "Libram",
        (4, 8) => "Idol",
        (4, 9) => "Totem",
        (0, _) => "Consumable",
        (1, 0) => "Bag",
        (1, 1) => "Soul bag",
        (1, 2) => "Herb bag",
        (1, 3) => "Enchanting bag",
        (1, _) => "Bag",
        (5, _) => "Reagent",
        (6, 2) => "Arrows",
        (6, 3) => "Bullets",
        (6, _) => "Ammo",
        (7, 0) => "Trade goods",
        (7, 1) => "Parts",
        (7, 2) => "Explosive",
        (7, 3) => "Device",
        (7, _) => "Trade goods",
        (9, 0) => "Book",
        (9, 1) => "Leatherworking pattern",
        (9, 2) => "Tailoring pattern",
        (9, 3) => "Engineering schematic",
        (9, 4) => "Blacksmithing plans",
        (9, 5) => "Cooking recipe",
        (9, 6) => "Alchemy recipe",
        (9, 7) => "First Aid manual",
        (9, 8) => "Enchanting formula",
        (9, 9) => "Fishing book",
        (9, _) => "Recipe",
        (11, 2) => "Quiver",
        (11, 3) => "Ammo pouch",
        (11, _) => "Quiver",
        (12, _) => "Quest item",
        (13, _) => "Key",
        (15, 0) => "Junk",
        (15, _) => "Miscellaneous",
        _ => null,
    };

    /// <summary>
    /// ForeverDB's stat numbers, as its addon names them (Auto.lua, GearFinder.lua), plus the game's resistance and
    /// regeneration numbers (the client's item mod types) and the profession and slaying bonuses checked against
    /// items that have them (Herbalist's Gloves, Felbane swords, Argent Crusader ...). Numbers not here are left out.
    /// </summary>
    public static string? Stat(int stat) => stat switch
    {
        3 => "Agility",
        4 => "Strength",
        5 => "Intellect",
        6 => "Spirit",
        7 => "Stamina",
        12 => "Defense",
        13 => "Dodge",
        14 => "Parry",
        15 => "Block",
        31 => "Hit",
        32 => "Critical strike",
        36 => "Haste",
        37 => "Expertise",
        38 => "Attack power",
        39 => "Ranged attack power",
        41 => "Healing",
        42 => "Spell damage",
        43 => "Mana every 5 sec",
        45 => "Spell power",
        46 => "Health every 5 sec",
        47 => "Spell penetration",
        48 => "Block value",
        50 => "Armor",
        51 => "Fire resistance",
        52 => "Frost resistance",
        54 => "Shadow resistance",
        55 => "Nature resistance",
        56 => "Arcane resistance",
        84 => "Holy damage",
        85 => "Fire damage",
        86 => "Nature damage",
        87 => "Frost damage",
        88 => "Shadow damage",
        89 => "Arcane damage",
        112 => "Herbalism",
        113 => "Mining",
        114 => "Skinning",
        117 => "Fishing",
        124 => "All resistances",
        127 => "Attack power against Demons",
        128 => "Attack power against Undead",
        129 => "Attack power against Dragonkin",
        131 => "Attack power against Beasts",
        135 => "Spell damage against Demons",
        136 => "Spell damage against Undead",
        _ => null,
    };

    /// <summary>Classes in the game's order, matching their bit in a class mask (1 Warrior, 2 Paladin, 4 Hunter ...).</summary>
    public static readonly (string Token, string Name)[] Classes =
    {
        ("WARRIOR", "Warrior"), ("PALADIN", "Paladin"), ("HUNTER", "Hunter"), ("ROGUE", "Rogue"), ("PRIEST", "Priest"),
        ("", ""), ("SHAMAN", "Shaman"), ("MAGE", "Mage"), ("WARLOCK", "Warlock"), ("", ""), ("DRUID", "Druid"),
    };

    public static string ClassName(string token) => Classes.FirstOrDefault(c => c.Token == token).Name is { Length: > 0 } name ? name : token;
}
