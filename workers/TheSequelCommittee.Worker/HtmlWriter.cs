using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static System.Net.WebUtility;

namespace TheSequelCommittee.Worker;

public static class HtmlWriter
{
    public static async Task WriteHtmlReportsAsync(
        List<FranchiseAgg> franchises, List<MovieJoined> moviesJoined,
        List<FranchiseRunRow> runs, string ratingSource,
        string posterBaseUrl = "https://image.tmdb.org/t/p/w342")
    {
        const string dir = "out/sequelcommittee";
        Directory.CreateDirectory(dir);
        foreach (var asset in new[] { "journal.css", "films.css" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, asset), Path.Combine(dir, asset), true);
        var template = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "films.html"));
        var members = Path.Combine(dir, "franchise_members.csv");
        var upcoming = (File.Exists(members) ? Csv.LoadMembersCsv(members) : [])
            .Where(m => Utils.IsFutureRelease(m.ReleaseDate))
            .OrderBy(m => Utils.ParseDate(m.ReleaseDate) ?? DateTime.MaxValue)
            .ToLookup(m => m.CollectionId);
        var bySeries = moviesJoined.OrderBy(m => m.ReleaseDate ?? DateTime.MaxValue)
            .ThenBy(m => m.Title).ToLookup(m => m.CollectionId);
        var peak = runs.ToDictionary(r => r.CollectionId, r => r.PeakIndex);
        var cards = new List<(bool Approved, string Name, string Html)>();
        var charts = new List<ChartEntry>();

        foreach (var series in franchises)
        {
            int id = series.CollectionId;
            var name = series.Name.EndsWith(" Collection", StringComparison.OrdinalIgnoreCase)
                ? series.Name[..^" Collection".Length].Trim() : series.Name;
            var films = bySeries[id].Select((m, index) => new
            {
                Movie = m, Score = Score(m, ratingSource), Best = index == peak.GetValueOrDefault(id, -1)
            }).ToList();
            if (films.Count == 0) continue;
            var approved = films.All(f => f.Score >= 70);
            var verdict = approved ? "Approved" : "Denied";
            var titles = string.Join(" | ", films.Select(f => f.Movie.Title).Prepend(name)).ToLowerInvariant();
            var cover = films.FirstOrDefault(f => f.Best)?.Movie.PosterPath ?? films[0].Movie.PosterPath;
            void Add(string chart, double order, string title, string? poster, string detail) =>
                charts.Add(new(chart, order, id, title, poster, detail, approved, titles));

            // Compare consecutive releases without skipping over an unrated film.
            bool Established(MovieJoined movie) => movie.TmdbVoteCount >= 100 && Score(movie, ratingSource) > 0;
            for (int i = 1; i < films.Count; i++)
            {
                var previous = films[i - 1];
                var sequel = films[i];
                if (!Established(sequel.Movie)) continue;
                Add("worst", sequel.Score!.Value, sequel.Movie.Title, sequel.Movie.PosterPath,
                    $"{Percent(sequel.Score)} · Film {i + 1} in {name}");
                if (!Established(previous.Movie) || previous.Movie.ReleaseDate == sequel.Movie.ReleaseDate) continue;
                var change = sequel.Score.Value - previous.Score!.Value;
                if (change < 0)
                    Add("drops", change, sequel.Movie.Title, sequel.Movie.PosterPath,
                        $"{previous.Movie.Title}: {Percent(previous.Score)} → {Percent(sequel.Score)} ({Delta(change)})");
                if (i == 1 && change > 0)
                    Add("better", -change, sequel.Movie.Title, sequel.Movie.PosterPath,
                        $"{previous.Movie.Title}: {Percent(previous.Score)} → {Percent(sequel.Score)} ({Delta(change)})");
            }
            if (films.Count == 3 && films.All(f => Established(f.Movie)))
            {
                var average = films.Average(f => f.Score!.Value);
                Add("trios", -average, name, cover, $"{Percent(average)} average · {verdict}");
            }
            if (approved && upcoming[id].FirstOrDefault() is { } next)
            {
                var date = Utils.ParseDate(next.ReleaseDate);
                Add("risk", (date ?? DateTime.MaxValue).Ticks, next.Title, next.PosterPath ?? cover,
                    $"{name} · {date?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? "Date TBC"}");
            }
            cards.Add((approved, name, $"""
                <a href="{id}.html" data-approved="{(approved ? "yes" : "no")}" data-titles="{HtmlEncode(titles)}">
                  {Poster(cover, "https://image.tmdb.org/t/p/w92")}
                  <div><b>{HtmlEncode(name)}</b><small>{verdict} · {films.Count} films</small></div>
                </a>
                """));

            var page = new StringBuilder($"""
                <!doctype html><html lang="en-GB"><head>
                <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                {MattSite.Core.Html.PageHead($"/thesequelcommittee/{id}.html", $"{name} · The Sequel Committee",
                    $"{name}: {verdict.ToLowerInvariant()} by The Sequel Committee. Compare TMDB scores for all {films.Count} films in release order and see which came out on top.")}
                <link rel="stylesheet" href="journal.css"><link rel="stylesheet" href="films.css">
                </head><body>
                {MattSite.Core.Html.SiteNavigation("Films")}
                <main id="main" class="films"><a class="back" href="./">← All collections</a>
                <header><h1>{HtmlEncode(name)}<span>.</span></h1></header>
                <p class="verdict {verdict.ToLowerInvariant()}">{verdict} by the Committee</p>
                <h2>In release order</h2>
                <small>The mark on each bar is the Committee’s 70% pass line. Changes are in percentage points.</small>
                <div class="posters">
                """);
            double? lastScore = null;
            foreach (var f in films)
            {
                var movie = f.Movie;
                var difference = f.Score - lastScore;
                var width = (f.Score ?? 0).ToString("0.##", CultureInfo.InvariantCulture);
                page.AppendLine($"""
                    <a href="{MovieUrl(movie.MovieTmdbId)}">
                      {Poster(movie.PosterPath, posterBaseUrl)}
                      <b>{HtmlEncode(movie.Title)}</b>
                      <small>{movie.ReleaseDate:yyyy} · {Percent(f.Score)}{(f.Best ? " · Peak" : "")}</small>
                      <div class="meter" aria-hidden="true"><div class="{(f.Score >= 70 ? "pass" : "fail")}" style="width:{width}%"></div></div>
                      {(difference.HasValue ? $"<small>{Delta(difference.Value)} since the last film</small>" : "")}
                    </a>
                    """);
                lastScore = f.Score;
            }
            page.AppendLine("</div>");
            if (upcoming.Contains(id))
            {
                page.AppendLine("""<h2>Upcoming</h2><div class="posters">""");
                foreach (var movie in upcoming[id])
                {
                    var date = Utils.ParseDate(movie.ReleaseDate)?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? "TBC";
                    page.AppendLine($"""
                        <a href="{MovieUrl(movie.MovieTmdbId)}">{Poster(movie.PosterPath, posterBaseUrl)}
                        <b>{HtmlEncode(movie.Title)}</b><small>{date}</small></a>
                        """);
                }
                page.AppendLine("</div>");
            }
            page.AppendLine("""<h2>Best to worst</h2><ol class="ranking">""");
            foreach (var f in films.OrderByDescending(f => f.Score))
                page.AppendLine($"""
                    <li><strong>{Percent(f.Score)}</strong><a href="{MovieUrl(f.Movie.MovieTmdbId)}">{HtmlEncode(f.Movie.Title)}</a> · {f.Movie.ReleaseDate:d MMM yyyy}</li>
                    """);
            page.AppendLine($"""</ol><p class="page-note">Film data and posters from TMDB. This product uses the TMDB API but is not endorsed or certified by TMDB.</p></main>{MattSite.Core.Html.SiteFooter}</body></html>""");
            await File.WriteAllTextAsync(Path.Combine(dir, $"{id}.html"), page.ToString());
        }

        if (cards.Count == 0) throw new InvalidDataException("Refusing to publish an empty collection index.");
        var sorted = cards.OrderByDescending(c => c.Approved).ThenBy(c => c.Name).Select(c => c.Html);
        var index = template.Replace("<!-- navigation -->", MattSite.Core.Html.SiteNavigation("Films"))
            .Replace("<!-- head -->", MattSite.Core.Html.PageHead("/thesequelcommittee/", "The Sequel Committee · Matt Durrant",
                "Should they have stopped at the first one? Explore the best trilogies, the worst sequels and the film series that pass the Committee’s 70% test."))
            .Replace("<!-- footer -->", MattSite.Core.Html.SiteFooter)
            .Replace("<!-- charts -->", RenderCharts(charts))
            .Replace("<!-- totals -->", $"{cards.Count} collections · {cards.Count(c => c.Approved)} approved")
            .Replace("<!-- collections -->", string.Join('\n', sorted));
        await File.WriteAllTextAsync(Path.Combine(dir, "index.html"), index);
        Console.WriteLine($"Published {cards.Count} collections, {cards.Count(c => c.Approved)} approved.");
    }

    private record ChartEntry(string Chart, double Order, int Id, string Title, string? Poster,
        string Detail, bool Approved, string Titles);

    private static string RenderCharts(List<ChartEntry> entries)
    {
        var html = new StringBuilder();
        foreach (var group in entries.GroupBy(e => e.Chart))
        {
            html.AppendLine($"""<div hidden class="series chart" id="{group.Key}">""");
            var entriesInOrder = group.OrderBy(e => e.Order).ThenBy(e => e.Title);
            int rank = 0;
            foreach (var e in group.Key == "risk" ? entriesInOrder : entriesInOrder.Take(12))
                html.AppendLine($"""
                    <a href="{e.Id}.html" data-rank="{++rank}" data-approved="{(e.Approved ? "yes" : "no")}" data-titles="{HtmlEncode(e.Titles + " | " + e.Title.ToLowerInvariant())}">
                      {Poster(e.Poster, "https://image.tmdb.org/t/p/w92")}
                      <div><b>{HtmlEncode(e.Title)}</b><small>{HtmlEncode(e.Detail)}</small></div>
                    </a>
                    """);
            html.AppendLine("</div>");
        }
        return html.ToString();
    }

    private static string Delta(double value) => value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + " pts";

    private static string MovieUrl(int id) => $"https://www.themoviedb.org/movie/{id}";

    private static string Poster(string? path, string prefix) =>
        path != null && Regex.IsMatch(path, @"^/[\w.-]+$")
        ? $"""<img loading="lazy" decoding="async" src="{HtmlEncode(prefix + path)}" alt="">"""
        : """<span class="missing" aria-hidden="true"></span>""";

    private static string Percent(double? score) => score.HasValue ? $"{score:0.##}%" : "Unrated";

    private static double? Score(MovieJoined movie, string source)
    {
        double? tmdb = movie.TmdbVoteAverage > 0 ? movie.TmdbVoteAverage * 10 : null;
        return source switch
        {
            "rt_only" => movie.RtCriticPct,
            "rt_audience_only" => movie.RtAudiencePct,
            "rt" => movie.RtCriticPct ?? movie.ImdbRating100 ?? tmdb,
            "rt_audience" => movie.RtAudiencePct ?? movie.ImdbRating100 ?? tmdb,
            _ => tmdb
        };
    }
}
