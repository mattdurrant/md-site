using MattSite.Core;
using System.Text;

namespace Photos.Worker;

internal class Program
{
    static async Task<int> Main()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };

            var appKey = Env("DROPBOX_APP_KEY");
            var appSecret = Env("DROPBOX_APP_SECRET");
            var refreshTok = Env("DROPBOX_REFRESH_TOKEN");
            var folderPath = Environment.GetEnvironmentVariable("DROPBOX_PHOTOS_FOLDER")
                             ?? Environment.GetEnvironmentVariable("DROPBOX_FOLDER")
                             ?? "/Public/Photos";
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase, "photos");
            Directory.CreateDirectory(outDir);

            Console.WriteLine($"Photos: listing {folderPath} from Dropbox…");
            var access = await DropboxApi.GetAccessTokenAsync(http, appKey, appSecret, refreshTok);

            var files = new List<DropboxApi.DbxFile>();
            await foreach (var f in DropboxApi.ListImagesWithLinksAsync(http, access, folderPath, s => Console.WriteLine("   " + s)))
                files.Add(f);

            // newest first
            var rows = files.OrderByDescending(f => f.ClientModified).ToList();

            var gallery = new List<Photo>();
            foreach (var file in rows)
            {
                var preview = await DropboxApi.SavePreviewAsync(http, access, file, outputBase);
                gallery.Add(new Photo(file.ClientModified, file.LinkUrl, preview is null ? null : "previews/" + Path.GetFileName(preview)));
            }
            foreach (var asset in new[] { "photos.css", "photos.js" })
                File.Copy(Path.Combine(AppContext.BaseDirectory, asset), Path.Combine(outDir, asset), true);
            NumberSnapshots.Save(new NumberSnapshots.Gallery(gallery.Select(p => p.Date.Date).ToArray()));
            await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), Render(gallery));

            Console.WriteLine($"Photos: wrote {Path.Combine(outDir, "index.html")} ({rows.Count} images).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex.Message);
            return 1;
        }
    }

    internal record Photo(DateTime Date, string Original, string? Preview);

    internal static string Render(List<Photo> photos)
    {
        var page = new StringBuilder($"""
            <!doctype html>
            <html lang="en-GB"><head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              {Html.PageHead("/photos/", "Photos · Matt Durrant", "A month-by-month gallery of photographs I’ve taken on my phone. Browse the previews or open an original.")}
              <link rel="stylesheet" href="photos.css">
              <script defer src="photos.js"></script>
            </head><body>
            {Html.SiteNavigation("Photos")}
            <main id="main">
              <header><div><h1>Photos<span>.</span></h1>
                <small class="page-count">{photos.Count} {(photos.Count == 1 ? "photo" : "photos")}</small></div>
                <svg width="110" viewBox="0 0 110 80" aria-hidden="true">
                  <path fill="#285442" d="M9 16h25l7-12h28l7 12h25q6 0 6 6v49q0 6-6 6H9q-6 0-6-6V22q0-6 6-6"/>
                  <path fill="#cf562a" d="M3 34h104v28H3z"/>
                  <circle cx="55" cy="45" r="25" fill="#faf5e9"/>
                  <circle cx="55" cy="45" r="20" fill="#282b22"/>
                  <circle cx="55" cy="45" r="12" fill="#486759"/>
                  <circle cx="49" cy="39" r="4" fill="#fff"/>
                  <rect x="84" y="21" width="15" height="7" rx="2" fill="#faf5e9"/>
                </svg>
              </header>
            """);
        if (photos.Count == 0) page.AppendLine("<p>No photographs yet.</p>");
        int index = 0;
        foreach (var group in photos.GroupBy(p => new { p.Date.Year, p.Date.Month }))
        {
            page.AppendLine($"""<section><h2>{group.First().Date:MMMM yyyy}</h2><div class="grid">""");
            foreach (var photo in group)
            {
                var label = $"Photo {++index} · {photo.Date:d MMM yyyy}";
                var content = photo.Preview is null
                    ? $"Open original ↗<br>{label}"
                    : $"""<img src="{Html.E(photo.Preview)}" alt="{label}" loading="{(index <= 4 ? "eager" : "lazy")}" decoding="async">""";
                page.AppendLine($"""<a href="{Html.E(photo.Original)}" target="_blank" rel="noopener">{content}</a>""");
            }
            page.AppendLine("</div></section>");
        }
        return page.AppendLine($"""
            </main>
            {Html.SiteFooter}
            <dialog aria-label="Photo viewer">
              <div class="bar"><output aria-live="polite"></output><button type="button" aria-label="Close">×</button></div>
              <img alt="">
              <div class="bar">
                <button type="button" aria-label="Previous photo">←</button>
                <a target="_blank" rel="noopener">Open original ↗</a>
                <button type="button" aria-label="Next photo">→</button>
              </div>
            </dialog>
            </body></html>
            """).ToString();
    }

    private static string Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(v)) throw new InvalidOperationException($"Missing environment variable: {name}");
        return v;
    }
}
