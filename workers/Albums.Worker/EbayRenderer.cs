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

    private static string Shops(string current) => $"""
        <div class="shops">
          <a href="./" {(current == "offers" ? "aria-current=\"page\"" : "")}>Compare prices</a>
          <a href="searched-albums.html" {(current == "wanted" ? "aria-current=\"page\"" : "")}>Wishlist</a>
          <a href="collection.html" {(current == "owned" ? "aria-current=\"page\"" : "")}>My collection</a>
        </div>
        """;

    private static StringBuilder Start(string path, string title, string intro) => new($"""
        <!doctype html>
        <html lang="en-GB"><head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          {PageHead(path, $"{title} · Matt Durrant", intro)}
          <link rel="stylesheet" href="collection.css">
          <script defer src="vinyl.js"></script>
        </head><body class="vinyl">
        {SiteNavigation("Vinyl")}
        <main id="main">
        <header><h1>{title}<span>.</span></h1><p>{intro}</p></header>
        """);

    private static string Finish(StringBuilder page) => page.AppendLine($"""
        <p class="page-note">Updated {DateTime.UtcNow:d MMM yyyy, HH:mm} UTC</p></main>{SiteFooter}</body></html>
        """).ToString();

    private static string Cover(AlbumAggregate album) => string.IsNullOrEmpty(album.ImageUrl)
        ? """<span class="record"></span>"""
        : $"""<img src="{E(album.ImageUrl)}" loading="lazy" alt="">""";

    public static string RenderCollection(IReadOnlyList<AlbumAggregate> shelf, int? owned, int total)
    {
        var page = Start("/ebay/collection.html", "My vinyl collection",
            "One album per Spotify release in my purchased playlist. Select a cover to listen on Spotify.");
        page.AppendLine(Shops("owned"));
        if (!owned.HasValue) return Finish(page.AppendLine("<p>My purchased playlist is unavailable at the moment.</p>"));
        if (total > 0)
            page.AppendLine($"""
                <div class="progress">
                  <label for="owned"><strong>{owned} of {total}</strong> <a href="/albums/">favourite albums</a> on vinyl · {total - owned} to go</label>
                  <progress id="owned" max="{total}" value="{owned}"></progress>
                </div>
                """);
        if (shelf.Count == 0) return Finish(page.AppendLine("<p>No records on the shelf yet.</p>"));
        string Leaders(IEnumerable<string> names) => string.Join(" · ", names.Where(n => n.Length > 0)
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key).Take(3).Select(g => $"{E(g.Key)} ({g.Count()})"));
        var artists = Leaders(shelf.Select(a => a.Artists.FirstOrDefault() ?? ""));
        var decades = Leaders(shelf.Where(a => a.ReleaseYear.HasValue).Select(a => $"{a.ReleaseYear / 10 * 10}s"));
        if (artists.Length > 0) page.AppendLine($"<p><b>Most collected artists:</b> {artists}</p>");
        if (decades.Length > 0) page.AppendLine($"<p><b>Top release decades:</b> {decades}</p>");
        page.AppendLine($"""
            <div class="tools">
              <output aria-live="polite">{shelf.Count} albums</output>
              <select hidden id="shelf-order" aria-label="Sort collection">
                <option value="rank">Favourite first</option><option value="artist">Artist A–Z</option>
                <option value="old">Oldest first</option><option value="new">Newest first</option>
              </select>
              <input hidden type="search" aria-label="Find an album, artist or year" placeholder="Album, artist or year">
            </div><div class="shelf">
            """);
        foreach (var a in shelf.OrderBy(a => a.OverallRank ?? int.MaxValue).ThenBy(a => a.AlbumName))
        {
            page.AppendLine($"""
                <article data-year="{a.ReleaseYear}" data-artist="{E(a.Artists.FirstOrDefault() ?? "")}">
                  <a class="info" href="https://open.spotify.com/album/{E(a.AlbumId)}">
                    <div class="cover">{Cover(a)}</div>
                    <div class="stats">{(a.OverallRank is int rank ? $"<b>#{rank:00}</b>" : "Unranked")} {a.ReleaseYear}</div>
                    <h2>{E(a.AlbumName)}</h2>{E(string.Join(", ", a.Artists))}
                  </a>
                </article>
                """);
        }
        return Finish(page.AppendLine("</div>"));
    }

    public static string RenderSearchList(IEnumerable<AlbumAggregate> albums)
    {
        var page = Start("/ebay/searched-albums.html", "Vinyl wishlist", "Search for vinyl from UK sellers or browse all Discogs listings worldwide. Select an album title to listen on Spotify.");
        page.AppendLine(Shops("wanted"));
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

    public static string Render(IReadOnlyList<Row> items, bool unavailable = false, IReadOnlyList<AlbumAggregate>? wishlist = null)
    {
        var page = Start("/ebay/", "Vinyl to buy", "I’m buying my favourite albums on vinyl. Compare eBay listings with prices for individual vinyl editions on Discogs.");
        page.AppendLine(Shops("offers"));
        if (items.Count == 0)
        {
            page.AppendLine(unavailable ? "<p>eBay listings are temporarily unavailable.</p>" : "<p>No matching eBay listings this time.</p>");
            if (wishlist is not { Count: > 0 }) return Finish(page);
        }
        page.AppendLine("""
            <form hidden class="tools">
              <select name="view" aria-label="Listing view">
                <option value="grouped">By album</option><option value="flat">All results</option>
              </select>
              <select name="source" aria-label="Marketplace">
                <option value="">Both sites</option><option value="ebay">eBay</option><option value="discogs">Discogs</option>
              </select>
              <input type="search" aria-label="Search albums, artists or listings" placeholder="Search records">
              <select name="kind" aria-label="Listing type">
                <option value="">All types</option><option value="auction">eBay auctions</option><option value="fixed">eBay Buy It Now</option>
              </select>
              <input type="number" name="budget" min="0" step="0.01" placeholder="Max £" aria-label="Maximum price in pounds">
              <select name="order" aria-label="Sort by">
                <option value="rank">Favourite first</option><option value="default">Auctions first</option><option value="price">Cheapest first</option><option value="end">Ending soonest</option>
              </select>
              <button type="reset">Reset</button>
            </form>
            <div class="summary"><output aria-live="polite"></output>eBay prices include known postage. Discogs shows worldwide starting prices before postage for up to two vinyl editions per album. A UK pressing can ship from abroad.
              <p id="discogs-status" role="status">Discogs comparisons require JavaScript.</p>
            </div>
            <div class="groups">
            """);
        var listings = items.ToLookup(i => i.Album?.AlbumId);
        var albums = items.Select(i => i.Album).Concat(wishlist ?? []).DistinctBy(a => a?.AlbumId);
        foreach (var album in albums.OrderBy(a => a?.OverallRank ?? int.MaxValue))
        {
            var group = listings[album?.AlbumId];
            var title = album == null ? "Other listings" : E(album.AlbumName);
            var artist = album == null ? "" : E(string.Join(", ", album.Artists));
            var rank = album?.OverallRank;
            page.AppendLine($"""
                <div class="album-result" data-rank="{rank}" data-album="{E(album?.AlbumId ?? "")}" {(group.Any() ? "" : "hidden")}>
                <details class="offers">
                  <summary>
                    <div class="cover">{(album == null ? "" : Cover(album))}</div>
                    <div class="identity">{(rank.HasValue ? $"<b>#{rank:00}</b>" : "")}<h2>{title}</h2><div class="artist">{artist}</div></div>
                    <div class="prices">{group.Count()} {(group.Count() == 1 ? "listing" : "listings")}</div>
                  </summary>
                """);
            if (album != null)
                page.AppendLine($"""
                    <div class="markets">
                      <a href="{E(DiscogsUrl(album, true))}" target="_blank" rel="noopener">Discogs UK ↗</a>
                      <a href="{E(DiscogsUrl(album, false))}" target="_blank" rel="noopener">Discogs worldwide ↗</a>
                    </div>
                    """);
            page.AppendLine("""<div class="listings">""");
            foreach (var item in group) AppendListing(page, item);
            page.AppendLine("</div></details></div>");
        }
        return Finish(page.AppendLine("""
            </div><div class="listings flat" hidden></div>
            <p class="page-note">This application uses Discogs’ API but is not affiliated with, sponsored or endorsed by Discogs. ‘Discogs’ is a trademark of Zink Media, LLC.</p>
            """));
    }

    private static void AppendListing(StringBuilder page, Row item)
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
            <article data-kind="{(item.IsAuction ? "auction" : "fixed")}" data-price="{item.Total.ToString(CultureInfo.InvariantCulture)}" data-postage="{(item.Shipping.HasValue ? "known" : "unknown")}">
              <a class="listing" href="{E(item.Url)}" target="_blank" rel="noopener">
                <div class="cover">{photo}</div>
                <div>
                  <div class="format">eBay · {(item.IsAuction ? "Auction" : "Buy It Now")}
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
}
