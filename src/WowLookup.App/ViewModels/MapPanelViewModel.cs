using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using WowLookup.App.Maps;
using WowLookup.Core.Maps;
using WowLookup.Core.Pages;

namespace WowLookup.App.ViewModels;

/// <summary>
/// The map beside a page. It stays hidden until a place on the page is clicked, then shows that zone
/// with a numbered pin for every place on the page in the same zone.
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

    public MapPanelViewModel(MapImages images)
    {
        _images = images;
        CloseCommand = new RelayCommand(Close);
    }

    public RelayCommand CloseCommand { get; }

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

    public ObservableCollection<MapPin> Pins { get; } = new();

    /// <summary>Raised when a new map or pin is shown, so the window can reset its zoom.</summary>
    public event EventHandler? Shown;

    /// <summary>Show the zone of the clicked place, with every place on the page in that zone.</summary>
    public void Show(PageViewModel page, RowVm clicked)
    {
        if (clicked.Row.Spot is not { } spot) return;
        Show(page, spot.Map, clicked.Row.Spot.X, clicked.Row.Spot.Y, clicked.Text);
    }

    /// <summary>Show the page's own map (a zone's hubs, a dungeon's entrance) large.</summary>
    public void ShowPageMap(PageViewModel page)
    {
        if (page.HeroMap is not { } hero) return;
        var primary = hero.Markers.FirstOrDefault(m => m.Primary) ?? hero.Markers[0];
        Show(page, hero.Map, primary.X, primary.Y, primary.Label);
    }

    private async void Show(PageViewModel page, int map, double selectedX, double selectedY, string selectedLabel)
    {
        var request = ++_request;
        var zone = ZoneMaps.For(map);
        IsOpen = true;
        Title = zone?.Name ?? "Map";

        // Every place on the page in this zone: the page map's points, then its rows', numbered in page order.
        var places = new List<(double X, double Y, string Label, string Detail)>();
        if (page.HeroMap is { } hero && hero.Map == map)
            places.AddRange(hero.Markers.Select(m => (m.X, m.Y, m.Label, string.Empty)));
        foreach (var row in page.AllRows())
        {
            if (row.Row.Spot is { } s && s.Map == map) places.Add((s.X, s.Y, row.Text, row.Where));
        }

        Pins.Clear();
        var number = 0;
        foreach (var (x, y, label, detail) in places)
        {
            if (Pins.Any(p => Math.Abs(p.X - x) < 0.05 && Math.Abs(p.Y - y) < 0.05 && p.Label == label)) continue;
            var selected = Math.Abs(x - selectedX) < 0.05 && Math.Abs(y - selectedY) < 0.05 && label == selectedLabel;
            Pins.Add(new MapPin(++number, x, y, label, detail, selected));
        }
        PlacePins();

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
            PlacePins();
        }
        Shown?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        _request++;
        IsOpen = false;
        Pins.Clear();
    }

    /// <summary>Pins keep their size on screen whatever the zoom: they're drawn at 1 / zoom.</summary>
    public void SetPinScale(double scale)
    {
        _pinScale = scale;
        foreach (var pin in Pins) pin.Scale = scale;
    }

    private double _pinScale = 1;

    private void PlacePins()
    {
        foreach (var pin in Pins) pin.Scale = _pinScale;
        foreach (var pin in Pins) pin.Place(ImageWidth, ImageHeight);
    }

}

/// <summary>A numbered pin on the map, at in-game coordinates (percent of the picture).</summary>
public sealed class MapPin : ObservableObject
{
    /// <summary>A pin's size in picture pixels.</summary>
    public const double Size = 20;

    private double _left, _top, _scale = 1;

    public double Scale
    {
        get => _scale;
        set => SetProperty(ref _scale, value);
    }

    public MapPin(int number, double x, double y, string label, string detail, bool selected)
    {
        Number = number;
        X = x;
        Y = y;
        Label = label;
        Detail = detail;
        IsSelected = selected;
    }

    public int Number { get; }
    public double X { get; }
    public double Y { get; }
    public string Label { get; }
    public string Detail { get; }
    public bool IsSelected { get; }
    public string ToolTip => Detail.Length > 0 ? $"{Number}. {Label}  ({Detail})" : $"{Number}. {Label}";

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

    public void Place(double width, double height)
    {
        Left = X / 100 * width - Size / 2;
        Top = Y / 100 * height - Size / 2;
    }
}
