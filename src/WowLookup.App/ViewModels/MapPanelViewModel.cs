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

    private readonly MapLibrary _library;
    private bool _isOpen;
    private string _title = string.Empty;
    private string _status = string.Empty;
    private BitmapImage? _image;
    private double _imageWidth = DefaultWidth, _imageHeight = DefaultHeight;
    private int _request;

    public MapPanelViewModel(MapLibrary library)
    {
        _library = library;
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

    public BitmapImage? Image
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
    public async void Show(PageViewModel page, PageRowLine clicked)
    {
        if (clicked.Row.Spot is not { } spot) return;
        var request = ++_request;
        var zone = ZoneMaps.For(spot.Map);
        IsOpen = true;
        Title = zone?.Name ?? "Map";

        Pins.Clear();
        var number = 0;
        foreach (var line in page.Lines.OfType<PageRowLine>())
        {
            if (line.Row.Spot is not { } s || s.Map != spot.Map) continue;
            if (Pins.Any(p => Math.Abs(p.X - s.X) < 0.05 && Math.Abs(p.Y - s.Y) < 0.05 && p.Label == line.Text)) continue;
            Pins.Add(new MapPin(++number, s.X, s.Y, line.Text, line.Detail, ReferenceEquals(line, clicked)));
        }
        PlacePins();

        if (zone is null)
        {
            Image = null;
            Status = "There's no map picture for this place yet (dungeons, caves and some small areas).";
            Shown?.Invoke(this, EventArgs.Empty);
            return;
        }

        var path = _library.Saved(spot.Map);
        if (path is null)
        {
            Image = null;
            Status = "Downloading the map… (only the first time)";
            path = await _library.GetAsync(spot.Map);
            if (request != _request) return;
        }

        if (path is null)
        {
            Status = "The map couldn't be downloaded. Check the internet connection; it's saved for offline use once it downloads.";
            Shown?.Invoke(this, EventArgs.Empty);
            return;
        }

        Image = Load(path);
        Status = Image is null ? "The saved map picture couldn't be read." : string.Empty;
        if (Image is not null)
        {
            ImageWidth = Image.PixelWidth;
            ImageHeight = Image.PixelHeight;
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

    private void PlacePins()
    {
        foreach (var pin in Pins) pin.Place(ImageWidth, ImageHeight);
    }

    private static BitmapImage? Load(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;   // read now, so the file isn't kept open
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            try { File.Delete(path); } catch (IOException) { }   // a broken file: download it again next time
            return null;
        }
    }
}

/// <summary>A numbered pin on the map, at in-game coordinates (percent of the picture).</summary>
public sealed class MapPin : ObservableObject
{
    /// <summary>A pin's size in picture pixels.</summary>
    public const double Size = 20;

    private double _left, _top;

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
