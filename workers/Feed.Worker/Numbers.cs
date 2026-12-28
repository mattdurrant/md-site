using MattSite.Core;
using System.Globalization;
using System.Text;
using static MattSite.Core.Html;
using static MattSite.Core.NumberSnapshots;

namespace Feed.Worker;

internal static class Numbers
{
    public static string Render(string folder)
    {
        var music = Load<Music>(folder);
        var reading = Load<Reading>(folder);
        var gallery = Load<Gallery>(folder);
        var log = Load<RunLog.Result>(folder);
        var body = new StringBuilder();
        var totals = new StringBuilder();

        void Include(string id, string label, int count, string content)
        {
            totals.AppendLine($"""<a href="#{id}"><strong>{count:N0}</strong>{label} ↓</a>""");
            body.AppendLine($"""<section id="{id}">{content}</section>""");
        }

        if (music?.Ranked.Length > 0) Include("music", "Albums rated", music.Ranked.Length, Albums(music));
        if (reading?.Books.Length > 0) Include("reading", "Books on file", reading.Books.Length, Books(reading));
        if (gallery?.Dates.Length > 0) Include("camera", "Photos", gallery.Dates.Length, Photos(gallery.Dates));
        if (log?.Runs.Count > 0) Include("running", "Runs logged", log.Runs.Count, Running(log));
        if (body.Length == 0) body.Append("<p>The calculator’s having a day off. Try again after the next update.</p>");

        return $"""
            <!doctype html><html lang="en-GB"><head>
            <meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            {PageHead("/numbers/", "By the numbers · Matt Durrant", "My favourite decades in music, vinyl collection progress, Goodreads ratings, photo habits and running records, all counted up.")}
            <link rel="stylesheet" href="/journal.css">
            <link rel="stylesheet" href="/numbers.css">
            </head><body>
            {SiteNavigation("Numbers")}
            <main id="main" class="numbers">
              <header>
                <div><h1>By the numbers<span>.</span></h1>
                <p>I was going to go for a run, but then I found some things to count.</p></div>
                <svg viewBox="0 0 120 120" aria-hidden="true">
                  <g transform="rotate(9 60 60)">
                    <rect x="18" y="7" width="84" height="108" rx="10" fill="#b3441d"/>
                    <rect x="18" y="3" width="84" height="106" rx="10" fill="#dcaa55"/>
                    <rect x="27" y="13" width="66" height="26" rx="4" fill="#235844"/>
                    <path stroke="#faf5e9" stroke-width="3" fill="none" d="M54 20h10v7H54v6h10m6-13h9l-7 13"/>
                    <path stroke="#235844" stroke-width="10" stroke-dasharray="11 7" d="M28 54h49M28 73h49M28 92h49"/>
                    <rect x="82" y="49" width="11" height="10" fill="#fff5d9"/>
                    <rect x="82" y="68" width="11" height="29" fill="#b3441d"/>
                  </g>
                </svg>
              </header>
              <div class="totals">{totals}</div>
              {body}
            </main>
            {SiteFooter}
            </body></html>
            """;
    }

    private static string Albums(Music music)
    {
        var artists = Frequent(music.Ranked.Select(a => a.Artist));
        var years = music.Ranked.Where(a => a.Year > 0).GroupBy(a => a.Year!.Value)
            .OrderByDescending(g => g.Key).Select(g => (Year: g.Key, Count: g.Count())).ToArray();
        var decades = years.GroupBy(y => y.Year / 10 * 10).OrderBy(g => g.Key)
            .Select(g => (Label: $"{g.Key}s", Count: g.Sum(y => y.Count))).ToArray();
        var headline = "Who keeps turning up in my ratings?";
        if (decades.Length > 1)
        {
            var lead = decades.MaxBy(d => d.Count);
            if (decades.Count(d => d.Count == lead.Count) == 1)
                headline = $"The {lead.Label} win with {lead.Count:N0} of the {music.Ranked.Length:N0} albums I’ve rated.";
        }
        var vinyl = "";
        if (music.Owned is int owned)
        {
            var total = music.VinylTarget;
            vinyl = $"""
                <div class="vinyl-progress">
                  <h3>On the record shelf · My top {total}</h3>
                  <p><strong>{owned} of {total}</strong> matched my purchased playlist. {total - owned} still to go.</p>
                  <div class="track" aria-hidden="true"><i style="width:{Width(owned, total)}"></i></div>
                  <a href="/ebay/">Go record hunting ↗</a>
                </div>
                """;
        }
        var scores = Enumerable.Range(0, 5).Reverse().Select(i =>
            (i == 4 ? "80–100%" : $"{20*i}–{20*i+19}%", music.Ranked.Count(a => Math.Min(4, a.Score / 20) == i)));
        var stars = music.TrackStars.Select((count, i) => (i == 0 ? "1 star" : $"{i+1} stars", count)).Reverse();
        return $"""
            <h2><a href="/albums/">Favourite albums ↗</a></h2>
            <p>{headline} Each album counts once, by its first credited artist and Spotify release year. Reissues can sneak into later decades.</p>
            <div class="pair">
              {Bars("Most appearances", artists)}
              {Bars("Release decades", decades)}
            </div>
            <div class="pair">
              {Bars("Album scores", scores)}
              {Bars($"{music.TrackStars.Sum():N0} rated tracks", stars)}
            </div>
            {vinyl}
            {Breakdown("See the breakdown by release year", "Albums rated", years.Select(y => (y.Year.ToString(), y.Count)))}
            """;
    }

    private static string Books(Reading reading)
    {
        var rated = reading.Books.Where(b => b.Rating is >= 1 and <= 5).ToArray();
        var average = rated.Length > 0 ? $"My average rating is {rated.Average(b => b.Rating):0.0} out of 5 across {rated.Length} rated books." : "No ratings yet.";
        if (rated.Length == reading.Books.Length)
            average = $"I gave {rated.Count(b => b.Rating == 5)} the full five stars. My average was {rated.Average(b => b.Rating):0.0} out of 5.";
        var authors = Frequent(reading.Books.Select(b => b.Author));
        var ratings = Enumerable.Range(1, 5).Reverse().Select(n => (n == 1 ? "1 star" : $"{n} stars", rated.Count(b => b.Rating == n)));
        return $"""
            <h2><a href="/books/">On the bookshelf ↗</a></h2>
            <p>My latest {reading.Books.Length} books from Goodreads. {average} {(reading.Stale ? $"Saved on {reading.FetchedUtc:d MMM yyyy}." : "")}</p>
            <div class="pair">{Bars("Most-read authors", authors)}{Bars("Marks out of five", ratings)}</div>
            """;
    }

    private static string Photos(DateTime[] dates)
    {
        var months = dates.GroupBy(d => new DateTime(d.Year, d.Month, 1)).OrderByDescending(g => g.Key)
            .Select(g => (Month: g.Key.ToString("MMM yyyy", CultureInfo.InvariantCulture), Count: g.Count())).ToArray();
        var peak = months.MaxBy(m => m.Count);
        return $"""
            <h2><a href="/photos/">Camera roll ↗</a></h2>
            <p>{peak.Month} was a busy one: {peak.Count} of the {dates.Length} photos in my gallery, grouped by file date.</p>
            {Bars("Photos by month", months.Take(12))}
            {Breakdown("Earlier months", "Earlier photos", months.Skip(12))}
            """;
    }

    private static string Running(RunLog.Result log)
    {
        var runs = log.Runs;
        var longest = runs.MaxBy(r => r.Kilometres)!;
        var fastest = runs.MinBy(r => r.Seconds / r.Kilometres)!;
        var minutes = runs.Sum(r => (long)r.Seconds) / 60;
        return $"""
            <h2><a href="/fitness/">On foot ↗</a></h2>
            <p>{(log.Archived ? "Running archive" : "Recorded runs")} through {runs.Max(r => r.Date):d MMMM yyyy}. Paces are approximate.</p>
            <dl class="records">
              <div><dt>Total distance</dt><dd>{runs.Sum(r => r.Kilometres):0.##} km</dd></div>
              <div><dt>Moving time</dt><dd>{minutes / 60}h {minutes % 60}m</dd></div>
              <div><dt>Longest run</dt><dd><a href="/fitness/#day-{longest.Date:yyyy-MM-dd}">{longest.Distance}</a></dd></div>
              <div><dt>Fastest average pace</dt><dd><a href="/fitness/#day-{fastest.Date:yyyy-MM-dd}">{fastest.Pace}</a></dd></div>
            </dl>
            """;
    }

    private static IEnumerable<(string, int)> Frequent(IEnumerable<string> names) =>
        names.Where(n => !string.IsNullOrWhiteSpace(n)).GroupBy(n => n.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(5).Select(g => (g.Key, g.Count()));

    private static string Width(int count, int maximum) =>
        (100d * count / Math.Max(maximum, 1)).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string Breakdown(string summary, string heading, IEnumerable<(string, int)> values)
    {
        var chart = Bars(heading, values);
        return chart.Length == 0 ? "" : $"<details><summary>{summary}</summary>{chart}</details>";
    }

    private static string Bars(string heading, IEnumerable<(string Label, int Count)> values)
    {
        var items = values.ToList();
        if (items.Count == 0) return "";
        var max = items.Max(i => i.Count);
        var rows = items.Select(i => $"""
            <li><b>{E(i.Label)}</b><div class="track" aria-hidden="true"><i style="width:{Width(i.Count, max)}"></i></div><strong>{i.Count}</strong></li>
            """);
        return $"<div><h3>{heading}</h3><ul class=\"bars\">{string.Join('\n', rows)}</ul></div>";
    }
}
