using System.Text.Json;

namespace MattSite.Core;

// Workers run in separate processes. Keep these build inputs outside the published site.
public static class NumberSnapshots
{
    public record Album(string Artist, int? Year, int Score);
    public record Music(Album[] Ranked, int? Owned, int VinylTarget, int[] TrackStars);
    public record Book(string Author, int Rating);
    public record Reading(Book[] Books, DateTime FetchedUtc, bool Stale);
    public record Gallery(DateTime[] Dates);

    public static void Save<T>(T data)
    {
        var folder = Environment.GetEnvironmentVariable("NUMBERS_DIR");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, typeof(T).Name + ".json"), JsonSerializer.Serialize(data));
    }

    public static T? Load<T>(string folder) where T : class
    {
        var path = Path.Combine(folder, typeof(T).Name + ".json");
        return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
    }
}
