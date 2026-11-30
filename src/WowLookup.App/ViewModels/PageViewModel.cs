using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WowLookup.App.Maps;
using WowLookup.Core;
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

/// <summary>
/// A page ready to show: the heading (tags, title, summary), the big numbers and map, the sections in the
/// main column, and the facts and side sections in the column beside it.
/// </summary>
public sealed class PageViewModel : ObservableObject
{
    private readonly IconLibrary _icons;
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
        var icon = Page.Icon ?? await _icons.LookUpAsync(Page.Kind, Page.Id);
        if (icon is not null) IconImage = await _icons.GetAsync(icon);
    }

    public PageViewModel(EntityPage page, MapImages maps, IconLibrary icons)
    {
        Page = page;
        _icons = icons;
        if (page.ShowIcon) _ = LoadIconAsync();
        Tags = page.Tags.Select(t => new TagVm(t)).ToList();
        Summary = page.Summary;
        Stats = page.Stats.Select(s => new StatVm(s)).ToList();
        Facts = page.Facts.Select(f => new FactVm(f)).ToList();
        HeroMap = page.Map is { } map && map.Markers.Count > 0 ? new HeroMapVm(map, maps) : null;

        MainSections = page.Sections.Where(s => !s.Side).Select(s => new SectionVm(s, maps, icons)).ToList();
        SideSections = page.Sections.Where(s => s.Side).Select(s => new SectionVm(s, maps, icons)).ToList();

        KindLabel = page.Kind switch
        {
            EntityKind.Npc => "NPC",
            EntityKind.Instance => page.Tags.FirstOrDefault()?.Text ?? "Dungeon",
            EntityKind.Directory => "Browse",
            _ => page.Kind.ToString(),
        };
        Breadcrumb = page.Kind switch
        {
            EntityKind.Zone => "Zones",
            EntityKind.Instance => "Dungeons and raids",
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
            EntityKind.Zone => new PageLink(EntityKind.Directory, 1),
            EntityKind.Instance => new PageLink(EntityKind.Directory, 2),
            EntityKind.Class => new PageLink(EntityKind.Directory, 3),
            EntityKind.Profession => new PageLink(EntityKind.Directory, 4),
            EntityKind.Quest => page.Facts.FirstOrDefault(f => f.Label == "Zone")?.Link,
            _ => null,
        };
    }

    public EntityPage Page { get; }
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
    public HeroMapVm? HeroMap { get; }
    public bool HasHeroMap => HeroMap is not null;
    public IReadOnlyList<FactVm> Facts { get; }
    public bool HasFacts => Facts.Count > 0;
    public IReadOnlyList<SectionVm> MainSections { get; }
    public IReadOnlyList<SectionVm> SideSections { get; }
    public bool IsEmpty => MainSections.Count == 0 && !HasStats && !HasHeroMap;
    public bool HasSide => HasFacts || SideSections.Count > 0;

    /// <summary>Every row on the page, tabs included, for the map panel's pins.</summary>
    public IEnumerable<RowVm> AllRows() =>
        MainSections.Concat(SideSections).SelectMany(s => s.AllRows());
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

/// <summary>A section: its heading and rows (the first few, until "Show all"), or its tabs.</summary>
public sealed class SectionVm : ObservableObject
{
    /// <summary>Long sections without their own limit show this many rows before "Show all".</summary>
    private const int DefaultFirst = 25;

    private bool _expanded;
    private TabVm? _selectedTab;

    public SectionVm(PageSection section, MapImages maps, IconLibrary icons)
    {
        Section = section;
        Rows = section.Rows.Select((r, i) => new RowVm(r, maps, icons, i == 0)).ToList();
        if (section.Kind == SectionKind.Progress)
        {
            for (var i = 0; i < Rows.Count; i++) Rows[i].IsLast = i == Rows.Count - 1;
        }
        Tabs = section.Tabs?.Select((t, i) => new TabVm(t, i + 1, this, maps, icons)).ToList() ?? new List<TabVm>();
        _selectedTab = Tabs.FirstOrDefault();
        if (_selectedTab is not null) _selectedTab.IsSelected = true;
        ShowAllCommand = new RelayCommand(() => Expanded = !Expanded);
    }

    public PageSection Section { get; }
    public SectionKind Kind => Section.Kind;
    public string Title => Section.Title;
    public string Aside => Section.Aside ?? string.Empty;
    public bool HasAside => Aside.Length > 0;
    public string Note => Section.Note ?? string.Empty;
    public bool HasNote => Note.Length > 0;
    public IReadOnlyList<RowVm> Rows { get; }
    public IReadOnlyList<TabVm> Tabs { get; }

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
            OnPropertyChanged();
        }
    }

    public IEnumerable<RowVm> AllRows() => Rows.Concat(Tabs.SelectMany(t => t.Sections.SelectMany(s => s.AllRows())));
}

/// <summary>One tab of a tabbed section (a boss): its number, name and own sections.</summary>
public sealed class TabVm : ObservableObject
{
    private readonly SectionVm _owner;
    private bool _isSelected;

    public TabVm(PageTab tab, int number, SectionVm owner, MapImages maps, IconLibrary icons)
    {
        Tab = tab;
        Number = number;
        _owner = owner;
        Sections = tab.Sections.Select(s => new SectionVm(s, maps, icons)).ToList();
        SelectCommand = new RelayCommand(() => _owner.SelectedTab = this);
    }

    public PageTab Tab { get; }
    public int Number { get; }
    public string Title => Tab.Title;
    public PageLink? Link => Tab.Link;
    public bool IsLink => Tab.Link is not null;
    public string Note => Tab.Note ?? string.Empty;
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

/// <summary>One row: a name that may open a page, with its kind, detail, tags, chance bar, step number or map.</summary>
public sealed class RowVm : ObservableObject
{
    private readonly MapImages _maps;
    private readonly IconLibrary _icons;
    private BitmapSource? _miniMap;
    private bool _miniMapRequested;
    private BitmapSource? _iconImage;
    private bool _iconRequested;

    public RowVm(PageRow row, MapImages maps, IconLibrary icons, bool first)
    {
        Row = row;
        _maps = maps;
        _icons = icons;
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
        var icon = Row.Icon ?? (Row.Link is { } link ? await _icons.LookUpAsync(link.Kind, link.Id) : null);
        if (icon is null) return;
        _iconImage = await _icons.GetAsync(icon);
        if (_iconImage is null) return;
        OnPropertyChanged(nameof(IconImage));
        OnPropertyChanged(nameof(HasIconImage));
    }

    public PageRow Row { get; }
    public string Text => Row.Text;
    public PageLink? Link => Row.Link;
    public bool IsLink => Row.Link is not null;
    public Brush Foreground => ToneBrushes.For(Row.Tone);
    public Brush IconFrame => ToneBrushes.Frame(Row.Tone);
    public Brush IconFill => ToneBrushes.Soft(Row.Tone);
    public string IconLetter => Row.Text.Length > 0 ? Row.Text[..1].ToUpperInvariant() : "?";

    public string Sub => Row.Sub ?? string.Empty;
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
    public bool IsLast { get; set; }

    public string NumberText => Row.Number?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    public string StepLabel => Row.Number is int n ? (HasLead ? $"Step {n} · {Lead}" : $"Step {n}") : Lead;

    /// <summary>The drop chance as a bar's width (0-60 px).</summary>
    public double ChanceWidth => Row.Chance is double c ? Math.Clamp(c, 0, 100) * 0.6 : 0;
    public bool HasChance => Row.Chance is > 0;

    public Thickness Indent => new(Row.Indent * 20, 0, 0, 0);

    public bool HasSpot => Row.Spot is not null;
    public string Where => Row.Spot is { } s
        ? string.Create(CultureInfo.InvariantCulture, $"{s.X:0.0}, {s.Y:0.0}")
        : string.Empty;

    /// <summary>A small crop of the zone map around the place, for step cards. Loads (and downloads) on first use.</summary>
    public BitmapSource? MiniMap
    {
        get
        {
            if (!_miniMapRequested && Row.Spot is { } spot)
            {
                _miniMapRequested = true;
                _ = LoadMiniMapAsync(spot);
            }
            return _miniMap;
        }
    }

    public bool HasMiniMap => MiniMap is not null;

    private async Task LoadMiniMapAsync(PageSpot spot)
    {
        var image = await _maps.GetAsync(spot.Map);
        if (image is null) return;
        var (crop, dotX, dotY) = MapImages.Crop(image, spot.X, spot.Y, MiniMapWidth, MiniMapHeight, MiniMapZoom);
        _miniMap = crop;
        DotLeft = dotX - DotSize / 2;
        DotTop = dotY - DotSize / 2;
        OnPropertyChanged(nameof(MiniMap));
        OnPropertyChanged(nameof(HasMiniMap));
        OnPropertyChanged(nameof(DotLeft));
        OnPropertyChanged(nameof(DotTop));
    }

    /// <summary>Where the place's dot goes on the small map.</summary>
    public double DotLeft { get; private set; }
    public double DotTop { get; private set; }
    public const double DotSize = 12;

    public const int MiniMapWidth = 168, MiniMapHeight = 112;

    /// <summary>How much of the zone the crop shows: 1/3 of its width.</summary>
    private const double MiniMapZoom = 3;
}

/// <summary>The zone map near the top of a page, with its named points.</summary>
public sealed class HeroMapVm : ObservableObject
{
    private BitmapSource? _image;

    public HeroMapVm(PageMap map, MapImages maps)
    {
        Map = map.Map;
        Markers = map.Markers.Select(m => new MarkerVm(m)).ToList();
        _ = LoadAsync(maps);
    }

    public int Map { get; }
    public IReadOnlyList<MarkerVm> Markers { get; }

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

public sealed class MarkerVm
{
    public MarkerVm(PageMarker marker)
    {
        Marker = marker;
        // The map is drawn 1000 x 667 (the wiki's pictures' shape); markers are placed in that space.
        Left = marker.X / 100 * HeroWidth;
        Top = marker.Y / 100 * HeroHeight;
    }

    public const double HeroWidth = 1000, HeroHeight = 667;

    public PageMarker Marker { get; }
    public string Label => Marker.Label;
    public bool Primary => Marker.Primary;
    public double Left { get; }
    public double Top { get; }
    public double X => Marker.X;
    public double Y => Marker.Y;
}
