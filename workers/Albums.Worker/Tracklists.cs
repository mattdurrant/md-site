using System.Text.Json;

namespace Albums.Worker;

public sealed class CacheEntry
{
    public DateTime FetchedUtc { get; set; }
    public DateTime? RetryAfterUtc { get; set; }
    public List<AlbumTrackView> Tracks { get; set; } = [];
}

public static class Tracklists
{
    public static List<string> Queue(IEnumerable<AlbumAggregate> ranked, Dictionary<string, CacheEntry> cache,
        DateTime staleBefore, int limit)
    {
        // Remember pending albums so new ratings jump ahead of the existing backlog.
        var fresh = new List<string>();
        var pending = new List<string>();
        var stale = new List<string>();
        foreach (var album in ranked)
        {
            var id = album.AlbumId;
            if (cache.TryAdd(id, new CacheEntry())) fresh.Add(id);
            else if (cache[id].RetryAfterUtc > DateTime.UtcNow) continue;
            else if (cache[id].Tracks.Count == 0) pending.Add(id);
            else if (cache[id].FetchedUtc < staleBefore) stale.Add(id);
        }
        // Reserve up to one fifth for the oldest tracklists while filling gaps.
        var reserve = Math.Min(stale.Count, limit / 5);
        return fresh.Concat(pending).Take(limit - reserve)
            .Concat(stale.OrderBy(id => cache[id].FetchedUtc)).Take(limit).ToList();
    }

    public static async Task WriteIndexAsync(string dir, IReadOnlyList<AlbumAggregate> albums)
    {
        var tracks = Path.Combine(dir, "tracks");
        Directory.CreateDirectory(tracks);
        const int batch = 50;
        var index = albums.Select((a, i) => new
        {
            id = a.AlbumId, title = a.AlbumName, artists = a.Artists, year = a.ReleaseYear,
            rank = i + 1, score = (int)Math.Round(a.Percent, MidpointRounding.AwayFromZero),
            image = a.ImageUrl, owned = a.Owned, count = a.Tracks.Count, file = i / batch
        });
        await File.WriteAllTextAsync(Path.Combine(dir, "catalogue.json"), JsonSerializer.Serialize(index));
        int file = 0;
        foreach (var group in albums.Chunk(batch))
        {
            var data = group.Where(a => a.Tracks.Count > 0).ToDictionary(a => a.AlbumId, a => a.Tracks);
            await File.WriteAllTextAsync(Path.Combine(tracks, $"{file++}.json"), JsonSerializer.Serialize(data, JsonSerializerOptions.Web));
        }
    }
}
