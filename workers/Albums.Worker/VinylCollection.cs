namespace Albums.Worker;

public static class VinylCollection
{
    // Prefer exact Spotify editions; fall back to artist/title for reissues.
    private static string Key(AlbumAggregate album)
    {
        static string Clean(string text) => new(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var artist = Clean(album.Artists.FirstOrDefault() ?? "");
        var title = Clean(VinylMatcher.BaseTitle(album.AlbumName));
        return artist.Length == 0 || title.Length == 0 ? $"id:{album.AlbumId}" : $"{artist}|{title}";
    }

    public static void Match(IReadOnlyList<AlbumAggregate> ranked, IEnumerable<AlbumAggregate>? purchased)
    {
        var shelf = purchased?.ToList();
        var ids = shelf?.Select(a => a.AlbumId).ToHashSet();
        var keys = shelf?.Select(Key).ToHashSet();
        for (int i = 0; i < ranked.Count; i++)
        {
            var album = ranked[i];
            album.OverallRank = i + 1;
            album.Owned = ids == null ? null : ids.Contains(album.AlbumId) || keys!.Contains(Key(album));
        }
        if (shelf == null) return;
        var exact = ranked.ToDictionary(a => a.AlbumId, a => a.OverallRank);
        var editions = ranked.GroupBy(Key).ToDictionary(g => g.Key, g => g.First().OverallRank);
        foreach (var record in shelf)
            record.OverallRank = exact.GetValueOrDefault(record.AlbumId) ?? editions.GetValueOrDefault(Key(record));
    }
}
