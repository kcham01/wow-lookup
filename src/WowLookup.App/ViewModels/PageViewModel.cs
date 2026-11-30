using System.Globalization;
using System.Windows;
using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>
/// A page ready to show. It's laid out as one flat list of lines (heading, facts, section headings, rows),
/// so the window can show pages with hundreds of rows (a zone's quests, an item's drop sources) without slowing down.
/// </summary>
public sealed class PageViewModel
{
    public PageViewModel(EntityPage page)
    {
        Page = page;
        KindLabel = page.Kind switch
        {
            EntityKind.Npc => "NPC",
            EntityKind.Instance => page.Subtitle?.StartsWith("Raid", StringComparison.Ordinal) == true ? "Raid" : "Dungeon",
            _ => page.Kind.ToString(),
        };

        var lines = new List<object> { new PageTitleLine(KindLabel, page.Title, page.Subtitle ?? string.Empty) };
        lines.AddRange(page.Facts.Select(f => new PageFactLine(f)));
        foreach (var section in page.Sections)
        {
            lines.Add(new PageSectionLine(section));
            lines.AddRange(section.Rows.Select(r => new PageRowLine(r)));
        }
        if (page.Sections.Count == 0) lines.Add(new PageNoteLine("ForeverDB has nothing more about this yet."));
        Lines = lines;
    }

    public EntityPage Page { get; }
    public PageLink Link => new(Page.Kind, Page.Id);
    public string Title => Page.Title;
    public string KindLabel { get; }

    /// <summary>Everything on the page, top to bottom.</summary>
    public IReadOnlyList<object> Lines { get; }
}

/// <summary>The page's heading: what kind of thing it is, its name and a short description.</summary>
public sealed class PageTitleLine
{
    public PageTitleLine(string kindLabel, string title, string subtitle)
    {
        KindLabel = kindLabel;
        Title = title;
        Subtitle = subtitle;
    }

    public string KindLabel { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public bool HasSubtitle => Subtitle.Length > 0;
}

/// <summary>A labelled fact under the heading, e.g. "Learned from: Pattern: Invoker's Mantle".</summary>
public sealed class PageFactLine
{
    public PageFactLine(PageFact fact) => Fact = fact;
    public PageFact Fact { get; }
    public string Label => Fact.Label;
    public string Value => Fact.Value;
    public PageLink? Link => Fact.Link;
    public bool IsLink => Fact.Link is not null;
    public bool IsText => Fact.Link is null;
}

/// <summary>A section's heading, with how many rows it has and its note.</summary>
public sealed class PageSectionLine
{
    public PageSectionLine(PageSection section)
    {
        Title = section.Title;
        Note = section.Note ?? string.Empty;
        Count = section.Rows.Count > 1 ? section.Rows.Count.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;
    }

    public string Title { get; }
    public string Note { get; }
    public bool HasNote => Note.Length > 0;
    public string Count { get; }
}

/// <summary>One row in a section: a link or plain text, with a detail and a tag on the right.</summary>
public sealed class PageRowLine
{
    public PageRowLine(PageRow row) => Row = row;
    public PageRow Row { get; }
    public string Text => Row.Text;
    public PageLink? Link => Row.Link;
    public bool IsLink => Row.Link is not null;
    public bool IsText => Row.Link is null;
    public string Detail => Row.Detail ?? string.Empty;
    public bool HasDetail => Detail.Length > 0;
    public string Tag => Row.Tag ?? string.Empty;
    public bool HasTag => Tag.Length > 0;
    public bool Highlight => Row.Highlight;

    /// <summary>The row is a place: its detail (the coordinates) shows it on the map.</summary>
    public bool HasSpot => Row.Spot is not null && HasDetail;
    public bool HasPlainDetail => HasDetail && !HasSpot;
    public Thickness Indent => new(Row.Indent * 22, 0, 0, 0);
}

/// <summary>A quiet sentence, e.g. when a page has nothing more to show.</summary>
public sealed class PageNoteLine
{
    public PageNoteLine(string text) => Text = text;
    public string Text { get; }
}
