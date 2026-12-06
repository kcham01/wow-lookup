using System.Globalization;
using System.Windows.Media;
using WowLookup.Core;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>How a place is drawn: a round pin with a number or "!", a small spawn dot, or a named hub.</summary>
public enum PlaceKind
{
    Pin,
    Dot,
    Hub,
}

/// <summary>
/// One mark on a map: a quest giver, a step, a hub, or one spot a creature stands. Hover shows who's there, a click
/// opens them; it lights up when its line in the list is hovered.
/// </summary>
public sealed class MapPlace : ObservableObject
{
    private double _left, _top, _scale = 1;
    private bool _isHighlighted, _isDimmed;

    public MapPlace(double x, double y, PlaceKind kind, string glyph, Brush fill)
    {
        X = x;
        Y = y;
        Kind = kind;
        Glyph = glyph;
        Fill = fill;
    }

    public double X { get; }
    public double Y { get; }
    public PlaceKind Kind { get; }
    public bool IsPin => Kind == PlaceKind.Pin;
    public bool IsDot => Kind == PlaceKind.Dot;
    public bool IsHub => Kind == PlaceKind.Hub;

    /// <summary>"1", "!" or empty.</summary>
    public string Glyph { get; }
    public Brush Fill { get; }

    /// <summary>A hub's name, written beside it.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>The lines of the list this place belongs to (several when quest givers stand together).</summary>
    public List<MapEntry> Entries { get; } = new();

    /// <summary>Who or what is here, for the hover text.</summary>
    public string ToolTipText
    {
        get
        {
            var lines = Entries.Select(e => e.Hover).Distinct().ToList();
            var shown = lines.Take(14).ToList();
            if (lines.Count > shown.Count) shown.Add($"and {lines.Count - shown.Count} more");
            return string.Join("\n", shown);
        }
    }

    /// <summary>The pages a click can open.</summary>
    public IReadOnlyList<MapEntry> Openable => Entries.Where(e => e.Link is not null).GroupBy(e => e.Link).Select(g => g.First()).ToList();

    public double Left
    {
        get => _left;
        private set => SetProperty(ref _left, value);
    }

    public double Top
    {
        get => _top;
        private set => SetProperty(ref _top, value);
    }

    /// <summary>Drawn at 1 / zoom, so places keep their size on screen.</summary>
    public double Scale
    {
        get => _scale;
        set => SetProperty(ref _scale, value);
    }

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set => SetProperty(ref _isHighlighted, value);
    }

    /// <summary>Something else is highlighted, so this one steps back.</summary>
    public bool IsDimmed
    {
        get => _isDimmed;
        set => SetProperty(ref _isDimmed, value);
    }

    private bool _isHidden;

    /// <summary>Hidden because every group it's in was switched off in the list.</summary>
    public bool IsHidden
    {
        get => _isHidden;
        set => SetProperty(ref _isHidden, value);
    }

    /// <summary>Where it goes on a picture this size (its centre; the templates centre themselves on it).</summary>
    public void Place(double width, double height)
    {
        Left = X / 100 * width;
        Top = Y / 100 * height;
    }
}

/// <summary>One line of the map's list: a step, a quest, a creature to kill or that drops an item, a hub.</summary>
public sealed class MapEntry : ObservableObject
{
    private bool _isHighlighted;

    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public bool HasDetail => Detail.Length > 0;
    public PageLink? Link { get; init; }
    public bool IsLink => Link is not null;

    /// <summary>"1", "!" or empty; drawn in a circle the colour of <see cref="Swatch"/>.</summary>
    public string Glyph { get; init; } = string.Empty;
    public bool HasGlyph => Glyph.Length > 0;

    /// <summary>The colour of this line's dots or pin.</summary>
    public Brush Swatch { get; init; } = MapColors.Pin;

    /// <summary>A line under another (the creatures that drop a step's item).</summary>
    public bool IsChild { get; init; }

    /// <summary>The text shown when its place is hovered.</summary>
    public string Hover { get; init; } = string.Empty;

    public List<MapPlace> Places { get; } = new();

    /// <summary>The lines under this one (a step's droppers).</summary>
    public List<MapEntry> Children { get; } = new();

    /// <summary>Its own marks and its children's: what zooming to it, or hovering it, shows.</summary>
    public IReadOnlyList<MapPlace> AllPlaces => Places.Concat(Children.SelectMany(c => c.Places)).Distinct().ToList();

    public bool HasPlaces => Places.Count > 0 || Children.Any(c => c.Places.Count > 0);

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set => SetProperty(ref _isHighlighted, value);
    }
}

/// <summary>A heading in the map's list (a hub, "What to do"), with its lines.</summary>
public sealed class MapGroup : ObservableObject
{
    private bool _isShown = true;

    /// <summary>Its marks are drawn (each group is a layer that can be switched off).</summary>
    public bool IsShown
    {
        get => _isShown;
        set => SetProperty(ref _isShown, value);
    }

    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public bool HasDetail => Detail.Length > 0;
    public List<MapEntry> Entries { get; } = new();

    /// <summary>Every place of its lines, for zooming to the whole group.</summary>
    public IEnumerable<MapPlace> Places => Entries.SelectMany(e => e.Places).Distinct();

    /// <summary>Every place of its lines and their children, for showing or hiding the group.</summary>
    public IEnumerable<MapPlace> AllPlaces => Entries.SelectMany(e => e.AllPlaces).Distinct();
}

public static class MapColors
{
    private static SolidColorBrush Make(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    public static readonly Brush Pin = Make(0xFFE6E8EC);
    public static readonly Brush Quest = Make(0xFFFFD100);
    public static readonly Brush Accent = Make(0xFFF0B04A);

    /// <summary>Colours for the creatures on one map, told apart at a glance: red, blue, green, violet, teal, pink.</summary>
    public static readonly Brush[] Spawns =
    {
        Make(0xFFFF6B5B), Make(0xFF4DA3FF), Make(0xFF4ADE80), Make(0xFFC084FC), Make(0xFF2DD4BF), Make(0xFFF472B6), Make(0xFFFACC15),
    };
}

/// <summary>Turns a page into the marks for one zone map and the list that goes with them.</summary>
public static class MapContent
{
    /// <summary>Places closer than this (map units) are one mark.</summary>
    private const double Same = 0.35;

    /// <param name="compact">
    /// For the small map on the page: a zone's quests are shown by their hubs (hover a hub for its quests) rather
    /// than a pin each; quests away from the hubs still get a pin.
    /// </param>
    public static (List<MapGroup> Groups, List<MapPlace> Places) Build(PageViewModel page, int map, bool compact)
    {
        var places = new List<MapPlace>();
        var groups = new List<MapGroup>();
        var colour = 0;
        var seenSpawns = new HashSet<(string, int, int)>();

        MapPlace Pin(double x, double y, string glyph, Brush fill, MapEntry entry)
        {
            var near = places.FirstOrDefault(p => p.Kind == PlaceKind.Pin && Math.Abs(p.X - x) < Same && Math.Abs(p.Y - y) < Same);
            var place = near ?? new MapPlace(x, y, PlaceKind.Pin, glyph, fill);
            if (near is null) places.Add(place);
            place.Entries.Add(entry);
            entry.Places.Add(place);
            return place;
        }

        void Dots(PageSpawns spawns, MapEntry entry)
        {
            for (var i = 0; i + 1 < spawns.Points.Count; i += 2)
            {
                var dot = new MapPlace(spawns.Points[i], spawns.Points[i + 1], PlaceKind.Dot, string.Empty, entry.Swatch);
                dot.Entries.Add(entry);
                entry.Places.Add(dot);
                places.Add(dot);
            }
        }

        // A line for each creature or object whose spawns are on this map (once each, however many lines show them).
        void AddSpawns(MapGroup group, IEnumerable<PageSpawns>? list, MapEntry? parent)
        {
            var child = parent is not null;
            foreach (var spawns in list ?? Enumerable.Empty<PageSpawns>())
            {
                if (spawns.Map != map || !seenSpawns.Add((spawns.Label, spawns.Map, spawns.Points.Count))) continue;
                var count = spawns.Points.Count / 2;
                var countText = count == 1 ? "1 spawn" : $"{count:N0} spawns";
                var detail = spawns.Detail is { Length: > 0 } d && !d.EndsWith("spawns", StringComparison.Ordinal) ? $"{d} · {countText}" : countText;
                var entry = new MapEntry
                {
                    Title = spawns.Label,
                    Detail = detail,
                    Link = spawns.Link,
                    Swatch = MapColors.Spawns[colour++ % MapColors.Spawns.Length],
                    IsChild = child,
                    Hover = spawns.Detail is { Length: > 0 } dd ? $"{spawns.Label} ({dd})" : spawns.Label,
                };
                Dots(spawns, entry);
                group.Entries.Add(entry);
                parent?.Children.Add(entry);
            }
        }

        // The page's own map: a zone's hubs, a dungeon's entrance, where a creature stands.
        var hubTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (page.HeroMap is { } hero && hero.Map == map)
        {
            var group = new MapGroup { Title = page.Page.Kind == EntityKind.Zone ? "Quest hubs" : page.Title };
            // A creature's own map: its spawns say where it is; the marker for its busiest spot would only repeat it.
            foreach (var marker in hero.Spawns is { Count: > 0 } ? Enumerable.Empty<PageMarker>() : hero.Markers)
            {
                var isHub = page.Page.Kind == EntityKind.Zone;
                var quests = isHub ? page.AllSections().FirstOrDefault(s => s.Title == marker.Label)?.VisibleCount ?? 0 : 0;
                var entry = new MapEntry
                {
                    Title = marker.Label,
                    Detail = quests > 0 ? (quests == 1 ? "1 quest" : $"{quests} quests") : string.Empty,
                    Swatch = marker.Primary ? MapColors.Accent : MapColors.Pin,
                    Hover = isHub && quests > 0 ? $"{marker.Label}: {(quests == 1 ? "1 quest" : $"{quests} quests")}" : marker.Label,
                    Link = isHub ? null : page.Link,
                };
                if (isHub)
                {
                    hubTitles.Add(marker.Label);
                    var hub = new MapPlace(marker.X, marker.Y, PlaceKind.Hub, string.Empty, marker.Primary ? MapColors.Accent : MapColors.Pin) { Label = marker.Label };
                    hub.Entries.Add(entry);
                    entry.Places.Add(hub);
                    places.Add(hub);
                }
                else
                {
                    Pin(marker.X, marker.Y, string.Empty, marker.Primary ? MapColors.Accent : MapColors.Pin, entry);
                }
                group.Entries.Add(entry);
            }
            AddSpawns(group, hero.Spawns, null);
            if (group.Entries.Count > 0) groups.Add(group);
        }

        foreach (var section in page.AllSections())
        {
            if (section.Kind == SectionKind.Chips) continue;
            var title = section.Kind == SectionKind.Steps ? "What to do" : section.Title;
            var group = groups.FirstOrDefault(g => g.Title == title) ?? new MapGroup { Title = title, Detail = section.AsideText };
            var inHub = page.Page.Kind == EntityKind.Zone && hubTitles.Contains(section.Title);
            foreach (var row in section.FilteredRows)
            {
                var spot = row.Row.Spot is { } s && s.Map == map ? s : null;
                var spawnsHere = row.Row.Spawns?.Where(sp => sp.Map == map).ToList() ?? new List<PageSpawns>();
                if (spot is null && spawnsHere.Count == 0) continue;

                // A hub in the side column is the hub on the map.
                if (spot is not null && places.Any(p => p.Kind == PlaceKind.Hub && p.Label == row.Text && Math.Abs(p.X - spot.X) < Same)) continue;

                var isQuest = row.Link?.Kind == EntityKind.Quest;
                var glyph = row.Row.Number?.ToString(CultureInfo.InvariantCulture) ?? (isQuest ? "!" : string.Empty);
                var detail = isQuest
                    ? string.Join(" · ", new[] { row.Row.Level > 0 ? $"Level {row.Row.Level}" : null, row.Row.SpotLabel }.Where(t => !string.IsNullOrEmpty(t)))
                    : row.HasLead ? row.Lead : spot is not null && spawnsHere.Count == 0 ? row.Where : string.Empty;
                var entry = new MapEntry
                {
                    Title = row.Text,
                    Detail = detail,
                    Link = row.Link,
                    Glyph = glyph,
                    Swatch = isQuest ? MapColors.Quest : row.Row.Number is not null ? MapColors.Accent : MapColors.Pin,
                    Hover = isQuest
                        ? $"{(row.Row.SpotLabel is { } who ? who + ": " : string.Empty)}{row.Text}{(row.Row.Level > 0 ? $" ({row.Row.Level})" : string.Empty)}"
                        : row.HasLead ? $"{row.Lead} {row.Text}" : row.Text,
                };
                group.Entries.Add(entry);

                // A pin: always for a step; for anything else unless its spawns are drawn instead, and on the page's
                // small map a zone's quests are shown by their hub.
                var pinned = spot is not null && (row.Row.Number is not null || spawnsHere.Count == 0) && !(compact && inHub);
                if (pinned) Pin(spot!.X, spot.Y, glyph, entry.Swatch, entry);
                AddSpawns(group, spawnsHere, entry);
                // A line with nothing of its own on this map (its spawns are already shown above) isn't listed.
                if (!entry.HasPlaces && !(compact && inHub)) group.Entries.Remove(entry);
            }
            if (group.Entries.Count > 0 && !groups.Contains(group)) groups.Add(group);
        }

        // Dots under pins, hubs on top.
        places.Sort((a, b) => Order(a.Kind).CompareTo(Order(b.Kind)));
        return (groups, places);
    }

    private static int Order(PlaceKind kind) => kind switch { PlaceKind.Dot => 0, PlaceKind.Pin => 1, _ => 2 };
}
