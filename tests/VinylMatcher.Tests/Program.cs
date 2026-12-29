using Albums.Worker;

// Run with: dotnet run --project tests/VinylMatcher.Tests
(string Artist, string Album, string Listing, bool Expected)[] cases =
[
    ("Justice", "Justice", "Lone Justice - Lone Justice Vinyl LP", false),
    ("Justice", "Justice", "Justice - Justice 2xLP", true),
    ("Blur", "Blur", "Blur – Parklife vinyl LP", false),
    ("Blur", "Blur", "Blur self-titled vinyl LP", true),
    ("Curtis Mayfield", "Curtis", "No Goodbyes, Curtis Mayfield Special Limited Edition Vinyl LP", false),
    ("Curtis Mayfield", "Curtis", "Curtis Mayfield Curtis in Chicago live vinyl LP", false),
    ("Curtis Mayfield", "Curtis (Expanded Edition)", "Curtis Mayfield – Curtis LP", true),
    ("R.E.M.", "Out of Time", "R.E.M. - Radio Song Vinyl Single : Great Out Of Time", false),
    ("R.E.M.", "Out of Time", "Out of Time - REM LP", true),
    ("Prince", "1999", "Prince 1999 12&quot; Vinyl", false),
    ("Prince", "1999", "Prince 1999 12\" Vinyl Single LP", false),
    ("Prince", "1999", "Prince 1999 1982 12\" 33RPM Vinyl Double LP", true),
    ("Michael Jackson", "Off the Wall", "Michael Jackson Off the Wall/Thriller Vinyl LP", false),
    ("AC/DC", "Highway to Hell", "AC/DC Highway to Hell LP VG/VG", true),
    ("Kendrick Lamar", "Mr. Morale & The Big Steppers", "Kendrick Lamar Mr Morale and the Big Steppers Vinyl Cover ONLY", false),
    ("Motörhead", "Overkill (Bonus Track Edition)", "Motorhead - Overkill UK LP", true),
    ("Blu", "Love (the) Ominous World", "Kat Blu Love vinyl LP", false),
    ("Blu", "Love (the) Ominous World", "Blu - Love The Ominous World vinyl LP", true),
    ("Yes", "Close to the Edge (Deluxe Edition)", "Yes Close To The Edge Vinyl Record K 80001", true),
    ("Bob Dylan", "The Freewheelin' Bob Dylan", "The Freewheelin’ Bob Dylan Vinyl VG/VG", true),
    ("Depeche Mode", "Violator", "Depeche Mode Violator LP Outer Cover & Inner Sleeve", false),
    ("Pet Shop Boys", "Actually", "Pet Shop Boys Actually vinyl LP (record and sleeve only)", true)
];

foreach (var (artist, album, listing, expected) in cases)
{
    if (new VinylMatcher(artist, album).Matches(listing) != expected)
        throw new Exception($"Expected match={expected} for {artist} – {album}: {listing}");
}
Console.WriteLine($"{cases.Length} vinyl matching checks passed.");

AlbumAggregate Album(string id, string name) => AlbumAggregate.FromSpotify(new SimplifiedAlbum
{
    Id = id, Name = name, Artists = [new() { Name = "Example" }], ReleaseDate = "1998-01-01"
});
var ranked = new[] { Album("a", "Love (the) Ominous World"), Album("b", "Love"), Album("c", "Third") };
var shelf = new[] { Album("x", "Love (Deluxe Edition)"), Album("c", "Alternate name"), Album("y", "Unranked") };
VinylCollection.Match(ranked, shelf);
if (!ranked.Select(a => a.Owned).SequenceEqual(new bool?[] { false, true, true }) ||
    !shelf.Select(a => a.OverallRank).SequenceEqual(new int?[] { 2, 3, null }))
    throw new Exception("Expected distinct titles, matching reissues, exact IDs and unranked purchases.");
var html = EbayRenderer.RenderCollection(shelf, 2, 3);
if (!html.Contains("2 of 3") || !html.Contains("Unranked") || !html.Contains("1998"))
    throw new Exception("Collection shelf missing progress or album information.");
var offers = EbayRenderer.Render([
    new("First copy", "https://example.org/1", null, "GBP", 12, false, null, 0, ranked[0]),
    new("Second copy", "https://example.org/2", null, "GBP", 10, true, DateTime.UtcNow.AddHours(1), 2, ranked[0]),
    new("Unknown postage", "https://example.org/3", null, "GBP", 1, false, null, null, ranked[0]),
    new("Expired", "https://example.org/4", null, "GBP", 2, false, DateTime.UtcNow.AddMinutes(-1), 0, ranked[0])
]);
if (offers.Split("<details class=\"offers\"").Length != 2 || !offers.Contains("2 listings")
    || offers.Contains("Unknown postage") || offers.Contains("Expired") || offers.Contains("Discogs")
    || !offers.Contains("£8.00 + £2.00 postage") || !offers.Contains("Free postage"))
    throw new Exception("Only live offers with quoted UK delivery belong in the finder.");
var wishlist = EbayRenderer.RenderSearchList([ranked[0]]);
if (wishlist.Split("www.discogs.com").Length != 2 || !wishlist.Contains("ships_from=United+Kingdom"))
    throw new Exception("Expected just one manual Discogs UK seller search per album.");
foreach (var postcode in new[] { null, "SW1A 1AA" })
{
    using var ebay = new HttpClient(new EbayFixture(postcode != null));
    var hits = new List<EbayApi.EbayItem>();
    await foreach (var item in EbayApi.SearchAuctionsAsync(ebay, "test", "EBAY_GB", "GB", "record",
        maxPriceGbp: 15, deliveryPostcode: postcode)) hits.Add(item);
    if (hits is not [{ Shipping: 0, Total: 12 }, { Shipping: 2.5m, Total: 14.5m }])
        throw new Exception("Expected free postage and cheapest valid GBP delivery within budget.");
}
VinylCollection.Match(ranked, null);
if (ranked.Any(a => a.Owned.HasValue)) throw new Exception("Missing playlist should leave ownership unknown.");
Console.WriteLine("Vinyl collection checks passed.");

using var client = new HttpClient(new DiscogsFixture()) { BaseAddress = new Uri("https://api.discogs.com/") };
var editions = new List<DiscogsApi.Offer>();
await DiscogsApi.CollectAsync(client, [new("album", "A & B", "The Record")], editions, TimeSpan.Zero, default);
if (editions is not [{ ReleaseId: 22, Price: 11.99m, Copies: 3, AlbumId: "album" }])
    throw new Exception("Expected only the matching UK LP with a valid GBP price.");
Console.WriteLine("Discogs edition and UK delivery checks passed.");

var catalogue = Enumerable.Range(1, 301).Select(n => Album($"id{n}", $"Record {n}")).ToList();
var cache = new Dictionary<string, CacheEntry>();
var cutoff = DateTime.UtcNow.AddDays(-30);
var first = Tracklists.Queue(catalogue, cache, cutoff, 25);
if (first.Count != 25 || first[^1] != "id25") throw new Exception("Cold cache must respect the album budget.");
cache["id1"] = new() { Tracks = [new()], FetchedUtc = DateTime.UtcNow };
cache["id2"] = new() { Tracks = [new()], FetchedUtc = cutoff.AddDays(-1) };
catalogue.Add(Album("new", "Another record"));
var next = Tracklists.Queue(catalogue, cache, cutoff, 25);
if (next.Count != 25 || next[0] != "new" || next.Contains("id1") || !next.Contains("id2"))
    throw new Exception("Prioritise new ratings and rotate old entries while retaining recent tracks.");
VinylCollection.Match(catalogue, [catalogue[^1]]);
catalogue[^1].Tracks.Add(new() { Name = "Last track", Stars = 5 });
var folder = Directory.CreateTempSubdirectory();
try
{
    await Tracklists.WriteIndexAsync(folder.FullName, catalogue);
    using var index = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName, "catalogue.json")));
    var last = index.RootElement[301];
    if (last.GetProperty("rank").GetInt32() != 302 || !last.GetProperty("owned").GetBoolean()
        || !File.ReadAllText(Path.Combine(folder.FullName, "tracks", $"{last.GetProperty("file")}.json")).Contains("Last track"))
        throw new Exception("Albums beyond the initial shelf must keep their rank, ownership and tracks.");
    var page = HtmlRenderer.Render(catalogue.Take(250).ToList(), [], null, false, catalogue.Count);
    if (!page.Contains("302 albums") || page.Contains("Another record") || !page.Contains("top&nbsp;250"))
        throw new Exception("Only the first 250 should be rendered initially.");
}
finally { folder.Delete(true); }
Console.WriteLine("Catalogue and tracklist budget checks passed.");

#nullable enable
sealed class EbayFixture(bool withPostcode) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var query = Uri.UnescapeDataString(request.RequestUri!.Query);
        if (!query.Contains("deliveryCountry:GB") || query.Contains("deliveryPostalCode:SW1A1AA") != withPostcode ||
            (withPostcode && !Uri.UnescapeDataString(request.Headers.GetValues("X-EBAY-C-ENDUSERCTX").Single()).Contains("country=GB,zip=SW1A1AA")))
            throw new Exception("Missing UK shipping context.");
        object Cost(string value, string? currency = "GBP") => new { shippingCost = new { value, currency } };
        object Listing(params object[] options) => new
        {
            itemWebUrl = "https://www.ebay.co.uk/itm/123", price = new { currency = "GBP", value = "12.00" },
            shippingOptions = options
        };
        var body = System.Text.Json.JsonSerializer.Serialize(new
        {
            itemSummaries = new[] {
                Listing(), Listing(Cost("0")), Listing(Cost("5"), Cost("2.50")), Listing(Cost("4")),
                Listing(Cost("1", "USD")), Listing(Cost("0", null)), Listing(Cost("-1")),
                Listing(new { type = "PICKUP", shippingCost = new { value = "0", currency = "GBP" } })
            }
        });
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
    }
}

sealed class DiscogsFixture : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!;
        var json = url.PathAndQuery switch
        {
            var path when path.StartsWith("/database/search?") && path.Contains("artist=A%20%26%20B") => """
                {"results":[
                    {"id":1,"title":"A & B - The Record","format":["Vinyl","Single"]},
                    {"id":2,"title":"A & B - The Record Live","format":["Vinyl","LP"]},
                    {"id":3,"title":"Other - The Record","format":["Vinyl","LP"]},
                    {"id":4,"title":"A & B - The Record","format":["CD","Album"]},
                    {"id":5,"title":"A & B - The Record","format":["Vinyl","LP"],"country":"US"},
                    {"id":22,"title":"A & B (2) - The Record","format":["Vinyl","LP"],"country":"UK","year":"1992","catno":"ABC"},
                    {"id":22,"title":"A & B - The Record","format":["Vinyl","LP"],"country":"UK"},
                    {"id":23,"title":"A & B - The Record","format":["Vinyl","Album"],"country":"UK"}
                ]}
                """,
            "/marketplace/stats/22?curr_abbr=GBP" => """{"num_for_sale":3,"blocked_from_sale":false,"lowest_price":{"currency":"GBP","value":11.99}}""",
            "/marketplace/stats/23?curr_abbr=GBP" => """{"num_for_sale":4,"lowest_price":{"currency":"USD","value":1}}""",
            _ => throw new Exception($"Unexpected Discogs request: {url}")
        };
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
    }
}
