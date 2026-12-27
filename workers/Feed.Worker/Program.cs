using MattSite.Core;
using System.Text;
using static MattSite.Core.Html;

namespace Feed.Worker;

internal class Program
{
    private record FeedItem(DateTime When, string Url, string LinkText, string Source, string? ThumbUrl = null, string? StarsHtml = null);

    private const string IntroHtml = """
<!doctype html>
<html lang="en-GB">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>Matt Durrant</title>
  <link rel="stylesheet" href="home.css">
</head>
<body>
<nav aria-label="Main">
  <svg viewBox="0 0 80 50" width="72" aria-hidden="true">
    <path fill="#ce5329" d="M19 35a21 21 0 0 1 42 0Z"/>
    <g fill="none" stroke-linecap="round" stroke-width="3">
      <path stroke="#ce5329" d="M40 2v6M23 6l3 6M11 17l5 4M4 30l7 1M57 6l-3 6M69 17l-5 4M76 30l-7 1"/>
      <path stroke="#275747" d="M3 36h74M14 42h52M29 48h22"/>
    </g>
  </svg>
  <a href="/photos/">Photos</a><a href="/albums/">Albums</a>
  <a href="/books/">Books</a><a href="/fitness/">Running</a>
  <a href="/thesequelcommittee/">Films</a>
  <a class="contact" href="#contact">Say hello ↓</a>
</nav>
<main>
<header>
  <div>
    <h1>Matt Durrant<span>.</span></h1>
    <p>I <a href="/fitness/">run around</a>, <a href="/books/">read bad books</a> and <a href="/photos/">take pictures on my phone</a>.</p>
    <p>I’m a member of <a href="/thesequelcommittee/">the Sequel Committee</a> and I’m buying <a href="/albums/">my favourite albums</a> <a href="/ebay/">on vinyl</a>.</p>
  </div>
""";

    static async Task<int> Main()
    {
        try
        {
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase);
            Directory.CreateDirectory(outDir);

            var wantStrava = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STRAVA_REFRESH_TOKEN"));
            var wantPhotos = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DROPBOX_REFRESH_TOKEN"));
            var wantBooks = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GOODREADS_RSS_URL"));
            var dropboxFolder = Environment.GetEnvironmentVariable("DROPBOX_PHOTOS_FOLDER") ?? "/Public/Photos";

            var items = new List<FeedItem>();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

            // Running (Strava)
            if (wantStrava)
            {
                try
                {
                    var access = await StravaAccessToken(http);
                    var acts = await StravaApi.GetRecentActivitiesAsync(http, access, perPage: 30, page: 1);
                    foreach (var a in acts.Take(10))
                    {
                        var when = StravaApi.ToUk(a.StartDateLocal);
                        var url = StravaApi.ActivityUrl(a.Id);
                        var name = string.IsNullOrWhiteSpace(a.Name) ? (a.SportType ?? "Activity") : a.Name;
                        items.Add(new FeedItem(when, url, Html.E(name), "run"));
                    }
                }
                catch (Exception ex) { Console.WriteLine($"Running skipped: {ex.Message}"); }
            }

            // Photos (Dropbox)
            if (wantPhotos)
            {
                try
                {
                    var access = await DropboxAccessToken(http);
                    var photos = new List<DropboxApi.DbxFile>();
                    await foreach (var f in DropboxApi.ListImagesWithLinksAsync(http, access, dropboxFolder))
                        photos.Add(f);

                    foreach (var p in photos.OrderByDescending(x => x.ClientModified).Take(10))
                    {
                        var preview = await PhotoPreview(http, access, p, outDir, items.Count);
                        items.Add(new FeedItem(
                            When: p.ClientModified,
                            Url: p.LinkUrl,           // used for click-through on the image
                            LinkText: "",             // no text after the date
                            Source: "photo",
                            ThumbUrl: preview
                        ));
                    }
                }
                catch (Exception ex) { Console.WriteLine($"Photos skipped: {ex.Message}"); }
            }

            // Books (Goodreads)
            if (wantBooks)
            {
                try
                {
                    var rss = Environment.GetEnvironmentVariable("GOODREADS_RSS_URL");
                    if (!string.IsNullOrWhiteSpace(rss))
                    {
                        var books = await GoodreadsRss.FetchAsync(http, rss!);
                        foreach (var b in books
                                 .OrderByDescending(x => x.UserReadAt ?? x.PubDate ?? DateTime.MinValue)
                                 .Take(10))
                        {
                            var when = b.UserReadAt ?? b.PubDate ?? DateTime.MinValue;
                            var title = Html.E(b.Title);
                            var author = Html.E(b.Author);
                            var link = string.IsNullOrWhiteSpace(b.Link) ? "#" : b.Link!;
                            var label = string.IsNullOrWhiteSpace(author) ? title : $"{title} – {author}";
                            var stars = StarString(ParseRating(b.UserRating));

                            items.Add(new FeedItem(
                                When: when,
                                Url: link,
                                LinkText: label,       // no "Book:" prefix
                                Source: "book",
                                ThumbUrl: null,
                                StarsHtml: $@"<span class=""stars"">{stars}</span>"
                            ));
                        }
                    }
                }
                catch (Exception ex) { Console.WriteLine($"Books skipped: {ex.Message}"); }
            }

            // Keep the latest ten of each kind so a photo outing can't bury all other sources.
            var feed = items
                .Where(i => i.When > DateTime.MinValue)
                .OrderByDescending(i => i.When)
                .ToList();

            File.Copy(Path.Combine(AppContext.BaseDirectory, "home.css"), Path.Combine(outDir, "home.css"), true);
            await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), Render(feed));


            Console.WriteLine($"Feed: wrote {Path.Combine(outDir, "index.html")} ({feed.Count} items).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex);
            return 1;
        }
    }

    private static string Render(List<FeedItem> feed)
    {
        var html = new StringBuilder(IntroHtml);
        html.AppendLine($"<!-- FEED_BUILD {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z -->");
        var featured = feed.FirstOrDefault(f => f.Source == "photo");
        if (featured != null)
        {
            html.AppendLine($"""
                <a class="print" href="{E(featured.Url)}" target="_blank" rel="noopener">
                  <img src="{E(featured.ThumbUrl!)}" alt="Open featured photo" fetchpriority="high">
                  <span>{featured.When:dd MMM yyyy} ↗</span>
                </a>
                """);
        }
        html.AppendLine("</header>");
        var days = feed.Where(f => f != featured).GroupBy(f => f.When.Date).ToList();
        if (days.Count > 0) html.AppendLine("<h2>Lately</h2>");
        foreach (var day in days)
        {
            html.AppendLine($"""<section><h3><time datetime="{day.Key:yyyy-MM-dd}">{day.Key:d MMM yyyy}</time></h3><div>""");
            var photos = day.Where(f => f.Source == "photo").ToList();
            if (photos.Count > 0)
            {
                html.AppendLine("""<div class="gallery">""");
                int index = 0;
                foreach (var photo in photos)
                    html.AppendLine($"""
                        <a href="{E(photo.Url)}" target="_blank" rel="noopener">
                          <img loading="lazy" src="{E(photo.ThumbUrl!)}" alt="Open photo {++index} from {day.Key:d MMM yyyy}">
                        </a>
                        """);
                html.AppendLine("</div>");
            }
            foreach (var item in day.Where(f => f.Source != "photo"))
            {
                var category = item.Source == "book" ? "Books" : "Fitness";
                html.AppendLine($"""
                    <p><small>{category}</small> <a href="{E(item.Url)}" target="_blank" rel="noopener">{item.LinkText}</a> {item.StarsHtml}</p>
                    """);
            }
            html.AppendLine("</div></section>");
        }
        return html.AppendLine("""
            </main>
            <footer id="contact">
              <h2>Say hello</h2>
              Contact me on <a href="https://wa.link/nsysbp">WhatsApp</a>.
              I largely ignore <a href="mailto:matt@mattdurrant.com">email</a> and <a href="https://www.facebook.com/mattdurrant">Facebook</a>.
            </footer>
            </body></html>
            """).ToString();
    }

    // Camera originals can be tens of MB. Publish small JPEGs and keep links to the originals.
    private static async Task<string> PhotoPreview(HttpClient http, string access, DropboxApi.DbxFile photo, string dir, int index)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://content.dropboxapi.com/2/files/get_thumbnail_v2");
            request.Headers.Authorization = new("Bearer", access);
            request.Headers.Add("Dropbox-API-Arg",
                $$"""{"resource":{".tag":"path","path":{{System.Text.Json.JsonSerializer.Serialize(photo.Id)}}},"size":"w1024h768","format":"jpeg"}""");
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var name = $"snapshot-{photo.ClientModified.Ticks}-{index}.jpg";
            await File.WriteAllBytesAsync(Path.Combine(dir, name), await response.Content.ReadAsByteArrayAsync());
            return name;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Console.WriteLine($"Preview unavailable, using original: {ex.Message}");
            return photo.RawUrl;
        }
    }

    private static int ParseRating(string userRating)
        => int.TryParse(userRating, out var r) ? Math.Clamp(r, 0, 5) : 0;

    private static string StarString(int rating)
    {
        var sb = new StringBuilder(5);
        for (int i = 0; i < 5; i++) sb.Append(i < rating ? '★' : '☆');
        return sb.ToString();
    }

    private static async Task<string> StravaAccessToken(HttpClient http)
    {
        var id = EnvReq("STRAVA_CLIENT_ID");
        var sec = EnvReq("STRAVA_CLIENT_SECRET");
        var rt = EnvReq("STRAVA_REFRESH_TOKEN");
        return await StravaApi.GetAccessTokenAsync(http, id, sec, rt);
    }

    private static async Task<string> DropboxAccessToken(HttpClient http)
    {
        var id = EnvReq("DROPBOX_APP_KEY");
        var sec = EnvReq("DROPBOX_APP_SECRET");
        var rt = EnvReq("DROPBOX_REFRESH_TOKEN");
        return await DropboxApi.GetAccessTokenAsync(http, id, sec, rt);
    }

    private static string EnvReq(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(v)) throw new InvalidOperationException($"Missing environment variable: {name}");
        return v!;
    }
}
