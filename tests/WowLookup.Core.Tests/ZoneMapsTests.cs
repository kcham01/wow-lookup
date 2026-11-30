using WowLookup.Core.Maps;

namespace WowLookup.Core.Tests;

public sealed class ZoneMapsTests
{
    [Fact]
    public void Every_zone_and_city_has_a_picture()
    {
        // The game's map numbers for Classic's zones and cities, and Forever's new zones.
        var maps = Enumerable.Range(1411, 48).Concat(new[] { 2482, 2521, 2524, 2548, 2652, 2665 });
        foreach (var map in maps) Assert.NotNull(ZoneMaps.For(map));
    }

    [Fact]
    public void Forever_pictures_come_first()
    {
        var elwynn = ZoneMaps.For(1429)!;
        Assert.Equal("Elwynn Forest", elwynn.Name);
        Assert.Equal("WorldMap-Elwynn_c60.jpg", elwynn.Files[0]);
        Assert.Equal("WorldMap-Hyjal-forever.jpg", ZoneMaps.For(2482)!.Files[0]);
        Assert.Null(ZoneMaps.For(33));   // a dungeon
    }
}
