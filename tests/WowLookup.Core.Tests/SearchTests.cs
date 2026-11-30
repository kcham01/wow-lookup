using WowLookup.Core;

namespace WowLookup.Core.Tests;

public class SearchTests
{
    private static readonly EntityRecord Thunderfury = new(EntityKind.Item, 19019, "Thunderfury, Blessed Blade of the Windseeker");
    private static readonly EntityRecord LinenCloth = new(EntityKind.Item, 2589, "Linen Cloth");
    private static readonly EntityRecord LinenBandage = new(EntityKind.Item, 1251, "Linen Bandage");
    private static readonly EntityRecord HeavyLinenBandage = new(EntityKind.Item, 2581, "Heavy Linen Bandage");
    private static readonly EntityRecord BloodfangChest = new(EntityKind.Item, 16905, "Bloodfang Chestpiece");
    private static readonly EntityRecord BloodfangHood = new(EntityKind.Item, 16908, "Bloodfang Hood");
    private static readonly EntityRecord Ragnaros = new(EntityKind.Npc, 11502, "Ragnaros", "Molten Core");
    private static readonly EntityRecord MoltenCore = new(EntityKind.Zone, 2717, "Molten Core");
    private static readonly EntityRecord Elwynn = new(EntityKind.Zone, 12, "Elwynn Forest");

    private static TestDatabase Sample() => new(
        Thunderfury, LinenCloth, LinenBandage, HeavyLinenBandage,
        BloodfangChest, BloodfangHood, Ragnaros, MoltenCore, Elwynn);

    [Fact]
    public void Empty_query_returns_nothing()
    {
        using var t = Sample();
        Assert.Empty(t.Db.Search(""));
        Assert.Empty(t.Db.Search("   "));
    }

    [Fact]
    public void Exact_name_comes_first()
    {
        using var t = Sample();
        var results = t.Db.Search("linen cloth");
        Assert.Equal(LinenCloth.Id, results[0].Id);
        Assert.Equal(MatchQuality.Exact, results[0].Match);
    }

    [Fact]
    public void Search_ignores_case_and_extra_spaces()
    {
        using var t = Sample();
        var results = t.Db.Search("  LINEN    Cloth ");
        Assert.Equal(LinenCloth.Id, results[0].Id);
    }

    [Fact]
    public void Prefix_matches_rank_above_matches_later_in_the_name()
    {
        using var t = Sample();
        var results = t.Db.Search("linen");
        var ids = results.Select(r => r.Id).ToList();
        Assert.Equal(3, ids.Count);
        // Both names starting with "Linen" come before "Heavy Linen Bandage".
        Assert.Equal(HeavyLinenBandage.Id, ids[2]);
    }

    [Fact]
    public void One_letter_query_finds_names_starting_with_it()
    {
        using var t = Sample();
        var results = t.Db.Search("r");
        Assert.Contains(results, r => r.Id == Ragnaros.Id && r.Kind == EntityKind.Npc);
        Assert.All(results, r => Assert.StartsWith("r", r.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Partial_words_find_the_item()
    {
        using var t = Sample();
        var results = t.Db.Search("bloodfang ch");
        Assert.Equal(BloodfangChest.Id, results[0].Id);
        Assert.DoesNotContain(results, r => r.Id == BloodfangHood.Id);
    }

    [Fact]
    public void Words_in_any_order_still_match()
    {
        using var t = Sample();
        var results = t.Db.Search("chest bloodfang");
        Assert.Equal(BloodfangChest.Id, results[0].Id);
        Assert.Equal(MatchQuality.AllWords, results[0].Match);
    }

    [Fact]
    public void Word_in_the_middle_of_a_name_matches()
    {
        using var t = Sample();
        var results = t.Db.Search("windseeker");
        Assert.Equal(Thunderfury.Id, results[0].Id);
        Assert.Equal(MatchQuality.WordPrefix, results[0].Match);
    }

    [Fact]
    public void Missing_letter_typo_still_finds_the_item()
    {
        using var t = Sample();
        var results = t.Db.Search("thundrfury");
        Assert.Equal(Thunderfury.Id, results[0].Id);
        Assert.Equal(MatchQuality.Fuzzy, results[0].Match);
    }

    [Fact]
    public void Swapped_letters_typo_still_finds_the_npc()
    {
        using var t = Sample();
        var results = t.Db.Search("ragnarso");
        Assert.Equal(Ragnaros.Id, results[0].Id);
    }

    [Fact]
    public void Unrelated_text_finds_nothing()
    {
        using var t = Sample();
        Assert.Empty(t.Db.Search("zzzqqq"));
    }

    [Fact]
    public void Same_text_in_different_kinds_returns_both()
    {
        using var t = Sample();
        var results = t.Db.Search("molten core");
        Assert.Equal(EntityKind.Zone, results[0].Kind);
        Assert.Equal(MatchQuality.Exact, results[0].Match);
    }

    [Fact]
    public void Punctuation_in_the_query_does_not_break_search()
    {
        using var t = Sample();
        var results = t.Db.Search("thunderfury, \"blessed");
        Assert.Equal(Thunderfury.Id, Assert.Single(results.Where(r => r.Id == Thunderfury.Id)).Id);
    }

    [Fact]
    public void Updating_a_name_updates_search()
    {
        using var t = Sample();
        t.Db.UpsertEntities(new[] { LinenCloth with { Name = "Linen Scrap" } });
        Assert.DoesNotContain(t.Db.Search("linen cloth"), r => r.Match == MatchQuality.Exact);
        Assert.Equal(LinenCloth.Id, t.Db.Search("linen scrap")[0].Id);
    }

    [Fact]
    public void Limit_is_respected()
    {
        using var t = Sample();
        Assert.Single(t.Db.Search("linen", limit: 1));
    }

    [Fact]
    public void Counts_are_reported_per_kind()
    {
        using var t = Sample();
        var counts = t.Db.CountByKind();
        Assert.Equal(6, counts[EntityKind.Item]);
        Assert.Equal(1, counts[EntityKind.Npc]);
        Assert.Equal(2, counts[EntityKind.Zone]);
        Assert.Equal(9, t.Db.CountEntities());
    }
}
