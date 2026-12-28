using MattSite.Core;
using System.Text;
using System.Xml.Linq;
using static MattSite.Core.Html;

namespace Feed.Worker;

internal class Program
{
    private record FeedItem(DateTime When, string Url, string LinkText, string Source, string? ThumbUrl = null);

    private static readonly string IntroHtml = $"""
<!doctype html>
<html lang="en-GB">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  {PageHead("/", "Matt Durrant", "Photos from my phone, books I’ve read, favourite albums, records I’m hunting for and the occasional strongly held opinion about sequels.")}
  <link rel="stylesheet" href="home.css">
</head>
<body>
{SiteNavigation("Home")}
<main id="main">
<header>
  <div>
    <h1>Matt Durrant<span>.</span></h1>
    <p>I <a href="/fitness/">run around</a>, <a href="/books/">read bad books</a> and <a href="/photos/">take pictures on my phone</a>.</p>
    <p>I’m a member of <a href="/thesequelcommittee/">the Sequel Committee</a> and I’m buying <a href="/albums/">my favourite albums</a> <a href="/ebay/">on vinyl</a>.</p>
  </div>
""";

    static async Task<int> Main(string[] args)
    {
        try
        {
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase);
            Directory.CreateDirectory(outDir);
            if (args is ["--numbers"])
            {
                var folder = Environment.GetEnvironmentVariable("NUMBERS_DIR")
                    ?? throw new InvalidOperationException("Set NUMBERS_DIR to the worker snapshots directory.");
                var target = Directory.CreateDirectory(Path.Combine(outDir, "numbers"));
                await File.WriteAllTextAsync(Path.Combine(target.FullName, "index.html"), Numbers.Render(folder));
                return 0;
            }
            if (args is ["--sitemap"])
            {
                WriteSitemap(outDir);
                return 0;
            }

            var wantPhotos = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DROPBOX_REFRESH_TOKEN"));
            var wantBooks = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GOODREADS_RSS_URL"));
            var dropboxFolder = Environment.GetEnvironmentVariable("DROPBOX_PHOTOS_FOLDER") ?? "/Public/Photos";

            var items = new List<FeedItem>();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

            var log = await RunLog.LoadAsync(http);
            if (!log.Archived)
                foreach (var run in log.Runs.Take(10))
                    items.Add(new FeedItem(run.Date, $"/fitness/#day-{run.Date:yyyy-MM-dd}",
                        $"{run.Distance} in {run.Duration}", "run"));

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
                        var preview = await DropboxApi.SavePreviewAsync(http, access, p, outDir);
                        if (preview is null) continue;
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

            // The shelf widget supplies reading order but no completion dates.
            List<GoodreadsShelf.Book> books = [];
            if (wantBooks)
            {
                try
                {
                    var rss = Environment.GetEnvironmentVariable("GOODREADS_RSS_URL");
                    if (!string.IsNullOrWhiteSpace(rss))
                    {
                        books = (await GoodreadsShelf.FetchAsync(http, rss)).Books;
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
            await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), Render(feed, books));
            await File.WriteAllTextAsync(Path.Combine(outDir, "404.html"), $"""
                <!doctype html><html lang="en-GB"><head>
                <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                {PageHead("/404.html", "Page not found · Matt Durrant", "That page seems to have gone missing.")}
                <link rel="stylesheet" href="/home.css">
                </head><body>
                {SiteNavigation("")}
                <main id="main" class="lost">
                  <h1>404<span>.</span></h1>
                  <h2>I’ve clearly put this somewhere safe.</h2>
                  <p>Which means I can’t find it either.</p>
                  <p><a href="/">Back home</a> or <a href="/thesequelcommittee/?view=worst">see who made a worse decision</a>.</p>
                </main>
                {SiteFooter}
                </body></html>
                """);


            Console.WriteLine($"Feed: wrote {Path.Combine(outDir, "index.html")} ({feed.Count} items).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex);
            return 1;
        }
    }

    private static void WriteSitemap(string root)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var map = new XElement(ns + "urlset");
        foreach (var file in Directory.EnumerateFiles(root, "*.html", SearchOption.AllDirectories).Order())
        {
            var path = "/" + Path.GetRelativePath(root, file).Replace('\\', '/');
            if (path == "/404.html") continue;
            if (path.EndsWith("/index.html")) path = path[..^"index.html".Length];
            var url = Origin + path;
            if (!File.ReadAllText(file).Contains($"rel=\"canonical\" href=\"{url}\""))
                throw new InvalidDataException($"Missing or incorrect canonical URL for {path}");
            map.Add(new XElement(ns + "url", new XElement(ns + "loc", url)));
        }
        if (!map.HasElements) throw new InvalidDataException("Empty site");
        map.Save(Path.Combine(root, "sitemap.xml"));
        File.WriteAllText(Path.Combine(root, "robots.txt"), $"User-agent: *\nAllow: /\n\nSitemap: {Origin}/sitemap.xml\n");
        Console.WriteLine($"Sitemap: {map.Elements().Count()} URLs");
    }

    private static string Render(List<FeedItem> feed, List<GoodreadsShelf.Book> books)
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
        if (days.Count > 0 || books.Count > 0) html.AppendLine("<h2>Lately</h2>");
        if (books.Count > 0)
        {
            html.AppendLine("""<section><h3><a href="/books/">Books →</a></h3><div>""");
            foreach (var book in books.Take(3)) html.AppendLine($"<p>{book.ToHtml()}</p>");
            html.AppendLine("</div></section>");
        }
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
                html.AppendLine($"""
                    <p><small>Running</small> <a href="{E(item.Url)}">{item.LinkText}</a></p>
                    """);
            }
            html.AppendLine("</div></section>");
        }
        return html.AppendLine($"""
            <div id="contact">
              <h2>Say hello</h2>
              Contact me on <a href="https://wa.link/nsysbp">WhatsApp</a>.
              I largely ignore <a href="mailto:matt@mattdurrant.com">email</a> and <a href="https://www.facebook.com/mattdurrant">Facebook</a>.
            </div>
            </main>
            {SiteFooter}
            </body></html>
            """).ToString();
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
