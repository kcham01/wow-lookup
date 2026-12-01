using WowLookup.Core.ForeverDb;

namespace WowLookup.Core.Tests;

/// <summary>The bundled spawn, faction and tooltip data (Data/Spawns.tsv.gz and Data/Tooltips.tsv.gz).</summary>
public class WorldDataTests
{
    [Fact]
    public void Every_spawn_of_a_creature_is_known()
    {
        // Decrepit Darkhounds roam Tirisfal Glades: forever-db has every spot, not ForeverDB's handful of centres.
        var index = new ForeverDbIndex(new Dictionary<string, object>());
        var spawns = index.SpawnPoints(EntityKind.Npc, 1547);
        Assert.True(spawns.TryGetValue(1420, out var tirisfal));
        Assert.True(tirisfal!.Count > 50);
        Assert.All(tirisfal, p => Assert.InRange(p.X, 0, 100));

        // The busiest spot is one of the spawns.
        Assert.Contains(ForeverDbIndex.Busiest(tirisfal), tirisfal);
    }

    [Fact]
    public void Factions_come_from_who_npcs_are_friendly_to_and_who_can_use_items()
    {
        Assert.Equal("H", ForeverDbIndex.NpcSide(1518));   // Apothecary Johaan, Brill
        Assert.Equal("A", ForeverDbIndex.NpcSide(54));     // Corina Steele, Goldshire
        Assert.Null(ForeverDbIndex.NpcSide(1547));         // a darkhound is no one's friend

        // Race masks: Forever's extra races sit above bit 31, one on each side.
        Assert.Equal("A", SpawnData.Side(77));
        Assert.Equal("H", SpawnData.Side(178));
        Assert.Equal("A", SpawnData.Side(4294967296L + 77));
        Assert.Equal("H", SpawnData.Side(8589934592L + 178));
        Assert.Null(SpawnData.Side(255));
        Assert.Null(SpawnData.Side(-1));
    }

    [Fact]
    public void Tooltip_texts_have_their_numbers_filled_in()
    {
        var items = ItemTooltips.Instance.Items;
        Assert.True(items.Count > 20000);
        // kb leaves "$@spelldesc434" for a spell's text; the build fills it in from the spell.
        Assert.DoesNotContain(items.Values.SelectMany(t => t.Effects ?? new List<string>()), e => e.Contains("$@", StringComparison.Ordinal));
        // Tough Jerky: "Restores X health" became the real number.
        Assert.Contains(items[117].Effects!, e => e.StartsWith("Use: Restores ", StringComparison.Ordinal) && !e.Contains(" X ", StringComparison.Ordinal));
        Assert.Equal("Binds when picked up", items[19019].Binds);
    }
}
