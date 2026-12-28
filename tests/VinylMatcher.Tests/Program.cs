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
    new("Second copy", "https://example.org/2", null, "GBP", 10, true, DateTime.UtcNow.AddHours(1), null, ranked[0])
]);
if (offers.Split("<details class=\"offers\"").Length != 2 || !offers.Contains("2 listings")
    || !offers.Contains("data-postage=\"unknown\"") || !offers.Contains("data-postage=\"known\""))
    throw new Exception("Expected both listings under one album with independent postage status.");
VinylCollection.Match(ranked, null);
if (ranked.Any(a => a.Owned.HasValue)) throw new Exception("Missing playlist should leave ownership unknown.");
Console.WriteLine("Vinyl collection checks passed.");
