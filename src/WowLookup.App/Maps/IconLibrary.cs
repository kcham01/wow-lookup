using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WowLookup.Core;

namespace WowLookup.App.Maps;

/// <summary>
/// The game's icons, by their file names ("inv_sword_39"). Each picture is downloaded once and kept in the "Icons"
/// folder inside the app's data folder, so after that it works offline. Pictures come from Wowhead's image server
/// (the same files the game uses, as 56 x 56 JPEGs), or Blizzard's when that fails.
/// For the few items and spells the game's tables give no icon, the app asks Wowhead's WoW Forever tooltips once
/// and remembers the answer.
/// </summary>
public sealed class IconLibrary
{
    private static readonly HttpClient Http = CreateClient();

    private static readonly string[] Sources =
    {
        "https://wow.zamimg.com/images/wow/icons/large/{0}.jpg",
        "https://render-classic-us.worldofwarcraft.com/icons/56/{0}.jpg",
    };

    /// <summary>
    /// NPC portraits ("creature-display-384"): Blizzard's renders of the model, Classic's first, then retail's,
    /// which can show a newer model for the same id.
    /// </summary>
    private static readonly string[] PortraitSources =
    {
        "https://render-classic-us.worldofwarcraft.com/npcs/zoom/{0}.jpg",
        "https://render-us.worldofwarcraft.com/npcs/zoom/{0}.jpg",
    };

    private const string LookupUrl = "https://nether.wowhead.com/forever/tooltip/{0}/{1}";

    private readonly SemaphoreSlim _downloads = new(6);
    private readonly ConcurrentDictionary<string, Task<BitmapSource?>> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<string?>> _lookups = new();
    private readonly Dictionary<string, string> _lookedUp = new();
    private readonly object _lock = new();
    private readonly string _lookupFile;

    public IconLibrary(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        _lookupFile = Path.Combine(folder, "lookups.tsv");
        try
        {
            if (File.Exists(_lookupFile))
                foreach (var line in File.ReadAllLines(_lookupFile))
                    if (line.Split('\t') is { Length: 2 } f) _lookedUp[f[0]] = f[1];
        }
        catch (IOException)
        {
        }
    }

    public string Folder { get; }

    /// <summary>The icon's picture, downloading it the first time. Null when it can't be had.</summary>
    public Task<BitmapSource?> GetAsync(string icon)
    {
        var name = icon.Trim().ToLowerInvariant();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return Task.FromResult<BitmapSource?>(null);
        var task = _images.GetOrAdd(name, LoadAsync);
        if (task.IsCompleted && task.Result is null)
        {
            // It failed before (offline?): try again next time it's asked for.
            _images.TryRemove(name, out _);
        }
        return task;
    }

    /// <summary>
    /// The icon of an item or spell the game's tables don't give one for, from Wowhead's WoW Forever tooltip
    /// (asked once; the answer is kept).
    /// </summary>
    public Task<string?> LookUpAsync(EntityKind kind, int id)
    {
        var type = kind switch
        {
            EntityKind.Item => "item",
            EntityKind.Spell => "spell",
            _ => null,
        };
        if (type is null) return Task.FromResult<string?>(null);
        var key = $"{type}:{id}";
        lock (_lock)
        {
            if (_lookedUp.TryGetValue(key, out var known)) return Task.FromResult<string?>(known.Length > 0 ? known : null);
        }
        return _lookups.GetOrAdd(key, _ => AskWowheadAsync(type, id, key));
    }

    private async Task<string?> AskWowheadAsync(string type, int id, string key)
    {
        try
        {
            var json = await Http.GetStringAsync(string.Format(LookupUrl, type, id)).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var icon = doc.RootElement.TryGetProperty("icon", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim().ToLowerInvariant() ?? string.Empty
                : string.Empty;
            Remember(key, icon);
            return icon.Length > 0 ? icon : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Offline or not on Wowhead: ask again another time.
            _lookups.TryRemove(key, out _);
            return null;
        }
    }

    private void Remember(string key, string icon)
    {
        lock (_lock)
        {
            _lookedUp[key] = icon;
            try { File.AppendAllText(_lookupFile, $"{key}\t{icon}{Environment.NewLine}"); }
            catch (IOException) { }
        }
    }

    private async Task<BitmapSource?> LoadAsync(string name)
    {
        var path = Path.Combine(Folder, name + ".jpg");
        if (!File.Exists(path) && !await DownloadAsync(name, path).ConfigureAwait(false)) return null;
        return Load(path);
    }

    private async Task<bool> DownloadAsync(string name, string path)
    {
        await _downloads.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var source in name.StartsWith("creature-display-", StringComparison.Ordinal) ? PortraitSources : Sources)
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync(string.Format(source, Uri.EscapeDataString(name))).ConfigureAwait(false);
                    if (bytes.Length < 200 || bytes[0] != 0xFF || bytes[1] != 0xD8) continue;   // a JPEG, not an error page
                    var temp = path + ".part";
                    await File.WriteAllBytesAsync(temp, bytes).ConfigureAwait(false);
                    File.Move(temp, path, overwrite: true);
                    return true;
                }
                catch (HttpRequestException)
                {
                }
                catch (TaskCanceledException)
                {
                }
            }
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            _downloads.Release();
        }
    }

    private static BitmapSource? Load(string path)
    {
        try
        {
            var portrait = Path.GetFileName(path).StartsWith("creature-display-", StringComparison.Ordinal);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            // Portraits are big renders; they're only ever shown small.
            if (portrait) image.DecodePixelWidth = 256;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return portrait ? FramePortrait(image) : image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            try { File.Delete(path); } catch (IOException) { }
            return null;
        }
    }

    /// <summary>
    /// A creature render is the whole model, small, in the middle of a plain backdrop. Shown in a 40px square that
    /// leaves a speck, so the portrait is cut to the creature: the box of pixels that differ from the backdrop (read
    /// from the corners), squared. A tall creature (a person) is cut from the top, so the square shows the head and
    /// shoulders the way the game's unit frames do; a wide one (a wolf) keeps the whole body.
    /// </summary>
    internal static BitmapSource FramePortrait(BitmapSource image)
    {
        try
        {
            var src = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
            if (w < 16 || h < 16) return image;
            var px = new byte[stride * h];
            src.CopyPixels(px, stride, 0);
            int Bg(int x, int y, int c) => px[y * stride + x * 4 + c];
            var corners = new[] { (1, 1), (w - 2, 1), (1, h - 2), (w - 2, h - 2) };
            var bg = new int[3];
            for (var c = 0; c < 3; c++) bg[c] = (int)corners.Average(p => Bg(p.Item1, p.Item2, c));
            int left = w, right = -1, top = h, bottom = -1;
            for (var y = 0; y < h; y++)
            {
                var row = y * stride;
                for (var x = 0; x < w; x++)
                {
                    var i = row + x * 4;
                    var d = Math.Abs(px[i] - bg[0]) + Math.Abs(px[i + 1] - bg[1]) + Math.Abs(px[i + 2] - bg[2]);
                    if (d < 40) continue;
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < top) top = y;
                    if (y > bottom) bottom = y;
                }
            }
            if (right < 0) return image;
            int bw = right - left + 1, bh = bottom - top + 1;
            if (bw * bh > w * h * 0.8) return image;   // already fills the picture
            var tall = bh > bw * 1.3;
            var side = (int)Math.Ceiling(Math.Max(bw, tall ? bw * 1.15 : bh) * 1.12);
            side = Math.Min(Math.Max(side, 24), Math.Min(w, h));
            var cx = left + bw / 2;
            var sx = Math.Clamp(cx - side / 2, 0, w - side);
            var sy = tall ? Math.Clamp(top - side / 16, 0, h - side) : Math.Clamp(top + bh / 2 - side / 2, 0, h - side);
            var crop = new CroppedBitmap(image, new System.Windows.Int32Rect(sx, sy, side, side));
            crop.Freeze();
            return crop;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return image;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WowLookup/0.1 (personal WoW Forever lookup app)");
        return client;
    }
}
