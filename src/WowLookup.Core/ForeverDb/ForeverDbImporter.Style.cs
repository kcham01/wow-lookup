using System.Globalization;
using System.Text.RegularExpressions;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

/// <summary>What every page shares in the clean-page style: colours, item kinds, linked sentences and maps.</summary>
public static partial class ForeverDbImporter
{
    private static Tone QualityTone(int quality) => quality switch
    {
        0 => Tone.Poor,
        1 => Tone.Common,
        2 => Tone.Uncommon,
        3 => Tone.Rare,
        4 => Tone.Epic,
        >= 5 => Tone.Legendary,
        _ => Tone.Default,
    };

    private static Tone ItemTone(ForeverDbIndex x, int id) => x.ItemQuality.TryGetValue(id, out var q) ? QualityTone(q) : Tone.Default;

    private static Tone SideTone(string? side) => side?.Trim().ToLowerInvariant() switch
    {
        "a" => Tone.Alliance,
        "h" => Tone.Horde,
        _ => Tone.Muted,
    };

    /// <summary>What kind of item it is, in a few words: "One-hand sword", "Mail chest", "Finger", "Potion".</summary>
    /// <summary>The game's quest item class (12), by the same tables as <see cref="ItemKindText"/>.</summary>
    internal static bool IsQuestItem(ForeverDbIndex x, int id) =>
        x.Gear.TryGetValue(id, out var g) ? g.Class == 12
        : GameIcons.Instance.ItemKinds.TryGetValue(id, out var c) ? c.Class == 12
        : FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k) ? k.Class == 12
        : ItemTooltips.Instance.Items.GetValueOrDefault(id)?.Binds == "Quest item";

    private static string? ItemKindText(ForeverDbIndex x, int id)
    {
        // The item's class, subclass and slot: ForeverDB's gear table, else the Forever client's Item table,
        // else QuestieDB's (Classic) class and subclass.
        int cls, sub, inv;
        if (x.Gear.TryGetValue(id, out var g)) (cls, sub, inv) = (g.Class, g.Subclass, g.Slot);
        else if (GameIcons.Instance.ItemKinds.TryGetValue(id, out var c)) (cls, sub, inv) = c;
        else if (FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k)) (cls, sub, inv) = (k.Class, k.Subclass, 0);
        else return RecipePrefix(x, id) is { } prefix ? prefix switch { "Plans" => "Blacksmithing plans", "Formula" => "Enchanting formula", _ => prefix } : null;

        var type = ItemTypes.Type(cls, sub);
        var slot = ItemTypes.Slot(inv);
        if (cls == 2 && type is not null)
        {
            if (type.StartsWith("Two-handed", StringComparison.Ordinal) || type is "Bow" or "Gun" or "Crossbow" or "Wand" or "Thrown" or "Polearm" or "Staff" or "Fishing pole")
                return type;
            return slot switch
            {
                "One-hand" => $"One-hand {type.ToLowerInvariant()}",
                "Main hand" => $"Main-hand {type.ToLowerInvariant()}",
                "Off hand" => $"Off-hand {type.ToLowerInvariant()}",
                "Two-hand" => $"Two-hand {type.ToLowerInvariant()}",
                _ => type,
            };
        }
        if (cls == 4)
        {
            if (inv is 16) return "Back";
            if (inv is 4 or 19 or 2 or 11 or 12 or 23) return slot;
            if (sub is >= 1 and <= 4 && slot is not null && type is not null) return $"{type} {slot.ToLowerInvariant()}";
            return type ?? slot;
        }
        return type ?? slot;
    }

    private static readonly string[] RecipePrefixes = { "Pattern", "Plans", "Formula", "Schematic", "Recipe", "Manual" };

    /// <summary>"Pattern" for "Pattern: Filigreed Pearly Gown": how the game names items that teach a recipe.</summary>
    private static string? RecipePrefix(ForeverDbIndex x, int id) =>
        x.ItemNames.TryGetValue(id, out var name) && name.IndexOf(':') is var colon and > 0 && RecipePrefixes.Contains(name[..colon]) ? name[..colon] : null;

    /// <summary>
    /// Something you wear or wield: a weapon (class 2) or armor (class 4, rings and trinkets included). ForeverDB's
    /// gear table only has items players have seen, so the Forever client's and QuestieDB's item classes are asked
    /// too; without them a raid boss's Classic-only epics were filed under "Other drops".
    /// </summary>
    private static bool IsGearItem(ForeverDbIndex x, int id) =>
        x.Gear.ContainsKey(id)
        || (GameIcons.Instance.ItemKinds.TryGetValue(id, out var c) ? c.Class is 2 or 4
            : FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k) && k.Class is 2 or 4);

    /// <summary>An item that teaches a recipe (QuestieDB's item class, or the game's "Pattern:" style name for new ones).</summary>
    private static bool IsRecipeItem(ForeverDbIndex x, int id) =>
        GameIcons.Instance.ItemKinds.TryGetValue(id, out var c) ? c.Class == 9
        : FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k) ? k.Class == 9
        : RecipePrefix(x, id) is not null;

    /// <summary>An item's icon (the game's file name), or null when the client has none.</summary>
    private static string? ItemIcon(int id) => GameIcons.Instance.ItemIcons.GetValueOrDefault(id);

    /// <summary>A spell's icon: a recipe shows what it makes; a class spell its own icon.</summary>
    private static string? SpellIcon(ForeverDbIndex x, int id) =>
        x.Recipes.TryGetValue(id, out var r) && r.Makes > 0 && ItemIcon(r.Makes) is { } product ? product
        : GameIcons.Instance.SpellIcons.TryGetValue(id, out var s) ? s.Icon
        : x.Recipes.TryGetValue(id, out var recipe) ? ProfessionIcon(recipe.Profession)
        : null;

    private static string? ProfessionIcon(string profession) => profession switch
    {
        "Alchemy" => "trade_alchemy",
        "Blacksmithing" => "trade_blacksmithing",
        "Enchanting" => "trade_engraving",
        "Engineering" => "trade_engineering",
        "Leatherworking" => "trade_leatherworking",
        "Tailoring" => "trade_tailoring",
        "Herbalism" => "trade_herbalism",
        "Mining" => "trade_mining",
        "Skinning" => "inv_misc_pelt_wolf_01",
        "Cooking" => "inv_misc_food_15",
        "First Aid" => "spell_holy_sealofsacrifice",
        "Fishing" => "trade_fishing",
        _ => null,
    };

    private static string ClassIcon(string token) => "classicon_" + token.ToLowerInvariant();

    /// <summary>
    /// Split a sentence into plain and linked pieces: each name from <paramref name="names"/> found in it (whole words,
    /// longest first, each once) becomes a link.
    /// </summary>
    private static List<PageText> Linkify(string text, IEnumerable<(string Name, PageLink? Link)> names)
    {
        var found = new List<(int Start, int Length, PageLink Link)>();
        foreach (var (name, link) in names.Where(n => n.Link is not null && n.Name.Length >= 3).DistinctBy(n => n.Name).OrderByDescending(n => n.Name.Length))
        {
            var m = Regex.Match(text, $@"(?<![\w']){Regex.Escape(name)}(?![\w])", RegexOptions.CultureInvariant);
            if (!m.Success || found.Any(f => m.Index < f.Start + f.Length && f.Start < m.Index + m.Length)) continue;
            found.Add((m.Index, m.Length, link!));
        }

        var pieces = new List<PageText>();
        var at = 0;
        foreach (var (start, length, link) in found.OrderBy(f => f.Start))
        {
            if (start > at) pieces.Add(new PageText { Text = text[at..start] });
            pieces.Add(new PageText { Text = text.Substring(start, length), Link = link });
            at = start + length;
        }
        if (at < text.Length) pieces.Add(new PageText { Text = text[at..] });
        return pieces;
    }

    /// <summary>Plain text and links put together into a summary sentence.</summary>
    private static List<PageText> Sentence(params object?[] parts)
    {
        var list = new List<PageText>();
        foreach (var part in parts)
        {
            switch (part)
            {
                case null: break;
                case string s when s.Length > 0: list.Add(new PageText { Text = s }); break;
                case PageText t: list.Add(t); break;
            }
        }
        return list;
    }

    private static PageText LinkText(string text, PageLink? link) => new() { Text = text, Link = link };

    /// <summary>The map where most of these places are, with a marker for each place on it.</summary>
    private static string Where(PageContext c, Spot spot) =>
        string.Create(CultureInfo.InvariantCulture, $"{c.X.ZoneName(spot.Map) ?? "Map " + spot.Map} · {spot.X:0.0}, {spot.Y:0.0}");

    private static string LevelRange(int lo, int hi) => lo == hi || hi <= 0 ? $"{lo}" : $"{lo}–{hi}";

    /// <summary>"Level 60" or "Levels 40–45".</summary>
    private static string LevelsTag(int lo, int hi) => (lo == hi || hi <= 0 ? "Level " : "Levels ") + LevelRange(lo, hi);

    private static string Plural(int count, string one, string? many = null) =>
        count == 1 ? $"1 {one}" : $"{count.ToString("N0", CultureInfo.InvariantCulture)} {many ?? one + "s"}";
}
