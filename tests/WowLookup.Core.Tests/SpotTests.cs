using WowLookup.Core.ForeverDb;

namespace WowLookup.Core.Tests;

public class SpotTests
{
    [Theory]
    [InlineData("nn2x2x", 1429, 48.9, 40.1)]   // Eagan Peltskinner, Northshire (Elwynn Forest)
    [InlineData("o1c00b", 1453, 42.7, 72.3)]   // Stormwind City
    [InlineData("NN2X2X", 1429, 48.9, 40.1)]   // upper case reads the same
    public void Decodes_map_and_coordinates(string code, int map, double x, double y)
    {
        Assert.True(Spot.TryDecode(code, out var spot));
        Assert.Equal(map, spot.Map);
        Assert.Equal(x, spot.X, 3);
        Assert.Equal(y, spot.Y, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("n-2x")]
    [InlineData("zzzzzzzzzzzzzzzzzz")]
    public void Rejects_bad_codes(string? code)
    {
        Assert.False(Spot.TryDecode(code, out _));
    }

    [Fact]
    public void First_skips_bad_codes()
    {
        var spot = Spot.First("?? nn2x2x o1c00b");
        Assert.Equal(1429, spot?.Map);
    }
}
