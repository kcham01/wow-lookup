using System.Globalization;

namespace WowLookup.Core.ForeverDb;

/// <summary>
/// A place on a zone map. ForeverDB stores places as short base-36 codes:
/// the number is <c>map × 1,000,000 + x × 10 × 1,000 + y × 10</c>, so "nn2x2x" is map 1429 (Elwynn Forest) at 48.9, 40.1.
/// </summary>
public readonly record struct Spot(int Map, double X, double Y)
{
    public static bool TryDecode(string? code, out Spot spot)
    {
        spot = default;
        if (string.IsNullOrWhiteSpace(code)) return false;

        long value = 0;
        foreach (var c in code.Trim())
        {
            int digit;
            if (c >= '0' && c <= '9') digit = c - '0';
            else if (c >= 'a' && c <= 'z') digit = c - 'a' + 10;
            else if (c >= 'A' && c <= 'Z') digit = c - 'A' + 10;
            else return false;

            if (value > (long.MaxValue - digit) / 36) return false;
            value = value * 36 + digit;
        }

        var map = value / 1_000_000;
        var rest = value % 1_000_000;
        if (map <= 0 || map > int.MaxValue) return false;

        spot = new Spot((int)map, rest / 1000 / 10.0, rest % 1000 / 10.0);
        return true;
    }

    /// <summary>The first place in a space-separated list of codes.</summary>
    public static Spot? First(string? codes)
    {
        if (string.IsNullOrWhiteSpace(codes)) return null;
        foreach (var code in codes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (TryDecode(code, out var spot)) return spot;
        }
        return null;
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Map} ({X:0.0}, {Y:0.0})");
}
