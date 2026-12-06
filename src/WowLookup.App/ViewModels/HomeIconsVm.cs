using System.Windows.Media.Imaging;
using WowLookup.App.Maps;

namespace WowLookup.App.ViewModels;

/// <summary>
/// The game icons on the home page's cards: a map for zones, a key for dungeons, Onyxia's head for raids, two
/// swords for classes, the anvil for professions. They download the first time, like every other icon.
/// </summary>
public sealed class HomeIconsVm : ObservableObject
{
    public HomeIconsVm(IconLibrary icons)
    {
        _ = LoadAsync(icons, "inv_misc_map_01", i => Zones = i, nameof(Zones));
        _ = LoadAsync(icons, "inv_misc_key_03", i => Dungeons = i, nameof(Dungeons));
        _ = LoadAsync(icons, "inv_misc_head_dragon_01", i => Raids = i, nameof(Raids));
        _ = LoadAsync(icons, "ability_dualwield", i => Classes = i, nameof(Classes));
        _ = LoadAsync(icons, "trade_blacksmithing", i => Professions = i, nameof(Professions));
    }

    public BitmapSource? Zones { get; private set; }
    public BitmapSource? Dungeons { get; private set; }
    public BitmapSource? Raids { get; private set; }
    public BitmapSource? Classes { get; private set; }
    public BitmapSource? Professions { get; private set; }

    private async Task LoadAsync(IconLibrary icons, string name, Action<BitmapSource> set, string property)
    {
        if (await icons.GetAsync(name) is not { } image) return;
        set(image);
        OnPropertyChanged(property);
    }
}
