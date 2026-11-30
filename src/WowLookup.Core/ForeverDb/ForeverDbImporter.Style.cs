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
    private static string? ItemKindText(ForeverDbIndex x, int id)
    {
        if (x.Gear.TryGetValue(id, out var g))
        {
            var type = ItemTypes.Type(g.Class, g.Subclass);
            var slot = ItemTypes.Slot(g.Slot);
            if (g.Class == 2 && type is not null)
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
            if (g.Class == 4)
            {
                if (g.Slot is 16) return "Back";
                if (g.Slot is 4 or 19 or 2 or 11 or 12 or 23) return slot;
                if (g.Subclass is >= 1 and <= 4 && slot is not null && type is not null) return $"{type} {slot.ToLowerInvariant()}";
                return type ?? slot;
            }
            return type ?? slot;
        }
        if (FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k)) return ItemTypes.Type(k.Class, k.Subclass);
        return RecipePrefix(x, id) is { } prefix ? prefix switch { "Plans" => "Blacksmithing plans", "Formula" => "Enchanting formula", _ => prefix } : null;
    }

    private static readonly string[] RecipePrefixes = { "Pattern", "Plans", "Formula", "Schematic", "Recipe", "Manual" };

    /// <summary>"Pattern" for "Pattern: Filigreed Pearly Gown": how the game names items that teach a recipe.</summary>
    private static string? RecipePrefix(ForeverDbIndex x, int id) =>
        x.ItemNames.TryGetValue(id, out var name) && name.IndexOf(':') is var colon and > 0 && RecipePrefixes.Contains(name[..colon]) ? name[..colon] : null;

    /// <summary>An item that teaches a recipe (QuestieDB's item class, or the game's "Pattern:" style name for new ones).</summary>
    private static bool IsRecipeItem(ForeverDbIndex x, int id) =>
        FallbackNames.Instance.ItemKinds.TryGetValue(id, out var k) ? k.Class == 9 : RecipePrefix(x, id) is not null;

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
    private static PageMap? MapFor(PageContext c, IReadOnlyList<SpotOf> spots, string label, int max = 24)
    {
        if (spots.Count == 0) return null;
        var map = spots.GroupBy(s => s.Spot.Map).OrderByDescending(g => g.Count()).First();
        if (Maps.ZoneMaps.For(map.Key) is null) return null;
        var page = new PageMap { Map = map.Key };
        foreach (var s in map.Take(max))
            page.Markers.Add(new PageMarker { X = s.Spot.X, Y = s.Spot.Y, Label = label, Primary = page.Markers.Count == 0 });
        return page;
    }

    private static string Where(PageContext c, Spot spot) =>
        string.Create(CultureInfo.InvariantCulture, $"{c.X.ZoneName(spot.Map) ?? "Map " + spot.Map} · {spot.X:0.0}, {spot.Y:0.0}");

    private static string LevelRange(int lo, int hi) => lo == hi || hi <= 0 ? $"{lo}" : $"{lo}–{hi}";

    private static string Plural(int count, string one, string? many = null) =>
        count == 1 ? $"1 {one}" : $"{count.ToString("N0", CultureInfo.InvariantCulture)} {many ?? one + "s"}";
}
