using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media.Imaging;
using WowLookup.App.Maps;
using WowLookup.Core.Maps;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>
/// The big map beside a page. It opens when a place on the page is clicked and shows that zone with everything on
/// the page that's in it: quest givers, steps, hubs, and every spot the creatures for a step stand. Under the map is
/// the same list grouped (by hub, by step); hovering a line lights up its marks, its target button zooms to them,
/// and clicking opens it. Hovering a mark says who's there; clicking it opens them.
/// </summary>
public sealed class MapPanelViewModel : ObservableObject
{
    /// <summary>The size of the wiki's zone pictures; replaced by the real size once a picture loads.</summary>
    private const double DefaultWidth = 1002, DefaultHeight = 668;

    private readonly MapImages _images;
    private bool _isOpen;
    private string _title = string.Empty;
    private string _status = string.Empty;
    private BitmapSource? _image;
    private double _imageWidth = DefaultWidth, _imageHeight = DefaultHeight;
    private int _request;
    private double _pinScale = 1;

    /// <summary>How much the picture is shrunk to fit the panel; marks are drawn at its inverse, so they're the same size on screen.</summary>
    private double _fit = 0.5;

    public MapPanelViewModel(MapImages images)
    {
        _images = images;
        CloseCommand = new RelayCommand(Close);
        ToggleGroupCommand = new RelayCommand<MapGroup>(g => { if (g is not null) ToggleGroup(g); });
        FocusCommand = new RelayCommand<object>(o =>
        {
            switch (o)
            {
                case MapEntry entry: Focus(entry.AllPlaces); break;
                case MapGroup group: Focus(group.Places.ToList()); break;
            }
        });
    }

    public RelayCommand CloseCommand { get; }

    /// <summary>Show or hide a group's marks.</summary>
    public RelayCommand<MapGroup> ToggleGroupCommand { get; }

    /// <summary>Zoom to a line's (or a group's) marks.</summary>
    public RelayCommand<object> FocusCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    /// <summary>"Downloading the map…", or why there's no map.</summary>
    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public BitmapSource? Image
    {
        get => _image;
        private set
        {
            if (SetProperty(ref _image, value)) OnPropertyChanged(nameof(HasImage));
        }
    }

    public bool HasImage => Image is not null;

    public double ImageWidth
    {
        get => _imageWidth;
        private set => SetProperty(ref _imageWidth, value);
    }

    public double ImageHeight
    {
        get => _imageHeight;
        private set => SetProperty(ref _imageHeight, value);
    }

    public ObservableCollection<MapPlace> Places { get; } = new();
    public ObservableCollection<MapGroup> Groups { get; } = new();

    /// <summary>Raised when a new map is shown, so the window can reset its zoom.</summary>
    public event EventHandler? Shown;

    /// <summary>Raised to zoom the map to a box (in-game coordinates, 0-100).</summary>
    public event EventHandler<Rect>? FocusRequested;

    /// <summary>Show the zone of the clicked place, with every place on the page in that zone; zoom to the clicked one.</summary>
    public void Show(PageViewModel page, RowVm clicked)
    {
        var map = clicked.Row.Spot?.Map ?? clicked.Row.Spawns?.FirstOrDefault()?.Map;
        if (map is not int m) return;
        Show(page, m, entry => entry.Title == clicked.Text);
    }

    /// <summary>Show the page's own map (a zone's hubs, a dungeon's entrance, where a creature stands) large.</summary>
    public void ShowPageMap(PageViewModel page, string? group = null)
    {
        if (page.HeroMap is not { } hero) return;
        Show(page, hero.Map, null, group);
    }

    private async void Show(PageViewModel page, int map, Func<MapEntry, bool>? select, string? selectGroup = null)
    {
        var request = ++_request;
        var zone = ZoneMaps.For(map);
        IsOpen = true;
        Title = zone?.Name ?? "Map";

        var (groups, places) = MapContent.Build(page, map, compact: false);
        Groups.Clear();
        foreach (var g in groups) Groups.Add(g);
        OnPropertyChanged(nameof(HasLayers));
        CursorText = string.Empty;
        Places.Clear();
        foreach (var p in places)
        {
            p.Scale = _pinScale / _fit;
            p.Place(ImageWidth, ImageHeight);
            Places.Add(p);
        }

        if (zone is null)
        {
            Image = null;
            Status = "There's no map picture for this place yet (dungeons, caves and some small areas).";
            Shown?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_images.Library.Saved(map) is null)
        {
            Image = null;
            Status = "Downloading the map… (only the first time)";
        }
        var image = await _images.GetAsync(map);
        if (request != _request) return;
        Image = image;
        Status = image is null
            ? "The map couldn't be downloaded. Check the internet connection; it's saved for offline use once it downloads."
            : string.Empty;
        if (image is not null)
        {
            ImageWidth = image.PixelWidth;
            ImageHeight = image.PixelHeight;
            foreach (var p in Places) p.Place(ImageWidth, ImageHeight);
        }
        Shown?.Invoke(this, EventArgs.Empty);

        // Zoom to what was clicked, and light it up.
        var chosen = select is null ? null : groups.SelectMany(g => g.Entries).FirstOrDefault(e => select(e) && e.HasPlaces);
        if (chosen is not null)
        {
            Highlight(chosen);
            Focus(chosen.AllPlaces);
        }
        else if (selectGroup is not null && groups.FirstOrDefault(g => g.Title == selectGroup) is { } group)
        {
            Focus(group.Places.ToList());
        }
    }

    /// <summary>Switch a group's marks on or off; a mark stays while any group it's in is on.</summary>
    public void ToggleGroup(MapGroup group)
    {
        group.IsShown = !group.IsShown;
        var shown = Groups.Where(g => g.IsShown).SelectMany(g => g.AllPlaces).ToHashSet();
        foreach (var p in Places) p.IsHidden = !shown.Contains(p);
    }

    /// <summary>More than one group: the list offers to switch each one off.</summary>
    public bool HasLayers => Groups.Count > 1;

    private string _cursorText = string.Empty;

    /// <summary>The game's coordinates under the mouse ("56.6, 47.1"), as /way and the map addons write them.</summary>
    public string CursorText
    {
        get => _cursorText;
        set => SetProperty(ref _cursorText, value);
    }

    public void Close()
    {
        _request++;
        IsOpen = false;
        Places.Clear();
        Groups.Clear();
    }

    /// <summary>Light up a line's marks and dim the rest; null puts everything back.</summary>
    public void Highlight(MapEntry? entry)
    {
        var lit = entry?.AllPlaces.ToHashSet();
        foreach (var p in Places)
        {
            p.IsHighlighted = lit?.Contains(p) == true;
            p.IsDimmed = lit is not null && !p.IsHighlighted;
        }
        foreach (var e in Groups.SelectMany(g => g.Entries)) e.IsHighlighted = ReferenceEquals(e, entry) || entry?.Children.Contains(e) == true;
    }

    /// <summary>A mark is hovered: light up its lines in the list.</summary>
    public void HighlightPlace(MapPlace? place)
    {
        foreach (var e in Groups.SelectMany(g => g.Entries)) e.IsHighlighted = place?.Entries.Contains(e) == true;
    }

    private void Focus(IReadOnlyCollection<MapPlace> places)
    {
        if (places.Count == 0) return;
        FocusRequested?.Invoke(this, new Rect(new Point(places.Min(p => p.X), places.Min(p => p.Y)), new Point(places.Max(p => p.X), places.Max(p => p.Y))));
    }

    /// <summary>
    /// Marks keep their size on screen whatever the zoom and however much the picture is shrunk to fit: they're
    /// drawn at 1 / (zoom × fit).
    /// </summary>
    public void SetPinScale(double scale, double fit)
    {
        _pinScale = scale;
        if (fit > 0) _fit = fit;
        foreach (var p in Places) p.Scale = _pinScale / _fit;
    }
}
