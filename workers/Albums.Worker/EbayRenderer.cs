using System.Globalization;
using System.Text;
using static MattSite.Core.Html;

namespace Albums.Worker;

public static class EbayRenderer
{
    public sealed record Row(string Title, string Url, string? ImageUrl, string Currency,
        decimal Total, bool IsAuction, DateTime? EndUtc, decimal? Shipping = null, AlbumAggregate? Album = null);

    private static string DiscogsUrl(AlbumAggregate album, bool uk)
    {
        var query = Uri.EscapeDataString(Program.VinylSearchTerm(album));
        var filters = uk ? "&ships_from=United+Kingdom&currency=GBP" : "";
        return $"https://www.discogs.com/sell/list?q={query}&format=Vinyl{filters}";
    }

    private static string Shops(bool wishlist) => $"""
        <div class="shops">
          <a href="./" {(wishlist ? "" : "aria-current=\"page\"")}>eBay listings</a>
          <a href="searched-albums.html" {(wishlist ? "aria-current=\"page\"" : "")}>Discogs &amp; eBay by album</a>
        </div>
        """;

    private static StringBuilder Start(string title, string intro) => new($"""
        <!doctype html>
        <html lang="en-GB"><head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>{title} · Matt Durrant</title>
          <script src="/theme.js"></script>
          <link rel="stylesheet" href="/theme.css">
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
        var page = Start("Vinyl wishlist", "Search for vinyl from UK sellers or browse all Discogs listings worldwide. Select an album title to listen on Spotify.");
        page.AppendLine(Shops(true));
        page.AppendLine("""
            <div class="tools">
              <output aria-live="polite"></output>
              <input hidden type="search" aria-label="Find an album or artist" placeholder="Find an album or artist">
            </div>
            <ol class="wanted">
            """);
        foreach (var a in albums)
        {
            var ebay = "https://www.ebay.co.uk/sch/i.html?_nkw=" + Uri.EscapeDataString(Program.VinylSearchTerm(a) + " vinyl");
            page.AppendLine($"""
                <li><div class="wanted-row">
                  <a class="album" href="https://open.spotify.com/album/{E(a.AlbumId)}" target="_blank" rel="noopener">{E(a.AlbumName)} – {E(string.Join(", ", a.Artists))}</a>
                  <div class="markets">
                    <a href="{E(DiscogsUrl(a, true))}" target="_blank" rel="noopener">Discogs UK ↗</a>
                    <a href="{E(DiscogsUrl(a, false))}" target="_blank" rel="noopener">Discogs worldwide ↗</a>
                    <a href="{E(ebay)}" target="_blank" rel="noopener">eBay UK ↗</a>
                  </div>
                </div></li>
                """);
        }
        return Finish(page.AppendLine("</ol>"));
    }

    public static string Render(IReadOnlyList<Row> items, bool unavailable = false)
    {
        var page = Start("Vinyl to buy", "I’m buying my favourite albums on vinyl. Browse eBay prices here or search Discogs for the records on my wishlist.");
        page.AppendLine(Shops(false));
        if (items.Count == 0)
        {
            page.AppendLine(unavailable ? "<p>eBay listings are temporarily unavailable.</p>" : "<p>No matching eBay listings this time.</p>");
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
                """);
            if (item.Album is { } album)
                page.AppendLine($"""
                    <a class="compare" href="{E(DiscogsUrl(album, true))}" target="_blank" rel="noopener">Search Discogs UK for {E(Program.VinylSearchTerm(album))} ↗</a>
                    """);
            page.AppendLine("</article>");
        }
        return Finish(page.AppendLine("</div>"));
    }
}
