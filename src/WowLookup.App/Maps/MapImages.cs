using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace WowLookup.App.Maps;

/// <summary>Zone map pictures, read once and shared by every page (step cards, page maps, the map panel).</summary>
public sealed class MapImages
{
    private readonly Dictionary<int, Task<BitmapSource?>> _loaded = new();

    public MapImages(MapLibrary library) => Library = library;

    public MapLibrary Library { get; }

    /// <summary>The picture for a map, downloading it the first time. Null when there's none or it can't be had.</summary>
    public Task<BitmapSource?> GetAsync(int map)
    {
        if (!_loaded.TryGetValue(map, out var task) || (task.IsCompleted && task.Result is null))
        {
            task = LoadAsync(map);
            _loaded[map] = task;
        }
        return task;
    }

    private async Task<BitmapSource?> LoadAsync(int map)
    {
        var path = Library.Saved(map) ?? await Library.GetAsync(map);
        return path is null ? null : Load(path);
    }

    public static BitmapSource? Load(string path)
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

    /// <summary>
    /// A piece of the map around a point (x, y in percent), <paramref name="zoom"/> times closer than the whole zone,
    /// shaped like <paramref name="width"/> x <paramref name="height"/>. The point stays in the middle unless that
    /// would go past the map's edge.
    /// </summary>
    public static (BitmapSource Image, double DotX, double DotY) Crop(BitmapSource image, double x, double y, int width, int height, double zoom)
    {
        var w = image.PixelWidth;
        var h = image.PixelHeight;
        var cropW = Math.Max(1, (int)(w / zoom));
        var cropH = Math.Max(1, (int)(cropW * (double)height / width));
        cropH = Math.Min(cropH, h);
        var px = x / 100 * w;
        var py = y / 100 * h;
        var left = (int)Math.Clamp(px - cropW / 2.0, 0, w - cropW);
        var top = (int)Math.Clamp(py - cropH / 2.0, 0, h - cropH);
        var crop = new CroppedBitmap(image, new Int32Rect(left, top, cropW, cropH));
        crop.Freeze();
        return (crop, (px - left) / cropW * width, (py - top) / cropH * height);
    }
}
