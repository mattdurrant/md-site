using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Albums.Worker;

public static class DiscogsApi
{
    public record Wanted(string AlbumId, string Artist, string Title);
    public record Offer(string AlbumId, int ReleaseId, string Edition, int Copies, decimal Price, DateTimeOffset Checked);

    private record SearchResult(Release[]? Results);
    private record Release(int Id, string? Title, string[]? Format, string? Country, string? Year, string? Catno);
    private record Stats(int? NumForSale, Amount? LowestPrice, bool BlockedFromSale);
    private record Amount(string? Currency, decimal Value);
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static async Task RefreshAsync(string wishlist, string outputDir, string? token)
    {
        var destination = Path.Combine(outputDir, "ebay", "discogs.json");
        await File.WriteAllTextAsync(destination, "[]");
        if (string.IsNullOrWhiteSpace(token) || !File.Exists(wishlist))
        {
            Console.WriteLine("::warning::Discogs token or Spotify wishlist unavailable. Skipping edition prices.");
            return;
        }

        var albums = JsonSerializer.Deserialize<Wanted[]>(await File.ReadAllTextAsync(wishlist)) ?? [];
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri("https://api.discogs.com/"),
            Timeout = TimeSpan.FromSeconds(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MattDurrantVinyl/1.0 (+https://mattdurrant.com/ebay/)");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Discogs", $"token={token.Trim()}");
        var offers = new List<Offer>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(22));
        try
        {
            await CollectAsync(client, albums, offers, TimeSpan.FromMilliseconds(1100), deadline.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("::warning::Discogs refresh timed out. Publishing completed comparisons only.");
        }
        Console.WriteLine($"Discogs: {offers.Count} editions across {offers.Select(o => o.AlbumId).Distinct().Count()} of {albums.Length} wishlist albums.");
        await File.WriteAllTextAsync(destination, JsonSerializer.Serialize(offers, JsonSerializerOptions.Web));
    }

    public static async Task CollectAsync(HttpClient client, IEnumerable<Wanted> albums, List<Offer> offers,
        TimeSpan interval, CancellationToken cancellation)
    {
        // Keep below the authenticated 60 requests/minute, including retries.
        var next = DateTimeOffset.MinValue;
        async Task<T?> Get<T>(string path) where T : class
        {
            for (int attempt = 0; ; attempt++)
            {
                var wait = next - DateTimeOffset.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellation);
                next = DateTimeOffset.UtcNow + interval;
                using var response = await client.GetAsync(path, cancellation);
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt == 0)
                {
                    next = DateTimeOffset.UtcNow + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
                    continue;
                }
                response.EnsureSuccessStatusCode();
                return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(cancellation), ApiJson);
            }
        }

        int failures = 0;
        foreach (var album in albums)
        {
            if (string.IsNullOrWhiteSpace(album.Artist) || string.IsNullOrWhiteSpace(album.Title)) continue;
            try
            {
                var results = await Get<SearchResult>("database/search?type=release&format=Vinyl&sort=have&sort_order=desc&per_page=50"
                    + $"&artist={Uri.EscapeDataString(album.Artist)}&release_title={Uri.EscapeDataString(album.Title)}");
                // Country refers to the edition, never to the seller or delivery destination.
                var editions = (results?.Results ?? []).Where(r => Matches(album, r)).DistinctBy(r => r.Id)
                    .OrderByDescending(r => r.Country == "UK").Take(2);
                foreach (var record in editions)
                {
                    var checkedAt = DateTimeOffset.UtcNow;
                    var stats = await Get<Stats>($"marketplace/stats/{record.Id}?curr_abbr=GBP");
                    if (stats is not { BlockedFromSale: false, NumForSale: > 0, LowestPrice: { Currency: "GBP", Value: > 0 } }) continue;
                    var edition = string.Join(" · ", new[] { record.Country, record.Year, record.Catno }
                        .Where(s => !string.IsNullOrWhiteSpace(s) && s != "0"));
                    offers.Add(new(album.AlbumId, record.Id, edition, stats.NumForSale.Value, stats.LowestPrice.Value, checkedAt));
                }
                failures = 0;
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                Console.WriteLine($"::warning::Discogs HTTP {(int)ex.StatusCode!}. Stopping requests; check access and rate limits.");
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                Console.WriteLine($"::warning::Discogs request failed ({ex.GetType().Name}).");
                if (++failures >= 3) return;
            }
        }
    }

    private static bool Matches(Wanted album, Release release)
    {
        if (release.Id <= 0 || release.Title == null || release.Format == null) return false;
        var formats = release.Format.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!formats.Contains("Vinyl") || !formats.Overlaps(["LP", "Album"]) ||
            formats.Overlaps(["Single", "EP", "7\"", "Unofficial Release", "Compilation"])) return false;
        var parts = release.Title.Split(" - ", 2);
        if (parts.Length != 2) return false;
        static string Artist(string name) => Regex.Replace(
            VinylMatcher.Normalize(Regex.Replace(name, @"\s*\(\d+\)\s*$", "")), "^the ", "");
        return Artist(parts[0]) == Artist(album.Artist) &&
            VinylMatcher.Normalize(VinylMatcher.BaseTitle(parts[1])) == VinylMatcher.Normalize(album.Title);
    }
}
