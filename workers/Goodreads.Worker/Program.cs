using MattSite.Core;
using System.Text;

namespace Goodreads.Worker;

internal class Program
{
    static async Task<int> Main()
    {
        try
        {
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase, "books");
            Directory.CreateDirectory(outDir);

            var rss = Env("GOODREADS_RSS_URL");

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            var shelf = await GoodreadsShelf.FetchAsync(http, rss);

            var body = new StringBuilder();
            body.AppendLine(@"<style>
.list{display:block;margin:0;padding:0;list-style:none}
.list li{padding:.35rem 0;border-bottom:1px solid #eee}
.stars{margin-left:.5rem;white-space:nowrap}
.notice{padding:.75rem 1rem;background:#fff7e6;border:1px solid #ffe2a8;border-radius:8px;margin:1rem 0;color:#553}
</style>");

            if (shelf.Books.Count == 0)
            {
                body.AppendLine("""<p class="notice">No books available from Goodreads right now.</p>""");
            }
            else if (shelf.Stale)
                body.AppendLine($"""<p class="notice">Showing my Goodreads shelf from {shelf.FetchedUtc:d MMM yyyy}.</p>""");

            body.AppendLine(@"<ul class=""list"">");

            foreach (var book in shelf.Books)
                body.AppendLine($"<li>{book.ToHtml()}</li>");

            body.AppendLine("</ul>");

            var html = Html.Page("Books", body.ToString(), navHtml: Html.BackHomeNav(), showTitle: true);

            var outPath = Path.Combine(outDir, "index.html");
            await File.WriteAllTextAsync(outPath, html, Encoding.UTF8);

            Console.WriteLine($"Goodreads: wrote {outPath} ({shelf.Books.Count} books).");

            // Important: succeed even if Goodreads was blocked (empty list)
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex);
            return 1;
        }
    }

    private static string Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(v))
            throw new InvalidOperationException($"Missing environment variable: {name}");
        return v;
    }

}
