using System.IO;
using System.Net.Http;
using WowLookup.Core.Maps;

namespace WowLookup.App.Maps;

/// <summary>
/// The zone map pictures. Each is downloaded once from Warcraft Wiki and kept in the "Maps" folder inside the
/// app's data folder, so after the first download the app works offline.
/// </summary>
public sealed class MapLibrary
{
    private static readonly HttpClient Http = CreateClient();
    private readonly SemaphoreSlim _downloads = new(4);
    private readonly Dictionary<string, Task<string?>> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public MapLibrary(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
    }

    public string Folder { get; }

    /// <summary>The picture's file if it's already saved, else null.</summary>
    public string? Saved(int map)
    {
        var zone = ZoneMaps.For(map);
        if (zone is null) return null;
        var path = PathFor(zone);
        return File.Exists(path) ? path : null;
    }

    public int SavedCount => ZoneMaps.All.Select(PathFor).Distinct().Count(File.Exists);

    public int TotalCount => ZoneMaps.All.Select(PathFor).Distinct().Count();

    /// <summary>The picture for a map, downloading it if needed. Null when there's no picture or it can't be downloaded.</summary>
    public Task<string?> GetAsync(int map)
    {
        var zone = ZoneMaps.For(map);
        if (zone is null) return Task.FromResult<string?>(null);
        var path = PathFor(zone);
        if (File.Exists(path)) return Task.FromResult<string?>(path);

        lock (_lock)
        {
            if (!_running.TryGetValue(path, out var task))
            {
                task = DownloadAsync(zone, path);
                _running[path] = task;
            }
            return task;
        }
    }

    /// <summary>Download every picture that isn't saved yet, a few at a time.</summary>
    public async Task<int> DownloadMissingAsync(IProgress<string>? progress = null)
    {
        var missing = ZoneMaps.All.GroupBy(PathFor).Where(g => !File.Exists(g.Key)).Select(g => g.First()).ToList();
        var done = 0;
        var saved = 0;
        await Task.WhenAll(missing.Select(async zone =>
        {
            if (await GetAsync(zone.Map) is not null) Interlocked.Increment(ref saved);
            progress?.Report($"Saving zone maps… {Interlocked.Increment(ref done)} of {missing.Count}");
        }));
        return saved;
    }

    private string PathFor(ZoneMaps.ZoneMap zone) => Path.Combine(Folder, Path.GetFileName(zone.Files[0]));

    private async Task<string?> DownloadAsync(ZoneMaps.ZoneMap zone, string path)
    {
        await _downloads.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var file in zone.Files)
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync(ZoneMaps.DownloadUrl + Uri.EscapeDataString(file)).ConfigureAwait(false);
                    if (!IsPicture(bytes)) continue;
                    var temp = path + ".part";
                    await File.WriteAllBytesAsync(temp, bytes).ConfigureAwait(false);
                    File.Move(temp, path, overwrite: true);
                    return path;
                }
                catch (HttpRequestException)
                {
                    // Not on the wiki under this name: try the next.
                }
                catch (TaskCanceledException)
                {
                    return null;
                }
            }
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            _downloads.Release();
            lock (_lock) _running.Remove(path);
        }
    }

    /// <summary>JPEG or PNG, not an error page.</summary>
    private static bool IsPicture(byte[] bytes) =>
        bytes.Length > 1000 &&
        ((bytes[0] == 0xFF && bytes[1] == 0xD8) || (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WowLookup/0.1 (personal WoW Forever lookup app)");
        return client;
    }
}
