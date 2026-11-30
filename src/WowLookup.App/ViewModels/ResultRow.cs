using WowLookup.Core;

namespace WowLookup.App.ViewModels;

/// <summary>One line in the search results list.</summary>
public sealed class ResultRow
{
    public ResultRow(SearchResult result)
    {
        Kind = result.Kind;
        Id = result.Id;
        Name = result.Name;
        Subtitle = result.Subtitle ?? string.Empty;
        Group = result.Kind.GroupLabel();
        GroupOrder = result.Kind.SortOrder();
        IsTypoMatch = result.Match == MatchQuality.Fuzzy;
    }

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
