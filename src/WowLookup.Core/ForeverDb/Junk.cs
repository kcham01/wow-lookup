using System.Text.RegularExpressions;

namespace WowLookup.Core.ForeverDb;

/// <summary>
/// Blizzard's data has leftovers that aren't real game content, such as "OLDRecruit's Belt" or "Monster - Sword".
/// These are left out of search so they don't crowd out real results.
/// </summary>
internal static partial class Junk
{
    public static bool IsJunk(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        return JunkPattern().IsMatch(name);
    }

    // OLDRecruit's Belt · Deprecated ... · Monster - Sword · [PH] ... · [DNT] ... · zzOLD ... · TEST ... · ... DO NOT USE ·
    // Elixir of Tongues (NYI) (never put in the game) · Item #280505 (a placeholder for an item the game hides)
    [GeneratedRegex(@"^(OLD[A-Z]|Deprecated\b|Monster - |\[(PH|DNT|DND)\]|zz|TEST\b|Item #\d+$)|DO NOT USE|\(old\)$|\(NYI\)", RegexOptions.CultureInvariant)]
    private static partial Regex JunkPattern();
}
