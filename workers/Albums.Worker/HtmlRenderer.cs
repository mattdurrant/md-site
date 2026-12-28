using System.Text;
using static MattSite.Core.Html;

namespace Albums.Worker;

public static class HtmlRenderer
{
    public static string Render(IReadOnlyList<AlbumAggregate> albums, int[] years, int? year, bool unavailable)
    {
        var root = year.HasValue ? "../" : "./";
        var period = year?.ToString() ?? "All time";
        var sb = new StringBuilder($"""
            <!doctype html>
            <html lang="en-GB"><head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              {PageHead(year.HasValue ? $"/albums/years/{year}.html" : "/albums/", $"Favourite albums · {period} · Matt Durrant",
                  $"My favourite albums {(year.HasValue ? $"from {period}" : "of all time")}, ranked by my Spotify track ratings. Browse the list and explore the tracks on each record.")}
              <link rel="stylesheet" href="{root}collection.css">
            </head><body>
            {SiteNavigation("Albums")}
            <main id="main">
            <header>
              <h1>Favourite albums<span>.</span></h1>
              <p>Ranked using my track ratings on Spotify.</p>
            </header>
            <div class="tools">
              <details class="years"><summary>{period}</summary>
                <div><a href="{root}">All time</a>
            """);
        foreach (var y in years)
            sb.AppendLine($"""<a href="{root}years/{y}.html">{y}</a>""");
        sb.AppendLine("""
              </div></details>
            """);
        if (albums.Count > 0)
        {
            if (albums.Any(a => a.Owned.HasValue))
                sb.AppendLine("""
                    <select hidden id="ownership" aria-label="Vinyl ownership">
                      <option value="">All albums</option><option value="owned">Owned on vinyl</option><option value="wanted">Wanted</option>
                    </select>
                    <a href="/ebay/collection.html">My collection ↗</a>
                    """);
            sb.AppendLine($"""
                <output aria-live="polite">{albums.Count} {(albums.Count == 1 ? "album" : "albums")}</output>
                <input hidden type="search" placeholder="Find an album or artist" aria-label="Find an album or artist">
                </div>
                <div class="shelf">
                """);
            int rank = 0;
            foreach (var album in albums) AppendAlbum(sb, album, ++rank);
            sb.AppendLine("""
                </div>
                <script>
                  const search = document.querySelector('input');
                  const albums = document.querySelectorAll('article');
                  const ownership = document.getElementById('ownership');
                  search.hidden = false;
                  function filter() {
                    const query = search.value.trim().toLowerCase();
                    let count = 0;
                    for (const album of albums) {
                      album.hidden = (ownership?.value && album.dataset.owned !== ownership.value)
                        || !album.querySelector('.info').textContent.toLowerCase().includes(query);
                      if (!album.hidden) count++;
                    }
                    document.querySelector('output').textContent = count
                      ? `${count} ${count === 1 ? 'album' : 'albums'}` : 'No matches';
                  }
                  if (ownership) {
                    ownership.hidden = false;
                    ownership.addEventListener('change', filter);
                  }
                  search.addEventListener('input', filter);
                  filter();
                </script>
                """);
        }
        else
        {
            sb.AppendLine("</div><p>" + (unavailable
                ? "I couldn’t refresh my Spotify rankings. Please check back later."
                : "No albums ranked yet.") + "</p>");
        }
        return sb.AppendLine($"""
            <p class="page-note">Updated {DateTime.UtcNow:d MMM yyyy} · <a href="https://github.com/mattdurrant/md-site/tree/main/workers/Albums.Worker">Source code</a></p>
            </main>
            {SiteFooter}
            </body></html>
            """).ToString();
    }

    private static void AppendAlbum(StringBuilder sb, AlbumAggregate album, int rank)
    {
        var url = E(album.Uri.Replace("spotify:album:", "https://open.spotify.com/album/"));
        var title = E(album.AlbumName);
        var cover = string.IsNullOrWhiteSpace(album.ImageUrl)
            ? """<span class="record"></span>"""
            : $"""<img src="{E(album.ImageUrl)}" alt="" loading="lazy">""";
        sb.AppendLine($"""
            <article data-owned="{(album.Owned == true ? "owned" : "wanted")}">
              <a class="info" href="{url}">
                <div class="cover">{cover}{(album.Owned == true ? """<span class="owned">On vinyl</span>""" : "")}</div>
                <div class="stats"><b>#{rank:00}</b> {album.ReleaseYear} <strong>{album.Percent:0}%</strong></div>
                <h2>{title}</h2>
                {E(string.Join(", ", album.Artists))}
              </a>
            """);
        if (album.Tracks.Count > 0)
        {
            sb.AppendLine($"""<details><summary>Tracks ({album.Tracks.Count})</summary><ol>""");
            foreach (var track in album.Tracks.OrderBy(t => t.Number))
            {
                sb.Append($"""<li><a href="{E(track.Url)}">{E(track.Name)}</a>""");
                if (track.Stars is int rating)
                {
                    var stars = Math.Clamp(rating, 0, 5);
                    sb.Append($""" <span aria-label="{stars} out of 5">{new string('★', stars)}{new string('☆', 5 - stars)}</span>""");
                }
                sb.AppendLine("</li>");
            }
            sb.AppendLine("</ol></details>");
        }
        sb.AppendLine("</article>");
    }
}
