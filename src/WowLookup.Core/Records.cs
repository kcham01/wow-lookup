namespace WowLookup.Core;

/// <summary>One searchable thing in the game: an item, NPC, quest and so on.</summary>
/// <param name="Subtitle">Short context shown under the name, e.g. "Level 60 elite · Molten Core".</param>
public sealed record EntityRecord(EntityKind Kind, int Id, string Name, string? Subtitle = null);

/// <summary>How a result matched the query. Better matches have higher values.</summary>
public enum MatchQuality
{
    Fuzzy = 1,
    Substring = 2,
    AllWords = 3,
    WordPrefix = 4,
    Prefix = 5,
    Exact = 6,
}

public sealed record SearchResult(EntityKind Kind, int Id, string Name, string? Subtitle, MatchQuality Match, double Score);
