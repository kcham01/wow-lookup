using System.Globalization;
using System.Text.RegularExpressions;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

/// <summary>An item's in-game tooltip, line by line, for hovering over an item anywhere in the app and on its page.</summary>
public static partial class ForeverDbImporter
{
    /// <summary>
    /// The tooltip, in the game's order: name, binding, unique, slot and type, damage, armor, stats, classes,
    /// required level and reputation, the green Equip / Use / Chance on hit lines, the set, the flavour text and
    /// the sell price.
    /// <para>
    /// Stats, armor and DPS come from ForeverDB's gear table (Forever's values); the rest from the Forever client's
    /// ItemSparse table as kb exports it. For items the client still hides, kb's values are Classic's, which the
    /// last line says.
    /// </para>
    /// </summary>
    private static List<TooltipLine>? ItemTooltip(ForeverDbIndex x, int id, string name, Tone tone, GearInfo? gear, GearFinderItem? finder, int requiredLevel)
    {
        var info = ItemTooltips.Instance.Items.GetValueOrDefault(id);
        int cls, sub, inv;
        if (gear is not null) (cls, sub, inv) = (gear.Class, gear.Subclass, gear.Slot);
        else if (GameIcons.Instance.ItemKinds.TryGetValue(id, out var k)) (cls, sub, inv) = k;
        else (cls, sub, inv) = (-1, -1, 0);
        if (info is null && gear is null && cls < 0) return null;

        var lines = new List<TooltipLine> { new() { Text = name, Tone = tone } };
        void Add(string text, Tone t = Tone.Default, string? right = null) => lines.Add(new TooltipLine { Text = text, Right = right, Tone = t });

        if (info?.Binds is { Length: > 0 } binds) Add(binds == "Quest item" ? "Quest Item" : binds);
        if (info?.Unique == 1 || finder?.Unique == true) Add("Unique");

        // Slot and type: "Chest" ... "Plate"; "One-hand" ... "Sword".
        var slot = ItemTypes.Slot(inv);
        if (cls == 2)
        {
            var type = ItemTypes.Type(2, sub);
            if (type is not null && type.StartsWith("Two-handed ", StringComparison.Ordinal)) type = Capitalize(type["Two-handed ".Length..]);
            Add(slot ?? string.Empty, Tone.Default, type);
        }
        else if (cls == 4 && slot is not null)
        {
            Add(slot, Tone.Default, sub is >= 1 and <= 9 ? ItemTypes.Type(4, sub) : null);
        }

        // Weapon damage, from the client when its DPS is Forever's (the Classic numbers of a changed weapon are wrong).
        var dps = gear?.Dps ?? info?.Dps ?? 0;
        if (info?.Damage is { Length: 2 } damage && info.Speed is double speed && speed > 0)
        {
            var theirDps = (damage[0] + damage[1]) / 2 / speed;
            if (dps <= 0 || Math.Abs(theirDps - dps) < 0.15)
                Add(string.Create(CultureInfo.InvariantCulture, $"{damage[0]:0} - {damage[1]:0} Damage"), Tone.Default,
                    string.Create(CultureInfo.InvariantCulture, $"Speed {speed:0.00}"));
        }
        if (dps > 0) Add(string.Create(CultureInfo.InvariantCulture, $"({dps:0.0} damage per second)"));

        var armor = gear?.Armor ?? info?.Armor ?? 0;
        if (armor > 0) Add(string.Create(CultureInfo.InvariantCulture, $"{armor:N0} Armor"));

        // Stats: white primary stats and resistances, then green lines for the rest.
        var stats = gear?.Stats.ToList()
            ?? info?.Stats?.Select(kv => (Stat: int.Parse(kv.Key, CultureInfo.InvariantCulture), Value: kv.Value)).ToList()
            ?? new List<(int Stat, double Value)>();
        foreach (var (stat, value) in stats.Where(s => IsWhiteStat(s.Stat)).OrderBy(s => WhiteOrder(s.Stat)))
            Add($"{Signed(value)} {WhiteStatName(stat)}");

        if (info?.Classes is { Length: > 0 } classes) Add($"Classes: {classes}");
        if (requiredLevel > 1) Add($"Requires Level {requiredLevel}");
        if (info?.Reputation is { Length: > 0 } rep) Add($"Requires {rep}");

        var green = stats.Where(s => !IsWhiteStat(s.Stat)).Select(s => EquipLine(s.Stat, s.Value)).Where(l => l is not null).ToList();
        foreach (var line in green) Add(line!, Tone.Uncommon);
        foreach (var effect in info?.Effects ?? new List<string>())
        {
            // A stat line kb also wrote as an effect is already above.
            if (stats.Count > 0 && effect.StartsWith("Equip:", StringComparison.Ordinal) && StatEffect.IsMatch(effect)) continue;
            Add(effect, Tone.Uncommon);
        }

        if (info?.Set is { Length: > 0 } set) Add($"Part of the set {set}", Tone.Accent);
        if (info?.Flavor is { Length: > 0 } flavor) Add($"\"{flavor}\"", Tone.Accent);
        if (info?.SellPrice > 0) Add($"Sell price: {Money(info.SellPrice)}", Tone.Muted);
        if (info?.Classic == 1)
            Add(gear is not null
                ? "Stats are Forever's; the other lines are Classic's until the game shows this item."
                : "From Classic: the game hides this item until players find it, so Forever's may differ.", Tone.Muted);
        return lines.Count > 1 ? lines : null;
    }

    private static readonly Regex StatEffect = new(
        @"^Equip: (Increases damage and healing done by magical spells|Increases healing done by|Increases damage done by \w+ spells|" +
        @"Improves your chance to (get a critical strike|hit)|Restores \d+ (mana|health) per 5 sec|Increased Defense|" +
        @"Increases your chance to (dodge|parry|block)|\+\d+ (ranged )?Attack Power\.|Increases the block value|" +
        @"Decreases the magical resistances)", RegexOptions.Compiled);

    private static bool IsWhiteStat(int stat) => stat is 3 or 4 or 5 or 6 or 7 or 51 or 52 or 54 or 55 or 56 or 124 or 50;

    /// <summary>The game's order: Strength, Agility, Stamina, Intellect, Spirit, then resistances.</summary>
    private static int WhiteOrder(int stat) => stat switch { 4 => 0, 3 => 1, 7 => 2, 5 => 3, 6 => 4, 50 => 5, _ => 10 + stat };

    private static string WhiteStatName(int stat) => stat switch
    {
        51 => "Fire Resistance",
        52 => "Frost Resistance",
        54 => "Shadow Resistance",
        55 => "Nature Resistance",
        56 => "Arcane Resistance",
        124 => "All Resistances",
        50 => "Armor",
        _ => ItemTypes.Stat(stat) ?? $"stat {stat}",
    };

    /// <summary>A green "Equip:" line for a stat that isn't white, in Classic's words.</summary>
    private static string? EquipLine(int stat, double value)
    {
        var n = value.ToString(value % 1 == 0 ? "0" : "0.#", CultureInfo.InvariantCulture);
        return stat switch
        {
            38 => $"Equip: +{n} Attack Power.",
            39 => $"Equip: +{n} ranged Attack Power.",
            45 => $"Equip: Increases damage and healing done by magical spells and effects by up to {n}.",
            41 => $"Equip: Increases healing done by spells and effects by up to {n}.",
            42 => $"Equip: Increases damage done by magical spells and effects by up to {n}.",
            43 => $"Equip: Restores {n} mana per 5 sec.",
            46 => $"Equip: Restores {n} health per 5 sec.",
            47 => $"Equip: Decreases the magical resistances of your spell targets by {n}.",
            48 => $"Equip: Increases the block value of your shield by {n}.",
            // Forever keeps these as ratings (14 critical strike rating is 1% at level 60).
            32 => $"Equip: +{n} critical strike rating.",
            31 => $"Equip: +{n} hit rating.",
            12 => $"Equip: +{n} defense rating.",
            13 => $"Equip: +{n} dodge rating.",
            14 => $"Equip: +{n} parry rating.",
            15 => $"Equip: +{n} block rating.",
            36 => $"Equip: +{n} haste rating.",
            37 => $"Equip: +{n} expertise.",
            84 => $"Equip: Increases damage done by Holy spells and effects by up to {n}.",
            85 => $"Equip: Increases damage done by Fire spells and effects by up to {n}.",
            86 => $"Equip: Increases damage done by Nature spells and effects by up to {n}.",
            87 => $"Equip: Increases damage done by Frost spells and effects by up to {n}.",
            88 => $"Equip: Increases damage done by Shadow spells and effects by up to {n}.",
            89 => $"Equip: Increases damage done by Arcane spells and effects by up to {n}.",
            112 => $"Equip: Increased Herbalism +{n}.",
            113 => $"Equip: Increased Mining +{n}.",
            114 => $"Equip: Increased Skinning +{n}.",
            117 => $"Equip: Increased Fishing +{n}.",
            127 => $"Equip: +{n} Attack Power when fighting Demons.",
            128 => $"Equip: +{n} Attack Power when fighting Undead.",
            129 => $"Equip: +{n} Attack Power when fighting Dragonkin.",
            131 => $"Equip: +{n} Attack Power when fighting Beasts.",
            135 => $"Equip: Increases damage done to Demons by magical spells and effects by up to {n}.",
            136 => $"Equip: Increases damage done to Undead by magical spells and effects by up to {n}.",
            _ => null,
        };
    }

    private static string Signed(double value) =>
        (value > 0 ? "+" : string.Empty) + value.ToString(value % 1 == 0 ? "0" : "0.#", CultureInfo.InvariantCulture);

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
