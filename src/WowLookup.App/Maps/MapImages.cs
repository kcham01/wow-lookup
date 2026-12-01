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
    /// The smallest piece of the map, shaped like <paramref name="width"/> x <paramref name="height"/>, that shows
    /// every point (x, y in percent) with some room around them, but never more than <paramref name="maxZoom"/>
    /// times closer than the whole zone. Returns the picture and where a point lands on it.
    /// </summary>
    public static (BitmapSource Image, Func<double, double, Point> Place) CropAround(
        BitmapSource image, IReadOnlyList<Point> points, int width, int height, double maxZoom)
    {
        var w = image.PixelWidth;
        var h = image.PixelHeight;
        var x0 = points.Min(p => p.X) / 100 * w;
        var x1 = points.Max(p => p.X) / 100 * w;
        var y0 = points.Min(p => p.Y) / 100 * h;
        var y1 = points.Max(p => p.Y) / 100 * h;
        var aspect = (double)width / height;
        var cropW = Math.Max(Math.Max((x1 - x0) * 1.35, (y1 - y0) * 1.35 * aspect), w / maxZoom);
        cropW = Math.Min(cropW, w);
        var cropH = cropW / aspect;
        if (cropH > h)
        {
            cropH = h;
            cropW = cropH * aspect;
        }
        var left = Math.Clamp((x0 + x1) / 2 - cropW / 2, 0, w - cropW);
        var top = Math.Clamp((y0 + y1) / 2 - cropH / 2, 0, h - cropH);
        var crop = new CroppedBitmap(image, new Int32Rect((int)left, (int)top, Math.Max(1, (int)cropW), Math.Max(1, (int)cropH)));
        crop.Freeze();
        return (crop, (x, y) => new Point((x / 100 * w - (int)left) / (int)cropW * width, (y / 100 * h - (int)top) / (int)cropH * height));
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
