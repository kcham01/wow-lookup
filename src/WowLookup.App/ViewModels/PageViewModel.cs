using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WowLookup.App.Maps;
using WowLookup.Core;
using WowLookup.Core.ForeverDb;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>The colours of <see cref="Tone"/>: the game's item quality colours, the factions, "new", the accent.</summary>
public static class ToneBrushes
{
    private static SolidColorBrush Make(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    public static readonly Brush Text = Make(0xFFF2F2F3);
    public static readonly Brush Muted = Make(0xFF9BA1AD);
    public static readonly Brush Accent = Make(0xFFF0B04A);
    public static readonly Brush New = Make(0xFF4ADE80);
    public static readonly Brush Alliance = Make(0xFF8FBCFF);
    public static readonly Brush Horde = Make(0xFFF07A6A);
    public static readonly Brush Warning = Make(0xFFE8A060);
    public static readonly Brush Poor = Make(0xFF9D9D9D);
    public static readonly Brush Common = Make(0xFFF2F2F3);
    public static readonly Brush Uncommon = Make(0xFF4ADE80);
    public static readonly Brush Rare = Make(0xFF6FB1FF);
    public static readonly Brush Epic = Make(0xFFC084FC);
    public static readonly Brush Legendary = Make(0xFFFF9F43);
    public static readonly Brush IconDefault = Make(0xFF3A3F4A);

    /// <summary>The game's gold for flavour text and set names in tooltips.</summary>
    public static readonly Brush Flavor = Make(0xFFFFD100);

    public static Brush For(Tone tone) => tone switch
    {
        Tone.Muted => Muted,
        Tone.Accent => Accent,
        Tone.New => New,
        Tone.Alliance => Alliance,
        Tone.Horde => Horde,
        Tone.Warning => Warning,
        Tone.Poor => Poor,
        Tone.Common => Common,
        Tone.Uncommon => Uncommon,
        Tone.Rare => Rare,
        Tone.Epic => Epic,
        Tone.Legendary => Legendary,
        _ => Text,
    };

    /// <summary>The frame round an item's icon: its quality colour, or grey when the quality isn't known.</summary>
    public static Brush Frame(Tone tone) => tone is Tone.Default or Tone.Common ? IconDefault : For(tone);

    /// <summary>The same colour, faint, for backgrounds.</summary>
    public static Brush Soft(Tone tone)
    {
        var color = ((SolidColorBrush)Frame(tone)).Color;
        var brush = new SolidColorBrush(Color.FromArgb(0x24, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}

/// <summary>What a page needs from the app around it: the pictures, the faction to show, remembered choices, and other pages (for item tooltips).</summary>
public sealed class PageServices
{
    public required MapImages Maps { get; init; }
    public required IconLibrary Icons { get; init; }
    public required AppSettings Settings { get; init; }

    /// <summary>"A" or "H": the switch at the top, unless this page is wholly the other faction's.</summary>
    public string Faction => FactionOverride ?? Settings.Faction;

    /// <summary>Set for a page that's all about the other faction (an Alliance quest seen as Horde), so it isn't empty.</summary>
    public string? FactionOverride { get; init; }

    /// <summary>
    /// The services to show <paramref name="page"/> with: as is, or, when everything on it is for the other faction
    /// (nothing would be left), as that faction would see it.
    /// </summary>
    public PageServices For(EntityPage page)
    {
        var mine = Settings.Faction;
        var rows = page.Sections.SelectMany(s => s.Rows.Concat(s.Tabs?.SelectMany(t => t.Sections).SelectMany(t => t.Rows) ?? Enumerable.Empty<PageRow>())).ToList();
        var onlyOther = rows.Count > 0 && rows.All(r => r.Side is not null && r.Side != mine);
        return onlyOther
            ? new PageServices { Maps = Maps, Icons = Icons, Settings = Settings, LoadPage = LoadPage, FactionOverride = mine == "A" ? "H" : "A" }
            : this;
    }

    /// <summary>The chosen class's bit in the game's class mask, or 0 when every class is shown.</summary>
    public int ClassMask => Settings.ClassId is > 0 and <= 11 ? 1 << (Settings.ClassId - 1) : 0;

    /// <summary>A row for everyone, or for the chosen class (with no class chosen, every row).</summary>
    public bool Shows(PageRow row) => (row.Side is null || row.Side == Faction) && (row.Classes == 0 || ClassMask == 0 || (row.Classes & ClassMask) != 0);

    /// <summary>Another page, e.g. an item's for its tooltip.</summary>
    public required Func<PageLink, EntityPage?> LoadPage { get; init; }
}

/// <summary>
/// A page ready to show: the heading (tags, title, summary), the item's tooltip, the big numbers and map, the sections
/// in the main column, and the facts and side sections in the column beside it. Lines only the other faction can use
/// are left out.
/// </summary>
public sealed class PageViewModel : ObservableObject
{
    private readonly PageServices _services;
    private BitmapSource? _iconImage;

    /// <summary>The game's icon for the page (an item, a spell, a class), once it has loaded.</summary>
    public BitmapSource? IconImage
    {
        get => _iconImage;
        private set
        {
            if (SetProperty(ref _iconImage, value)) OnPropertyChanged(nameof(HasIconImage));
        }
    }

    public bool HasIconImage => IconImage is not null;

    private async Task LoadIconAsync()
    {
        var icon = Page.Icon ?? await _services.Icons.LookUpAsync(Page.Kind, Page.Id);
        if (icon is not null) IconImage = await _services.Icons.GetAsync(icon);
    }

    public PageViewModel(EntityPage page, PageServices services)
    {
        Page = page;
        _services = services;
        var faction = services.Faction;
        if (page.ShowIcon) _ = LoadIconAsync();
        Tags = page.Tags.Select(t => new TagVm(t)).ToList();
        Summary = page.Summary.Where(t => t.Side is null || t.Side == faction).ToList();
        Stats = page.Stats.Select(s => new StatVm(s)).ToList();
        Facts = page.Facts.Where(f => f.Side is null || f.Side == faction).Select(f => new FactVm(f)).ToList();
        Tooltip = page.Tooltip is { Count: > 0 } lines ? new TooltipVm(lines) : null;
        if (services.FactionOverride is { } side)
        {
            var name = side == "A" ? "Alliance" : "Horde";
            var other = side == "A" ? "Horde" : "Alliance";
            var what = page.Kind switch { EntityKind.Npc => "NPC", EntityKind.Quest => "quest", _ => page.Kind.ToString().ToLowerInvariant() };
            FactionNote = $"An {name} {what}, so it's shown as the {name} see it. You're set to {other}.";
        }

        MainSections = page.Sections.Where(s => !s.Side).Select(s => new SectionVm(s, services)).Where(s => s.IsShown).ToList();
        SideSections = page.Sections.Where(s => s.Side).Select(s => new SectionVm(s, services)).Where(s => s.IsShown).ToList();

        // A profession's recipes share one skill line: to 300, or 375 when any skill-up goes past 300.
        var highest = MainSections.Select(s => s.HighestMark()).DefaultIfEmpty(0).Max();
        if (highest > 0) foreach (var s in MainSections) s.SetMarkMax(highest > 300 ? 375 : 300);

        // The page's own map, with what this faction uses.
        if (page.Map is { } map)
        {
            var markers = map.Markers.Where(m => m.Side is null || m.Side == faction).ToList();
            var anyRowHere = AllRows().Any(r => r.Row.Spot?.Map == map.Map);
            if (markers.Count > 0 || map.Spawns is { Count: > 0 } || anyRowHere) HeroMap = new HeroMapVm(this, map.Map, markers, map.Spawns, services.Maps);

            // Rows for the creatures drawn on the map get a dot of their colour (the map's colours go in this order).
            if (HeroMap is not null && map.Spawns is { Count: > 0 } drawn)
            {
                var swatches = new Dictionary<PageLink, Brush>();
                var k = 0;
                foreach (var sp in drawn.Where(sp => sp.Map == map.Map))
                {
                    var brush = MapColors.Spawns[k++ % MapColors.Spawns.Length];
                    if (sp.Link is { } l) swatches.TryAdd(l, brush);
                }
                foreach (var row in MainSections.SelectMany(sec => sec.FilteredRows))
                    if (row.Link is { } l && swatches.TryGetValue(l, out var brush)) row.Swatch = brush;
            }
        }

        KindLabel = page.Kind switch
        {
            EntityKind.Npc => "NPC",
            EntityKind.Instance => page.Tags.FirstOrDefault()?.Text ?? "Dungeon",
            EntityKind.Directory => "Browse",
            _ => page.Kind.ToString(),
        };
        var isRaid = page.Kind == EntityKind.Instance && page.Tags.FirstOrDefault()?.Text == "Raid";
        Breadcrumb = page.Kind switch
        {
            EntityKind.Zone => "Zones",
            EntityKind.Instance => isRaid ? "Raids" : "Dungeons",
            EntityKind.Class => "Classes",
            EntityKind.Profession => "Professions",
            EntityKind.Quest => page.Facts.FirstOrDefault(f => f.Label == "Zone")?.Value ?? "Quests",
            EntityKind.Item => "Items",
            EntityKind.Npc => "NPCs",
            EntityKind.Object => "Objects",
            EntityKind.Spell => page.Tags.FirstOrDefault()?.Text ?? "Spells",
            _ => string.Empty,
        };
        BreadcrumbLink = page.Kind switch
        {
            EntityKind.Zone => new PageLink(EntityKind.Directory, ForeverDbImporter.ZonesDirectory),
            EntityKind.Instance => new PageLink(EntityKind.Directory, isRaid ? ForeverDbImporter.RaidsDirectory : ForeverDbImporter.DungeonsDirectory),
            EntityKind.Class => new PageLink(EntityKind.Directory, ForeverDbImporter.ClassesDirectory),
            EntityKind.Profession => new PageLink(EntityKind.Directory, ForeverDbImporter.ProfessionsDirectory),
            EntityKind.Quest => page.Facts.FirstOrDefault(f => f.Label == "Zone")?.Link,
            _ => null,
        };
    }

    public EntityPage Page { get; }
    public PageServices Services => _services;
    public PageLink Link => new(Page.Kind, Page.Id);
    public string Title => Page.Title;
    public Brush TitleBrush => ToneBrushes.For(Page.TitleTone);
    public bool ShowIcon => Page.ShowIcon;
    public Brush IconFrame => ToneBrushes.Frame(Page.TitleTone);
    public Brush IconFill => ToneBrushes.Soft(Page.TitleTone);
    public string IconLetter => Page.Title.Length > 0 ? Page.Title[..1].ToUpperInvariant() : "?";

    public string KindLabel { get; }
    public string Breadcrumb { get; }
    public PageLink? BreadcrumbLink { get; }
    public bool HasBreadcrumbLink => BreadcrumbLink is not null;

    public IReadOnlyList<TagVm> Tags { get; }
    public bool HasTags => Tags.Count > 0;
    public IReadOnlyList<PageText> Summary { get; }
    public bool HasSummary => Summary.Count > 0;
    public IReadOnlyList<StatVm> Stats { get; }
    public bool HasStats => Stats.Count > 0;

    /// <summary>An item's in-game tooltip, shown on its page and when it's hovered anywhere.</summary>
    public TooltipVm? Tooltip { get; }
    public bool HasTooltip => Tooltip is not null;

    public HeroMapVm? HeroMap { get; }

    /// <summary>Said when the page is the other faction's and is shown as they see it.</summary>
    public string FactionNote { get; } = string.Empty;
    public bool HasHeroMap => HeroMap is not null;
    public IReadOnlyList<FactVm> Facts { get; }
    public bool HasFacts => Facts.Count > 0;
    public IReadOnlyList<SectionVm> MainSections { get; }
    public IReadOnlyList<SectionVm> SideSections { get; }
    public bool IsEmpty => MainSections.Count == 0 && !HasStats && !HasHeroMap && !HasTooltip;
    public bool HasSide => HasFacts || SideSections.Count > 0;

    /// <summary>Every section on the page, those inside tabs included (the chosen sort only, for a switch).</summary>
    public IEnumerable<SectionVm> AllSections() => MainSections.Concat(SideSections).SelectMany(s => s.WithInner());

    /// <summary>Every row on the page, tabs included.</summary>
    public IEnumerable<RowVm> AllRows() => AllSections().SelectMany(s => s.Rows);
}

/// <summary>An item's tooltip: its lines, each in the game's colour, some with words on the right.</summary>
public sealed class TooltipVm
{
    public TooltipVm(IEnumerable<TooltipLine> lines)
    {
        var list = lines.ToList();
        Title = list[0].Text;
        TitleBrush = ToneBrushes.For(list[0].Tone);
        Lines = list.Skip(1).Select(l => new TooltipLineVm(l)).ToList();
    }

    public string Title { get; }
    public Brush TitleBrush { get; }
    public IReadOnlyList<TooltipLineVm> Lines { get; }
}

public sealed class TooltipLineVm
{
    public TooltipLineVm(TooltipLine line)
    {
        Text = line.Text;
        Right = line.Right ?? string.Empty;
        Foreground = line.Tone switch
        {
            Tone.Default => ToneBrushes.Text,
            Tone.Accent => ToneBrushes.Flavor,
            _ => ToneBrushes.For(line.Tone),
        };
        IsSmall = line.Tone == Tone.Muted;
    }

    public string Text { get; }
    public string Right { get; }
    public bool HasRight => Right.Length > 0;
    public Brush Foreground { get; }
    public bool IsSmall { get; }
}

public sealed class TagVm
{
    public TagVm(PageTag tag)
    {
        Text = tag.Text;
        Foreground = tag.Tone == Tone.Default ? ToneBrushes.Muted : ToneBrushes.For(tag.Tone);
        Background = tag.Tone == Tone.Default ? null : ToneBrushes.Soft(tag.Tone);
    }

    public string Text { get; }
    public Brush Foreground { get; }
    public Brush? Background { get; }
}

public sealed class StatVm
{
    public StatVm(PageStat stat)
    {
        Label = stat.Label;
        Value = stat.Value;
        Foreground = ToneBrushes.For(stat.Tone);
    }

    public string Label { get; }
    public string Value { get; }
    public Brush Foreground { get; }
}

public sealed class FactVm
{
    public FactVm(PageFact fact) => Fact = fact;
    public PageFact Fact { get; }
    public string Label => Fact.Label;
    public string Value => Fact.Value;
    public PageLink? Link => Fact.Link;
    public bool IsLink => Fact.Link is not null;
    public bool IsText => Fact.Link is null;
}

/// <summary>
/// A section: its heading and rows (the first few, until "Show all"), or its tabs. Rows only the other faction can
/// use are left out, and the heading's count ("17 quests · levels 12–17") is of the rows that are left.
/// </summary>
public sealed class SectionVm : ObservableObject
{
    /// <summary>Long sections without their own limit show this many rows before "Show all".</summary>
    private const int DefaultFirst = 25;

    private readonly PageServices _services;
    private bool _expanded;
    private TabVm? _selectedTab;

    public SectionVm(PageSection section, PageServices services)
    {
        Section = section;
        _services = services;
        var faction = services.Faction;
        FilteredRows = section.Rows.Where(services.Shows)
            .Select((r, i) => new RowVm(r, services, i == 0)).ToList();
        if (FilteredRows.Any(r => r.HasSpot)) foreach (var r in FilteredRows) r.ReserveSpot = true;
        Rows = FilteredRows;
        if (section.Kind == SectionKind.Progress)
        {
            for (var i = 0; i < Rows.Count; i++) Rows[i].IsLast = i == Rows.Count - 1;
        }
        Tabs = section.Tabs?.Select((t, i) => new TabVm(t, i + 1, this, services)).Where(t => t.Sections.Count > 0).ToList() ?? new List<TabVm>();

        // A switch (recipes by rank or by type) opens on the way it was last left.
        var first = section.Kind == SectionKind.Switch ? Math.Clamp(services.Settings.RecipeSort, 0, Math.Max(0, Tabs.Count - 1)) : 0;
        _selectedTab = Tabs.ElementAtOrDefault(first);
        if (_selectedTab is not null) _selectedTab.IsSelected = true;
        ShowAllCommand = new RelayCommand(() => Expanded = !Expanded);

        // Hidden when every row was for the other faction.
        IsShown = (section.ShowTo is null || section.ShowTo == faction) && (section.Rows.Count == 0 || Rows.Count > 0 || Tabs.Count > 0);
        AsideText = MakeAside();
    }

    public PageSection Section { get; }
    public SectionKind Kind => Section.Kind;
    public string Title => Section.Title;

    /// <summary>False when every row on it is for the other faction.</summary>
    public bool IsShown { get; }

    /// <summary>The quiet words beside the title, e.g. "17 quests · levels 12–17".</summary>
    public string AsideText { get; }
    public string Aside => AsideText;
    public bool HasAside => AsideText.Length > 0;
    public string Note => Section.Note ?? string.Empty;
    public bool HasNote => Note.Length > 0;

    /// <summary>The rows this faction sees, all of them (not just the first few).</summary>
    public IReadOnlyList<RowVm> FilteredRows { get; }
    public IReadOnlyList<RowVm> Rows { get; }
    public int VisibleCount => Rows.Count;
    public IReadOnlyList<TabVm> Tabs { get; }

    /// <summary>The top of the skill line a recipe section's bars are drawn on (the same for every section on a page).</summary>
    public int MarkMax { get; private set; } = 60;

    /// <summary>Draw this section's bars, and those of the sections in its tabs, on a line up to <paramref name="max"/>.</summary>
    public void SetMarkMax(int max)
    {
        if (Kind == SectionKind.SkillBars)
        {
            MarkMax = max;
            foreach (var r in FilteredRows) r.MarkMax = max;
        }
        foreach (var inner in Tabs.SelectMany(t => t.Sections)) inner.SetMarkMax(max);
    }

    /// <summary>The highest skill-up point in this section and its tabs.</summary>
    public int HighestMark() => Math.Max(
        Kind == SectionKind.SkillBars ? FilteredRows.Select(r => r.Marks.Count > 0 ? r.Marks[^1] : 0).DefaultIfEmpty(0).Max() : 0,
        Tabs.SelectMany(t => t.Sections).Select(s => s.HighestMark()).DefaultIfEmpty(0).Max());

    private string MakeAside()
    {
        if (Section.CountNoun is not { Length: > 0 } noun) return Section.Aside ?? string.Empty;
        var plural = noun.EndsWith('y') ? noun[..^1] + "ies" : noun + "s";
        var parts = new List<string> { Rows.Count == 1 ? $"1 {noun}" : $"{Rows.Count:N0} {plural}" };
        var levels = Rows.Select(r => r.Row.Level).Where(l => l > 0).ToList();
        if (levels.Count > 0) parts.Add(levels.Min() == levels.Max() ? $"level {levels.Min()}" : $"levels {levels.Min()}–{levels.Max()}");
        if (!string.IsNullOrEmpty(Section.Aside)) parts.Add(Section.Aside);
        return string.Join(" · ", parts);
    }

    private int First => Section.ShowFirst > 0 ? Section.ShowFirst : Rows.Count > DefaultFirst + 5 ? DefaultFirst : 0;

    public bool Expanded
    {
        get => _expanded;
        set
        {
            if (!SetProperty(ref _expanded, value)) return;
            OnPropertyChanged(nameof(VisibleRows));
            OnPropertyChanged(nameof(ShowAllText));
        }
    }

    public IReadOnlyList<RowVm> VisibleRows => Expanded || First == 0 || Rows.Count <= First ? Rows : Rows.Take(First).ToList();
    public bool CanShowAll => First > 0 && Rows.Count > First;
    public string ShowAllText => Expanded ? "Show fewer" : $"Show all {Rows.Count.ToString("N0", CultureInfo.CurrentCulture)}";
    public RelayCommand ShowAllCommand { get; }

    public TabVm? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedTab)) return;
            if (_selectedTab is not null) _selectedTab.IsSelected = false;
            _selectedTab = value;
            _selectedTab.IsSelected = true;
            if (Kind == SectionKind.Switch)
            {
                _services.Settings.RecipeSort = Tabs.ToList().IndexOf(value);
                _services.Settings.Save();
            }
            OnPropertyChanged();
        }
    }

    /// <summary>This section and those inside its tabs (for a switch, only the chosen tab's: the others show the same rows).</summary>
    public IEnumerable<SectionVm> WithInner()
    {
        yield return this;
        var tabs = Kind == SectionKind.Switch ? (SelectedTab is null ? Enumerable.Empty<TabVm>() : new[] { SelectedTab }) : Tabs;
        foreach (var inner in tabs.SelectMany(t => t.Sections).SelectMany(s => s.WithInner())) yield return inner;
    }

    public IEnumerable<RowVm> AllRows() => WithInner().SelectMany(s => s.Rows);
}

/// <summary>One tab of a tabbed section (a boss), or one way of a switch ("Type"): its number, name and own sections.</summary>
public sealed class TabVm : ObservableObject
{
    private readonly SectionVm _owner;
    private bool _isSelected;

    private readonly PageServices _services;
    private BitmapSource? _iconImage;
    private bool _iconRequested;

    public TabVm(PageTab tab, int number, SectionVm owner, PageServices services)
    {
        Tab = tab;
        Number = number;
        _owner = owner;
        _services = services;
        Sections = tab.Sections.Select(s => new SectionVm(s, services)).Where(s => s.IsShown).ToList();
        SelectCommand = new RelayCommand(() => _owner.SelectedTab = this);
    }

    public PageTab Tab { get; }
    public int Number { get; }
    public string Title => Tab.Title;
    public PageLink? Link => Tab.Link;
    public bool IsLink => Tab.Link is not null;
    public string Note => Tab.Note ?? string.Empty;
    public string Sub => Tab.Sub ?? string.Empty;
    public bool HasSub => Sub.Length > 0;
    public bool HasIcon => Tab.Icon is not null;

    /// <summary>A boss's portrait, loaded when the list is first drawn.</summary>
    public BitmapSource? IconImage
    {
        get
        {
            if (!_iconRequested && Tab.Icon is { } icon)
            {
                _iconRequested = true;
                _ = LoadIconAsync(icon);
            }
            return _iconImage;
        }
    }

    public bool HasIconImage => _iconImage is not null;

    private async Task LoadIconAsync(string icon)
    {
        _iconImage = await _services.Icons.GetAsync(icon);
        if (_iconImage is null) return;
        OnPropertyChanged(nameof(IconImage));
        OnPropertyChanged(nameof(HasIconImage));
    }

    public IReadOnlyList<SectionVm> Sections { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value) _owner.SelectedTab = this;
        }
    }
}

/// <summary>A dot on a step's small map: where a creature stands, in its colour.</summary>
public sealed record MiniDot(double Left, double Top, Brush Fill);

/// <summary>One row: a name that may open a page, with its kind, detail, tags, chance bar, step number or map.</summary>
public sealed class RowVm : ObservableObject, IHoverSource
{
    private readonly PageServices _services;
    private BitmapSource? _miniMap;
    private bool _miniMapRequested;
    private BitmapSource? _iconImage;
    private bool _iconRequested;
    private TooltipVm? _itemTooltip;
    private bool _tooltipRequested;

    public RowVm(PageRow row, PageServices services, bool first)
    {
        Row = row;
        _services = services;
        IsFirst = first;
    }

    /// <summary>The row has (or may get) a game icon: items and spells, classes and professions.</summary>
    public bool HasIcon => Row.Icon is not null || Row.Link?.Kind is EntityKind.Item or EntityKind.Spell;

    /// <summary>The game's icon, loaded (and downloaded the first time) when the row is first drawn.</summary>
    public BitmapSource? IconImage
    {
        get
        {
            if (!_iconRequested && HasIcon)
            {
                _iconRequested = true;
                _ = LoadIconAsync();
            }
            return _iconImage;
        }
    }

    public bool HasIconImage => _iconImage is not null;

    private async Task LoadIconAsync()
    {
        var icon = Row.Icon ?? (Row.Link is { } link ? await _services.Icons.LookUpAsync(link.Kind, link.Id) : null);
        if (icon is null) return;
        _iconImage = await _services.Icons.GetAsync(icon);
        if (_iconImage is null) return;
        OnPropertyChanged(nameof(IconImage));
        OnPropertyChanged(nameof(HasIconImage));
    }

    /// <summary>The row is an item: hovering it shows the item's tooltip.</summary>
    public bool IsItem => Row.Link?.Kind == EntityKind.Item;

    /// <summary>The item's in-game tooltip, read from its page the first time it's hovered.</summary>
    public TooltipVm? ItemTooltip
    {
        get
        {
            if (!_tooltipRequested && Row.Link is { Kind: EntityKind.Item } link)
            {
                _tooltipRequested = true;
                if (_services.LoadPage(link)?.Tooltip is { Count: > 0 } lines) _itemTooltip = new TooltipVm(lines);
            }
            return _itemTooltip;
        }
    }

    /// <summary>Hovering the row shows a card: an item's or spell's in-game tooltip, or a quest's, creature's or object's short card.</summary>
    public bool HasHover => Hover.Has(Row.Link);

    private object? _hover;
    private bool _hoverRequested;

    /// <summary>What hovering shows (a <see cref="TooltipVm"/> or a <see cref="HoverCardVm"/>), read from the linked page the first time.</summary>
    public object? HoverContent
    {
        get
        {
            if (_hoverRequested || Row.Link is not { } link || !HasHover) return _hover;
            _hoverRequested = true;
            return _hover = link.Kind == EntityKind.Item ? ItemTooltip : Hover.For(link, _services);
        }
    }

    public PageRow Row { get; }
    public string Text => Row.Text;
    public PageLink? Link => Row.Link;
    public bool IsLink => Row.Link is not null;
    public Brush Foreground => ToneBrushes.For(Row.Tone);
    public Brush IconFrame => ToneBrushes.Frame(Row.Tone);
    public Brush IconFill => ToneBrushes.Soft(Row.Tone);
    public string IconLetter => Row.Text.Length > 0 ? Row.Text[..1].ToUpperInvariant() : "?";

    /// <summary>The line under the name; left out when the map key under it says the same (who drops it, how often).</summary>
    public string Sub => HasMapKey && Row.Sub?.StartsWith("From ", StringComparison.Ordinal) == true ? string.Empty : Row.Sub ?? string.Empty;
    public bool HasSub => Sub.Length > 0;
    public string Detail => Row.Detail ?? string.Empty;
    public bool HasDetail => Detail.Length > 0;
    public string Tag => Row.Tag ?? string.Empty;
    public bool HasTag => Tag.Length > 0;
    public string Badge => Row.Badge ?? string.Empty;
    public bool HasBadge => Badge.Length > 0;
    public string Lead => Row.Lead ?? string.Empty;
    public bool HasLead => Lead.Length > 0;
    public bool Highlight => Row.Highlight;
    public bool IsFirst { get; }

    /// <summary>A spell's rank levels or a recipe's skill-up points, drawn on a line.</summary>
    public IReadOnlyList<int> Marks => Row.Marks ?? (IReadOnlyList<int>)Array.Empty<int>();
    public bool HasMarks => Marks.Count > 0;

    /// <summary>The detail and the line under the name together ("9 ranks · 1–60 · Passive"), for rows with a line drawn on the right.</summary>
    public string DetailAndSub => string.Join(" · ", new[] { Detail, Sub }.Where(t => t.Length > 0));
    public bool HasDetailAndSub => DetailAndSub.Length > 0;

    /// <summary>The colour of this creature's dots on the page's map, when it's drawn there.</summary>
    public Brush? Swatch { get; set; }
    public bool HasSwatch => Swatch is not null;

    /// <summary>Room is kept for a map pin when any row in the section has one, so the numbers line up.</summary>
    public bool ReserveSpot { get; set; }

    /// <summary>The top of the line (set by the section).</summary>
    public int MarkMax { get; set; } = 60;
    public bool IsLast { get; set; }

    public string NumberText => Row.Number?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    public string StepLabel => Row.Number is int n ? (HasLead ? $"Step {n} · {Lead}" : $"Step {n}") : Lead;

    /// <summary>The drop chance as a bar's width (0-60 px).</summary>
    public double ChanceWidth => Row.Chance is double c ? Math.Clamp(c, 0, 100) * 0.6 : 0;
    public bool HasChance => Row.Chance is > 0;

    public Thickness Indent => new(Row.Indent * 20, 0, 0, 0);

    public bool HasSpot => Row.Spot is not null || Row.Spawns is { Count: > 0 };
    public string Where => Row.Spot is { } s
        ? string.Create(CultureInfo.InvariantCulture, $"{s.X:0.0}, {s.Y:0.0}")
        : string.Empty;

    /// <summary>The creatures this row's dots are, with their colours, for the key under a step's small map.</summary>
    public IReadOnlyList<MapKeyVm> MapKey => _mapKey ??= MakeKey();
    private IReadOnlyList<MapKeyVm>? _mapKey;
    public bool HasMapKey => MapKey.Count > 1;

    private IReadOnlyList<MapKeyVm> MakeKey() =>
        (Row.Spawns ?? new List<PageSpawns>()).Where(s => Row.Spot is null || s.Map == Row.Spot.Map)
            .Select((s, i) => new MapKeyVm(s.Label, s.Detail?.Replace(" drop chance", string.Empty) ?? $"{s.Points.Count / 2} spawns", MapColors.Spawns[i % MapColors.Spawns.Length])
            {
                Link = s.Link,
                Level = s.Level is { Length: > 0 } level ? "Level " + level : string.Empty,
                Icon = s.Icon,
                Icons = _services.Icons,
            })
            .ToList();

    /// <summary>A small crop of the zone map around the place and every spawn, for step cards. Loads (and downloads) on first use.</summary>
    public BitmapSource? MiniMap
    {
        get
        {
            if (!_miniMapRequested && (Row.Spot ?? FirstSpawnSpot()) is { } spot)
            {
                _miniMapRequested = true;
                _ = LoadMiniMapAsync(spot);
            }
            return _miniMap;
        }
    }

    private PageSpot? FirstSpawnSpot() =>
        Row.Spawns?.FirstOrDefault(s => s.Points.Count >= 2) is { } s ? new PageSpot(s.Map, s.Points[0], s.Points[1]) : null;

    public bool HasMiniMap => MiniMap is not null;

    /// <summary>The spawn dots on the small map.</summary>
    public IReadOnlyList<MiniDot> MiniDots { get; private set; } = Array.Empty<MiniDot>();

    private async Task LoadMiniMapAsync(PageSpot spot)
    {
        var image = await _services.Maps.GetAsync(spot.Map);
        if (image is null) return;
        var spawns = (Row.Spawns ?? new List<PageSpawns>()).Where(s => s.Map == spot.Map).ToList();
        var points = new List<Point> { new(spot.X, spot.Y) };
        foreach (var s in spawns)
            for (var i = 0; i + 1 < s.Points.Count; i += 2) points.Add(new Point(s.Points[i], s.Points[i + 1]));
        var (crop, place) = MapImages.CropAround(image, points, MiniMapWidth, MiniMapHeight, MiniMapZoom);
        _miniMap = crop;

        var dots = new List<MiniDot>();
        for (var k = 0; k < spawns.Count; k++)
        {
            var fill = MapColors.Spawns[k % MapColors.Spawns.Length];
            for (var i = 0; i + 1 < spawns[k].Points.Count; i += 2)
            {
                var at = place(spawns[k].Points[i], spawns[k].Points[i + 1]);
                dots.Add(new MiniDot(at.X - MiniDotSize / 2, at.Y - MiniDotSize / 2, fill));
            }
        }
        MiniDots = dots;
        var pin = place(spot.X, spot.Y);
        DotLeft = pin.X - DotSize / 2;
        DotTop = pin.Y - DotSize / 2;
        ShowPin = Row.Number is not null || spawns.Count == 0;
        OnPropertyChanged(nameof(MiniMap));
        OnPropertyChanged(nameof(HasMiniMap));
        OnPropertyChanged(nameof(MiniDots));
        OnPropertyChanged(nameof(DotLeft));
        OnPropertyChanged(nameof(DotTop));
        OnPropertyChanged(nameof(ShowPin));
    }

    /// <summary>Where the place's dot goes on the small map.</summary>
    public double DotLeft { get; private set; }
    public double DotTop { get; private set; }

    /// <summary>The place's own dot: hidden when the row's spawns are the dots.</summary>
    public bool ShowPin { get; private set; } = true;
    public const double DotSize = 12;
    public const double MiniDotSize = 5;

    public const int MiniMapWidth = 168, MiniMapHeight = 112;

    /// <summary>How close the crop can get: 1/3 of the zone's width.</summary>
    private const double MiniMapZoom = 3;
}

/// <summary>One creature in a step's small map key: its portrait, name, level, drop chance and the colour of its dots.</summary>
public sealed class MapKeyVm : ObservableObject
{
    private BitmapSource? _image;
    private bool _requested;

    public MapKeyVm(string label, string detail, Brush fill)
    {
        Label = label;
        Detail = detail;
        Fill = fill;
    }

    public string Label { get; }
    public string Detail { get; }
    public Brush Fill { get; }
    public PageLink? Link { get; init; }
    public bool IsLink => Link is not null;
    public string Level { get; init; } = string.Empty;
    public bool HasLevel => Level.Length > 0;
    public string? Icon { get; init; }
    public IconLibrary? Icons { get; init; }
    public bool HasIcon => Icon is not null;

    public BitmapSource? IconImage
    {
        get
        {
            if (!_requested && Icon is { } icon && Icons is { } icons)
            {
                _requested = true;
                _ = LoadAsync(icons, icon);
            }
            return _image;
        }
    }

    public bool HasIconImage => _image is not null;

    private async Task LoadAsync(IconLibrary icons, string icon)
    {
        _image = await icons.GetAsync(icon);
        if (_image is null) return;
        OnPropertyChanged(nameof(IconImage));
        OnPropertyChanged(nameof(HasIconImage));
    }
}

/// <summary>
/// The zone map near the top of a page: a zone's hubs (hover for their quests, click to see them on the big map),
/// quests away from the hubs, a creature's spawns, a dungeon's entrance.
/// </summary>
public sealed class HeroMapVm : ObservableObject
{
    private BitmapSource? _image;

    public HeroMapVm(PageViewModel page, int map, IReadOnlyList<PageMarker> markers, IReadOnlyList<PageSpawns>? spawns, MapImages maps)
    {
        Map = map;
        Markers = markers;
        Spawns = spawns;
        _page = page;
        _ = LoadAsync(maps);
    }

    private readonly PageViewModel _page;
    private IReadOnlyList<MapPlace>? _places;

    public int Map { get; }
    public IReadOnlyList<PageMarker> Markers { get; }
    public IReadOnlyList<PageSpawns>? Spawns { get; }

    /// <summary>The marks, placed on the map's 1000 × 667 drawing (built when first drawn, once the sections exist).</summary>
    public IReadOnlyList<MapPlace> Places
    {
        get
        {
            if (_places is null)
            {
                _places = MapContent.Build(_page, Map, compact: true).Places;
                foreach (var p in _places)
                {
                    p.Place(HeroWidth, HeroHeight);
                    p.Scale = 1.4;   // the 1000-wide drawing is shown at about 70%
                }
            }
            return _places;
        }
    }

    public const double HeroWidth = 1000, HeroHeight = 667;

    public BitmapSource? Image
    {
        get => _image;
        private set
        {
            if (SetProperty(ref _image, value)) OnPropertyChanged(nameof(HasImage));
        }
    }

    public bool HasImage => Image is not null;

    private async Task LoadAsync(MapImages maps) => Image = await maps.GetAsync(Map);
}

/// <summary>Something in a list that shows a card when hovered (a page's row, a search result).</summary>
public interface IHoverSource
{
    bool HasHover { get; }
    bool IsItem { get; }
    object? HoverContent { get; }
}

/// <summary>What hovering a link shows: the in-game tooltip of an item or spell, otherwise a short card from its page.</summary>
public static class Hover
{
    public static bool Has(PageLink? link) => link?.Kind is EntityKind.Item or EntityKind.Spell or EntityKind.Quest or EntityKind.Npc or EntityKind.Object;

    public static object? For(PageLink link, PageServices services)
    {
        if (services.LoadPage(link) is not { } page) return null;
        if (page.Tooltip is { Count: > 0 } lines) return new TooltipVm(lines);
        return link.Kind == EntityKind.Item ? null : new HoverCardVm(page, services);
    }
}

/// <summary>
/// The card a quest, creature or object shows when hovered: what it is, its name, the page's first sentence and a few
/// of its facts (level, zone, who gives it), so a glance answers most questions without opening the page.
/// </summary>
public sealed class HoverCardVm : ObservableObject
{
    private BitmapSource? _image;

    public HoverCardVm(EntityPage page, PageServices services)
    {
        Kind = page.Kind switch { EntityKind.Npc => "NPC", _ => page.Kind.ToString() };
        Title = page.Title;
        TitleBrush = ToneBrushes.For(page.TitleTone);
        Tags = string.Join(" · ", page.Tags.Select(t => t.Text).Take(3));
        Summary = string.Concat(page.Summary.Where(t => t.Side is null || t.Side == services.Faction).Select(t => t.Text));
        // Facts the tags don't already say ("Level 20", "Humanoid"), without the database ids.
        var tags = page.Tags.Select(t => t.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Facts = page.Facts
            .Where(f => f.Side is null || f.Side == services.Faction)
            .Where(f => !f.Label.EndsWith(" ID", StringComparison.Ordinal) && !tags.Contains(f.Value) && !tags.Contains($"{f.Label} {f.Value}"))
            .Take(4).Select(f => new FactVm(f)).ToList();
        if (page.Icon is { } icon) _ = LoadAsync(services.Icons, icon);
        IsPortrait = page.Icon?.StartsWith("creature-display-", StringComparison.Ordinal) == true;
        HasIcon = page.Icon is not null;
    }

    public bool HasIcon { get; }

    public string Kind { get; }
    public string Title { get; }
    public Brush TitleBrush { get; }
    public string Tags { get; }
    public bool HasTags => Tags.Length > 0;
    public string Summary { get; }
    public bool HasSummary => Summary.Length > 0;
    public IReadOnlyList<FactVm> Facts { get; }
    public bool IsPortrait { get; }

    public BitmapSource? IconImage
    {
        get => _image;
        private set
        {
            if (SetProperty(ref _image, value)) OnPropertyChanged(nameof(HasIconImage));
        }
    }

    public bool HasIconImage => _image is not null;

    private async Task LoadAsync(IconLibrary icons, string icon) => IconImage = await icons.GetAsync(icon);
}
