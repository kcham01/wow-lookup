using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>One line in the search results list.</summary>
public sealed class ResultRow
{
    public ResultRow(SearchResult result)
        : this(result.Kind, result.Id, result.Name, result.Subtitle)
    {
        IsTypoMatch = result.Match == MatchQuality.Fuzzy;
    }

    public ResultRow(EntityRecord record)
        : this(record.Kind, record.Id, record.Name, record.Subtitle)
    {
    }

    private ResultRow(EntityKind kind, int id, string name, string? subtitle)
    {
        Kind = kind;
        Id = id;
        Name = name;
        Subtitle = subtitle ?? string.Empty;
        Group = kind.GroupLabel();
        GroupOrder = kind.SortOrder();
    }

    public PageLink Link => new(Kind, Id);

    public EntityKind Kind { get; }
    public int Id { get; }
    public string Name { get; }
    public string Subtitle { get; }
    public bool HasSubtitle => Subtitle.Length > 0;
    public string Group { get; }
    public int GroupOrder { get; }

    /// <summary>True when the result only matched by allowing for a typo, so it can be marked "close match".</summary>
    public bool IsTypoMatch { get; }
}
