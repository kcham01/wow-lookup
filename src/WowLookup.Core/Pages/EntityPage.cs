using System.Text.Json;
using System.Text.Json.Serialization;

namespace WowLookup.Core.Pages;

/// <summary>A link from a page to another page.</summary>
public sealed record PageLink(EntityKind Kind, int Id);

/// <summary>A place on a zone map, for the map panel.</summary>
public sealed record PageSpot(int Map, double X, double Y);

/// <summary>One short fact at the top of a page, e.g. "Level: 30".</summary>
public sealed class PageFact
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public PageLink? Link { get; set; }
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
}

public sealed class PageSection
{
    public string Title { get; set; } = string.Empty;

    /// <summary>A sentence under the title, e.g. "Players found 608 sources; the most likely are shown."</summary>
    public string? Note { get; set; }

    public List<PageRow> Rows { get; set; } = new();
}

/// <summary>Everything shown on one page: the title, short facts, then sections in reading order.</summary>
public sealed class EntityPage
{
    public EntityKind Kind { get; set; }
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public List<PageFact> Facts { get; set; } = new();
    public List<PageSection> Sections { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static EntityPage? FromJson(string json) => JsonSerializer.Deserialize<EntityPage>(json, Json);
}
