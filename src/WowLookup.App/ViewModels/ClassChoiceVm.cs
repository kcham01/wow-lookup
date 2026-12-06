using System.Windows.Media.Imaging;
using WowLookup.App.Maps;

namespace WowLookup.App.ViewModels;

/// <summary>One choice in the class switch: the class's game icon and name ("All classes" has none).</summary>
public sealed class ClassChoiceVm : ObservableObject
{
    private readonly IconLibrary _icons;
    private BitmapSource? _image;
    private bool _requested;

    public ClassChoiceVm(int id, string name, string? icon, IconLibrary icons)
    {
        Id = id;
        Name = name;
        Icon = icon;
        _icons = icons;
    }

    public int Id { get; }
    public string Name { get; }
    public string? Icon { get; }
    public bool HasIcon => Icon is not null;

    public BitmapSource? IconImage
    {
        get
        {
            if (!_requested && Icon is { } icon)
            {
                _requested = true;
                _ = LoadAsync(icon);
            }
            return _image;
        }
    }

    private async Task LoadAsync(string icon)
    {
        _image = await _icons.GetAsync(icon);
        if (_image is not null) OnPropertyChanged(nameof(IconImage));
    }

    public override string ToString() => Name;
}
