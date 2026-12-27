using HtmlAgilityPack;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MattSite.Core;

public static class GoodreadsShelf
{
    public sealed record Book(string Title, string Author, string Link, int Rating, string? Cover = null)
    {
        public string ToHtml()
        {
            var author = Author.Length == 0 ? "" : $" – {Html.E(Author)}";
            var stars = Rating == 0 ? "" :
                $""" <span class="stars" aria-label="{Rating} out of 5">{new string('★', Rating)}{new string('☆', 5 - Rating)}</span>""";
            return $"""<a href="{Html.E(Link)}" target="_blank" rel="noopener">{Html.E(Title)}</a>{author}{stars}""";
        }
    }
    public sealed record Snapshot(List<Book> Books, DateTime FetchedUtc, string? Run, bool Stale = false);

    // Goodreads retired RSS in October 2026. Read only the public account ID and
    // shelf from the configured URL; never send the old feed key to the widget.
    private static string WidgetUrl(string configuredUrl)
    {
        if (!Uri.TryCreate(WebUtility.HtmlDecode(configuredUrl.Trim()), UriKind.Absolute, out var url)
            || url.Host is not ("www.goodreads.com" or "goodreads.com"))
            throw new FormatException("Expected a Goodreads shelf URL in GOODREADS_RSS_URL.");
        var match = Regex.Match(url.AbsolutePath, @"^/review/list(?:_rss)?/([0-9]+)");
        if (!match.Success) throw new FormatException("Expected a Goodreads /review/list/ or /review/list_rss/ URL.");
        var shelf = System.Web.HttpUtility.ParseQueryString(url.Query)["shelf"];
        if (string.IsNullOrWhiteSpace(shelf) || shelf == "#ALL#") shelf = "read";
        var sort = shelf == "read" ? "date_read" : "date_added";
        return $"https://www.goodreads.com/review/custom_widget/{match.Groups[1].Value}" +
            $"?shelf={Uri.EscapeDataString(shelf)}&sort={sort}&order=d&num_books=100" +
            "&show_author=1&show_cover=1&show_rating=1&show_review=0&show_title=1";
    }

    public static async Task<Snapshot> FetchAsync(HttpClient http, string configuredUrl, CancellationToken ct = default)
    {
        var url = WidgetUrl(configuredUrl);
        var dir = Environment.GetEnvironmentVariable("GOODREADS_CACHE_DIR");
        var id = Environment.GetEnvironmentVariable("GITHUB_RUN_ID");
        var run = id is null ? null : $"{id}-{Environment.GetEnvironmentVariable("GITHUB_RUN_ATTEMPT")}";
        Snapshot? previous = null;
        string? path = null;
        if (!string.IsNullOrWhiteSpace(dir))
        {
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)));
            path = Path.Combine(dir, key + ".json");
            if (File.Exists(path))
            {
                try
                {
                    previous = JsonSerializer.Deserialize<Snapshot>(await File.ReadAllTextAsync(path, ct));
                    if (run != null && previous?.Run == run) return previous;
                }
                catch (JsonException) { Console.Error.WriteLine("Ignoring unreadable Goodreads cache."); }
            }
        }

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                // Widget IDs are cache keys at Goodreads. Refresh once per site build.
                var widgetId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{url}&cover_size=medium&widget_id={widgetId}");
                request.Headers.UserAgent.ParseAdd("MattDurrantSite/1.0 (+https://mattdurrant.com/books/)");
                using var response = await http.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                var script = await response.Content.ReadAsStringAsync(ct);
                var books = Parse(script);
                if (books.Count == 0) throw new InvalidDataException("No books in public widget.");
                var snapshot = new Snapshot(books, DateTime.UtcNow, run);
                if (path != null)
                {
                    Directory.CreateDirectory(dir!);
                    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(snapshot), ct);
                }
                return snapshot;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested &&
                ex is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
            {
                var status = (ex as HttpRequestException)?.StatusCode;
                Console.Error.WriteLine($"Goodreads widget attempt {attempt}: {status?.ToString() ?? ex.GetType().Name}");
                if (attempt == 3 || status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) break;
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
            }
        }
        Console.Error.WriteLine("::warning::Goodreads returned no usable books. Check the configured shelf and public visibility.");
        return previous is null ? new Snapshot([], default, null, true) : previous with { Stale = true };
    }

    private static List<Book> Parse(string script)
    {
        // Read the quoted HTML string as data. Never execute remote JavaScript.
        var literal = Regex.Match(script, @"widget_code\s*=\s*'((?:\\.|[^'\\])*)'",
            RegexOptions.NonBacktracking);
        if (!literal.Success) throw new InvalidDataException("Missing Goodreads widget markup.");
        var encoded = literal.Groups[1].Value.Replace("\\'", "'");
        var doc = new HtmlDocument();
        doc.LoadHtml(JsonSerializer.Deserialize<string>("\"" + encoded + "\"")!);
        var books = new List<Book>();
        foreach (var item in doc.DocumentNode.Descendants("div").Where(n => HasPrefix(n, "gr_custom_each_container_")))
        {
            HtmlNode? Field(string prefix) => item.Descendants("div").FirstOrDefault(n => HasPrefix(n, prefix));
            var title = Field("gr_custom_title_")?.Descendants("a").FirstOrDefault();
            var author = Field("gr_custom_author_")?.Descendants("a").FirstOrDefault();
            var cover = Field("gr_custom_book_container_")?.Descendants("img").FirstOrDefault();
            var image = WebUtility.HtmlDecode(cover?.GetAttributeValue("src", "") ?? "");
            var bookId = Regex.Match(image, @"/(\d+)\.(?:_|jpg|png)");
            var reviewId = Regex.Match(title?.GetAttributeValue("href", "") ?? "", @"/review/show/(\d+)");
            if (title == null || (!bookId.Success && !reviewId.Success)) continue;
            var link = bookId.Success ? $"https://www.goodreads.com/book/show/{bookId.Groups[1].Value}"
                : $"https://www.goodreads.com/review/show/{reviewId.Groups[1].Value}";
            var rating = Field("gr_custom_rating_")?.Descendants("img")
                .Count(n => n.GetAttributeValue("src", "").Contains("_star_active.")) ?? 0;
            var coverUrl = Uri.TryCreate(image, UriKind.Absolute, out var uri)
                && uri.Scheme == "https" && uri.Host.EndsWith(".gr-assets.com", StringComparison.Ordinal)
                ? image : null;
            books.Add(new Book(WebUtility.HtmlDecode(title.InnerText.Trim()),
                WebUtility.HtmlDecode(author?.InnerText.Trim() ?? ""), link, Math.Min(5, rating), coverUrl));
        }
        return books;
    }

    private static bool HasPrefix(HtmlNode node, string prefix) =>
        node.GetAttributeValue("class", "").StartsWith(prefix, StringComparison.Ordinal);
}
