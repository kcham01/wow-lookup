using System.Text.Json;
using System.Text.Json.Serialization;

namespace WowLookup.Core.Pages;

/// <summary>A link from a page to another page.</summary>
public sealed record PageLink(EntityKind Kind, int Id);

/// <summary>A place on a zone map, for the map panel.</summary>
public sealed record PageSpot(int Map, double X, double Y);

/// <summary>
/// Every place one creature or object stands on one map, drawn as dots: the mobs that drop a quest item, the ones to
/// kill, the objects to use.
/// </summary>
public sealed class PageSpawns
{
    /// <summary>Who stands there, e.g. "Decrepit Darkhound".</summary>
    public string Label { get; set; } = string.Empty;

    public PageLink? Link { get; set; }

    /// <summary>A short note, e.g. "55% drop chance".</summary>
    public string? Detail { get; set; }

    /// <summary>Its icon: a creature's portrait ("creature-display-9021").</summary>
    public string? Icon { get; set; }

    /// <summary>Its level, e.g. "5–6", for a creature.</summary>
    public string? Level { get; set; }

    public int Map { get; set; }

    /// <summary>The places, as x, y, x, y ... (in-game coordinates, 0-100).</summary>
    public List<double> Points { get; set; } = new();
}

/// <summary>One line of an item's in-game tooltip, e.g. "Binds when picked up", or "Chest" with "Plate" on the right.</summary>
public sealed class TooltipLine
{
    public string Text { get; set; } = string.Empty;

    /// <summary>Text on the right of the same line, e.g. the armor type or the weapon speed.</summary>
    public string? Right { get; set; }

    public Tone Tone { get; set; }
}

/// <summary>
/// How a piece of text is coloured: item qualities as the game colours them, the factions, "new in Forever",
/// the accent for the current step, and quiet text.
/// </summary>
public enum Tone
{
    Default = 0,
    Muted,
    Accent,
    New,
    Alliance,
    Horde,
    Warning,
    Poor,
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary,
}

/// <summary>A small label at the top of a page, e.g. "Level 18" or "Alliance".</summary>
public sealed class PageTag
{
    public string Text { get; set; } = string.Empty;
    public Tone Tone { get; set; }
}

/// <summary>A piece of the page's one-sentence summary; linked pieces open their page.</summary>
public sealed class PageText
{
    public string Text { get; set; } = string.Empty;
    public PageLink? Link { get; set; }

    /// <summary>"A" or "H": shown only to that faction (pages that read differently for each, like a zone's).</summary>
    public string? Side { get; set; }
}

/// <summary>A big number on an item page, e.g. "+3 Stamina".</summary>
public sealed class PageStat
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public Tone Tone { get; set; }
}

/// <summary>A named point on a page's map.</summary>
public sealed class PageMarker
{
    public double X { get; set; }
    public double Y { get; set; }
    public string Label { get; set; } = string.Empty;

    /// <summary>The most important point (drawn in the accent colour).</summary>
    public bool Primary { get; set; }

    /// <summary>"A" or "H" for a place only one faction uses (a quest hub).</summary>
    public string? Side { get; set; }
}

/// <summary>A zone map shown large near the top of a page, with its points.</summary>
public sealed class PageMap
{
    public int Map { get; set; }
    public List<PageMarker> Markers { get; set; } = new();

    /// <summary>Where a creature or object stands, drawn as dots (an NPC's or object's own page).</summary>
    public List<PageSpawns>? Spawns { get; set; }
}

/// <summary>One short fact, e.g. "Level: 30". Shown in the column beside the page.</summary>
public sealed class PageFact
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public PageLink? Link { get; set; }

    /// <summary>"A" or "H": shown only to that faction.</summary>
    public string? Side { get; set; }
}

/// <summary>One line in a page section.</summary>
public sealed class PageRow
{
    /// <summary>The main words, e.g. a boss or item name.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The page this line opens when clicked, if any.</summary>
    public PageLink? Link { get; set; }

    /// <summary>Extra detail shown on the right, e.g. "12.5%" or "1g 20s".</summary>
    public string? Detail { get; set; }

    /// <summary>Where the fact comes from or a short label, e.g. "Seen in Forever", "Classic data", "either one".</summary>
    public string? Tag { get; set; }

    /// <summary>How far the line is indented, for branches in a quest chain or loot under a boss.</summary>
    public int Indent { get; set; }

    /// <summary>Marks the line that is the current page, e.g. this quest within its chain.</summary>
    public bool Highlight { get; set; }

    /// <summary>A map location, when the line is a place.</summary>
    public PageSpot? Spot { get; set; }

    /// <summary>Who or what is at <see cref="Spot"/> when it isn't the line itself, e.g. the NPC who gives a quest.</summary>
    public string? SpotLabel { get; set; }

    /// <summary>The line's colour: an item's quality, or "new".</summary>
    public Tone Tone { get; set; }

    /// <summary>A second, quieter line under the text, e.g. "One-hand sword" or "Sentinel Hill, Westfall · 56.3, 47.5".</summary>
    public string? Sub { get; set; }

    /// <summary>A small word above the text, e.g. "Pick up from" on a quest step.</summary>
    public string? Lead { get; set; }

    /// <summary>A chance in percent, drawn as a bar.</summary>
    public double? Chance { get; set; }

    /// <summary>A step or part number, drawn in a circle.</summary>
    public int? Number { get; set; }

    /// <summary>A short badge, e.g. "New" or "chain of 7".</summary>
    public string? Badge { get; set; }

    /// <summary>The game's icon for the item or spell (its file name, e.g. "inv_sword_39").</summary>
    public string? Icon { get; set; }

    /// <summary>Where the creatures or objects this line is about stand, drawn as dots on the maps.</summary>
    public List<PageSpawns>? Spawns { get; set; }

    /// <summary>"A" or "H" for a line about something only one faction can use (a quest, an NPC, an item); hidden from the other.</summary>
    public string? Side { get; set; }

    /// <summary>A quest's level, for the levels a section's visible quests span.</summary>
    public int Level { get; set; }

    /// <summary>Numbers drawn on a line, read by the section's kind (<see cref="SectionKind.Ladder"/>, <see cref="SectionKind.SkillBars"/>).</summary>
    public List<int>? Marks { get; set; }

        /// <summary>For a class quest or spell: the classes it's for, as the game's class mask (1 Warrior, 8 Rogue ...); 0 for everyone.</summary>
    public int Classes { get; set; }
}

/// <summary>How a section is drawn.</summary>
public enum SectionKind
{
    /// <summary>Plain rows.</summary>
    List = 0,

    /// <summary>Numbered steps, each with a small map when it's a place (where to go for a quest).</summary>
    Steps,

    /// <summary>A strip of parts, one per row, with the current one lit (a quest chain).</summary>
    Progress,

    /// <summary>Items with a coloured icon, their kind and a drop-chance bar.</summary>
    Loot,

    /// <summary>One tab per entry in <see cref="PageSection.Tabs"/> (a dungeon's bosses).</summary>
    Tabs,

    /// <summary>Notes people wrote about doing a quest, each row naming its source in <see cref="PageRow.Sub"/>.</summary>
    Advice,

    /// <summary>Short words side by side, e.g. the classes that can use an item.</summary>
    Chips,

    /// <summary>
    /// Two or more ways to show the same rows, e.g. recipes by skill rank or by type: a switch at the top, then the
    /// chosen tab's sections in place.
    /// </summary>
    Switch,

    /// <summary>
    /// One row per spell, its ranks as dots on the 1–60 level line (<see cref="PageRow.Marks"/>: the level of each rank).
    /// </summary>
    Ladder,

    /// <summary>
    /// Recipes with their skill-up colours on one 0–375 line (<see cref="PageRow.Marks"/>: learn, yellow, green, grey;
    /// learn is 0 when it isn't known).
    /// </summary>
    SkillBars,
}

public sealed class PageSection
{
    public string Title { get; set; } = string.Empty;

    /// <summary>A sentence under the title, e.g. "Players found 608 sources; the most likely are shown."</summary>
    public string? Note { get; set; }

    public SectionKind Kind { get; set; }

    /// <summary>A quiet line beside the title, e.g. "17 quests · levels 12–17".</summary>
    public string? Aside { get; set; }

    /// <summary>Drawn in the column beside the page, under the facts (zone hubs, a dungeon's quests).</summary>
    public bool Side { get; set; }

    /// <summary>
    /// What the rows are ("quest"): the app writes "17 quests · levels 12–17" from the rows the chosen faction sees,
    /// before <see cref="Aside"/>.
    /// </summary>
    public string? CountNoun { get; set; }

    /// <summary>"A" or "H": the section is shown only to that faction (e.g. "Horde zones", shown to the Alliance).</summary>
    public string? ShowTo { get; set; }

    /// <summary>Show this many rows and a "Show all" button for the rest; 0 shows everything.</summary>
    public int ShowFirst { get; set; }

    public List<PageRow> Rows { get; set; } = new();

    /// <summary>For <see cref="SectionKind.Tabs"/>: each tab, with its own sections.</summary>
    public List<PageTab>? Tabs { get; set; }
}

/// <summary>One tab of a tabbed section, e.g. one boss and its loot.</summary>
public sealed class PageTab
{
    public string Title { get; set; } = string.Empty;
    public PageLink? Link { get; set; }

    /// <summary>Its icon: a boss's portrait.</summary>
    public string? Icon { get; set; }

    /// <summary>A short line under the title in a list of tabs, e.g. "Level 20 · 30 kills".</summary>
    public string? Sub { get; set; }

    /// <summary>A quiet line under the tab's heading, e.g. "Boss 2 of 8 · 31 kills seen in Forever".</summary>
    public string? Note { get; set; }

    public List<PageSection> Sections { get; set; } = new();
}

/// <summary>Everything shown on one page: tags, the title, a one-sentence summary, then sections in reading order.</summary>
public sealed class EntityPage
{
    public EntityKind Kind { get; set; }
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }

    /// <summary>The title's colour, e.g. an item's quality.</summary>
    public Tone TitleTone { get; set; }

    /// <summary>Draw an icon beside the title, framed in the title's colour.</summary>
    public bool ShowIcon { get; set; }

    /// <summary>The game's icon (its file name, e.g. "inv_sword_39").</summary>
    public string? Icon { get; set; }

    public List<PageTag> Tags { get; set; } = new();

    /// <summary>One plain sentence answering the page's main question.</summary>
    public List<PageText> Summary { get; set; } = new();

    public List<PageStat> Stats { get; set; } = new();

    /// <summary>A zone map near the top, e.g. a zone's quest hubs.</summary>
    public PageMap? Map { get; set; }

    /// <summary>An item's in-game tooltip, line by line.</summary>
    public List<TooltipLine>? Tooltip { get; set; }

    /// <summary>Short facts, shown in the column beside the page.</summary>
    public List<PageFact> Facts { get; set; } = new();

    public List<PageSection> Sections { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static EntityPage? FromJson(string json) => JsonSerializer.Deserialize<EntityPage>(json, Json);
}
