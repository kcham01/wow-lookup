using System.Windows.Media;
using System.Windows.Media.Imaging;
using WowLookup.App.Maps;
using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>One line in the search results list: the thing's game icon or portrait, its name in its colour, and what it is.</summary>
public sealed class ResultRow : ObservableObject, IHoverSource
{
    private readonly IconLibrary? _icons;
    private readonly PageServices? _services;
    private object? _hover;
    private bool _hoverRequested;
    private BitmapSource? _iconImage;
    private bool _iconRequested;

    public ResultRow(SearchResult result, IconLibrary? icons = null, PageServices? services = null)
        : this(result.Kind, result.Id, result.Name, result.Subtitle, result.Icon, (Tone)result.Tone, icons)
    {
        _services = services;
        IsTypoMatch = result.Match == MatchQuality.Fuzzy;
    }

    public ResultRow(EntityRecord record, IconLibrary? icons = null)
        : this(record.Kind, record.Id, record.Name, record.Subtitle, record.Icon, (Tone)record.Tone, icons)
    {
    }

    private ResultRow(EntityKind kind, int id, string name, string? subtitle, string? icon, Tone tone, IconLibrary? icons)
    {
        Kind = kind;
        Id = id;
        Name = name;
        Subtitle = subtitle ?? string.Empty;
        Group = kind.GroupLabel();
        GroupOrder = kind.SortOrder();
        Icon = icon;
        Tone = Enum.IsDefined(tone) ? tone : Tone.Default;
        _icons = icons;
    }

    public PageLink Link => new(Kind, Id);

    public EntityKind Kind { get; }
    public int Id { get; }
    public string Name { get; }
    public string Subtitle { get; }
    public bool HasSubtitle => Subtitle.Length > 0;
    public string Group { get; }
    public int GroupOrder { get; }

    /// <summary>True when the result only matched by allowing for a typo, so it can be marked "close match".</summary>
    public bool IsTypoMatch { get; }

    /// <summary>The game's icon ("inv_sword_04") or an NPC's portrait ("creature-display-384").</summary>
    public string? Icon { get; }
    public Tone Tone { get; }
    public bool HasIcon => Icon is not null;

    /// <summary>NPCs get a round portrait; everything else a square icon framed in its quality colour.</summary>
    public bool IsPortrait => Icon?.StartsWith("creature-display-", StringComparison.Ordinal) == true;
    public bool IsSquareIcon => HasIcon && !IsPortrait;

    public Brush NameBrush => Kind == EntityKind.Item ? ToneBrushes.For(Tone) : ToneBrushes.Text;
    public Brush IconFrame => ToneBrushes.Frame(Tone);
    public Brush IconFill => ToneBrushes.Soft(Tone);

    /// <summary>A glyph for kinds without an icon (zones, quests, objects).</summary>
    public string KindGlyph => Kind switch
    {
        EntityKind.Zone => "",
        EntityKind.Instance => "",
        EntityKind.Quest => "",
        EntityKind.Object => "",
        EntityKind.Npc => "",
        _ => "",
    };

    /// <summary>Hovering shows an item's or spell's tooltip, or a short card for a quest, creature or object.</summary>
    public bool HasHover => _services is not null && Hover.Has(Link);
    public bool IsItem => Kind == EntityKind.Item;

    public object? HoverContent
    {
        get
        {
            if (_hoverRequested || _services is null || !HasHover) return _hover;
            _hoverRequested = true;
            return _hover = Hover.For(Link, _services);
        }
    }

    /// <summary>The picture, loaded (and downloaded the first time) when the row is first drawn.</summary>
    public BitmapSource? IconImage
    {
        get
        {
            if (!_iconRequested && Icon is { } icon && _icons is not null)
            {
                _iconRequested = true;
                _ = LoadAsync(_icons, icon);
            }
            return _iconImage;
        }
    }

    public bool HasIconImage => _iconImage is not null;

    private async Task LoadAsync(IconLibrary icons, string icon)
    {
        _iconImage = await icons.GetAsync(icon);
        if (_iconImage is null) return;
        OnPropertyChanged(nameof(IconImage));
        OnPropertyChanged(nameof(HasIconImage));
    }
}
