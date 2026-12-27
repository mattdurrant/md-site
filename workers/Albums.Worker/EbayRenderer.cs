using System.Globalization;
using System.Text;
using static MattSite.Core.Html;

namespace Albums.Worker;

public static class EbayRenderer
{
    public sealed record Row(string Title, string Url, string? ImageUrl, string Currency,
        decimal Total, bool IsAuction, DateTime? EndUtc, decimal? Shipping = null);

    private static StringBuilder Start(string title, string intro) => new($"""
        <!doctype html>
        <html lang="en-GB"><head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>{title} · Matt Durrant</title>
          <link rel="stylesheet" href="collection.css">
          <script defer src="vinyl.js"></script>
        </head><body class="vinyl">
        <nav><a href="/">← Matt Durrant</a><a href="/albums/">Favourite albums ↗</a></nav>
        <header><h1>{title}<span>.</span></h1><p>{intro}</p></header>
        <main>
        """);

    private static string Finish(StringBuilder page) => page.AppendLine($"""
        </main><footer>Updated {DateTime.UtcNow:d MMM yyyy, HH:mm} UTC</footer></body></html>
        """).ToString();

    public static string RenderSearchList(IEnumerable<AlbumAggregate> albums)
    {
        var page = Start("Albums searched", """The records I’m looking for on <a href="./">eBay</a>. Open an album on Spotify to listen.""");
        page.AppendLine("""
            <div class="tools"><a href="./">← Vinyl to buy</a>
              <input hidden type="search" aria-label="Find an album or artist" placeholder="Find an album or artist">
            </div>
            <output aria-live="polite"></output>
            <ol class="wanted">
            """);
        foreach (var a in albums)
        {
            page.AppendLine($"""
                <li><a href="https://open.spotify.com/album/{E(a.AlbumId)}" target="_blank" rel="noopener">{E(a.AlbumName)} – {E(string.Join(", ", a.Artists))}</a></li>
                """);
        }
        return Finish(page.AppendLine("</ol>"));
    }

    public static string Render(IReadOnlyList<Row> items, bool unavailable = false)
    {
        var page = Start("Vinyl to buy", """I’m buying my favourite albums on vinyl. Here’s what turned up on eBay for <a href="searched-albums.html">the albums I’m after</a>.""");
        if (items.Count == 0)
        {
            page.AppendLine(unavailable ? "<p>Listings are temporarily unavailable.</p>" : "<p>No matching records this time. Check back later.</p>");
            return Finish(page);
        }
        page.AppendLine("""
            <form hidden class="tools">
              <input type="search" aria-label="Search listing titles" placeholder="Search listings">
              <select name="kind" aria-label="Listing type">
                <option value="">All listings</option><option value="auction">Auctions</option><option value="fixed">Buy It Now</option>
              </select>
              <input type="number" name="budget" min="0" step="0.01" placeholder="Max £" aria-label="Maximum price in pounds">
              <select name="order" aria-label="Sort by">
                <option value="default">Auctions first</option><option value="price">Cheapest first</option><option value="end">Ending soonest</option>
              </select>
              <button type="reset">Reset</button>
            </form>
            <div class="summary"><output aria-live="polite"></output>Prices include known postage. Check current prices on eBay.</div>
            <div class="listings">
            """);
        foreach (var item in items)
        {
            string Money(decimal value) => (item.Currency == "GBP" ? "£" : E(item.Currency) + " ") +
                value.ToString("0.00", CultureInfo.InvariantCulture);
            var postage = item.Shipping switch
            {
                null => "Check postage",
                0 => "Free postage",
                decimal cost => $"{Money(item.Total - cost)} + {Money(cost)} postage"
            };
            var photo = string.IsNullOrWhiteSpace(item.ImageUrl)
                ? """<span class="record"></span>"""
                : $"""<img loading="lazy" src="{E(item.ImageUrl)}" alt="">""";
            page.AppendLine($"""
                <article data-kind="{(item.IsAuction ? "auction" : "fixed")}" data-price="{item.Total.ToString(CultureInfo.InvariantCulture)}">
                  <a class="listing" href="{E(item.Url)}" target="_blank" rel="noopener">
                    <div class="cover">{photo}</div>
                    <div>
                      <div class="format">{(item.IsAuction ? "Auction" : "Buy It Now")}
                """);
            if (item.IsAuction && item.EndUtc is DateTime end)
            {
                var utc = end.ToUniversalTime();
                page.AppendLine($"""<time datetime="{utc:yyyy-MM-ddTHH:mm:ssZ}">Ends {utc:d MMM HH:mm} UTC</time>""");
            }
            page.AppendLine($"""
                      </div>
                      <h2>{E(item.Title)}</h2>
                      <strong>{Money(item.Total)}</strong> <small>{postage}</small>
                    </div>
                  </a>
                </article>
                """);
        }
        return Finish(page.AppendLine("</div>"));
    }
}
