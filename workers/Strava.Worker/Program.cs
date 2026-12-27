using MattSite.Core;
using System.Text;

namespace Fitness.Worker;

internal class Program
{
    static async Task<int> Main()
    {
        try
        {
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase, "fitness");
            Directory.CreateDirectory(outDir);

            var clientId = Env("STRAVA_CLIENT_ID");
            var clientSecret = Env("STRAVA_CLIENT_SECRET");
            var refreshToken = Env("STRAVA_REFRESH_TOKEN");

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

            List<StravaApi.Activity> activities;
            bool unavailable = false;
            try
            {
                Console.WriteLine("Fitness: obtaining Strava token…");
                var accessToken = await StravaApi.GetAccessTokenAsync(http, clientId, clientSecret, refreshToken);

                Console.WriteLine("Fitness: fetching recent Strava activities…");
                activities = await StravaApi.GetRecentActivitiesAsync(http, accessToken, perPage: 50, page: 1);
            }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
            {
                Console.WriteLine($"Fitness skipped: {ex.Message}. Writing empty /fitness output.");
                activities = new List<StravaApi.Activity>();
                unavailable = true;
            }

            var html = Render(activities, unavailable);
            await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), html, Encoding.UTF8);

            Console.WriteLine($"Fitness: wrote {Path.Combine(outDir, "index.html")} ({activities.Count} activities).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex);
            return 1;
        }
    }

    internal static string Render(List<StravaApi.Activity> activities, bool unavailable)
    {
        const string illustration = """
            <g transform="rotate(9 60 50)">
              <rect x="50" y="3" width="24" height="11" rx="3" fill="#285442"/>
              <path stroke="#285442" stroke-width="7" d="M62 12v12M89 32l8-9"/>
              <circle cx="62" cy="57" r="40" fill="#285442"/>
              <circle cx="62" cy="57" r="32" fill="#fff5d9"/>
              <path fill="#dba142" d="M62 57V28a29 29 0 0 1 25 44z"/>
              <path stroke="#b3441d" stroke-linecap="round" stroke-width="4" d="M62 57l21-17"/>
              <circle cx="62" cy="57" r="5" fill="#b3441d"/>
            </g>
            """;
        var body = new StringBuilder();
        if (activities.Count == 0)
        {
            var notice = unavailable ? "I couldn’t load my latest activities from Strava. Please check back later."
                : "No recent activities to show.";
            body.AppendLine($"""<p class="notice">{notice}</p>""");
        }
        foreach (var month in activities.OrderByDescending(a => a.StartDateLocal)
                     .GroupBy(a => StravaApi.ToUk(a.StartDateLocal).ToString("MMMM yyyy")))
        {
            body.AppendLine($"""<section><h2>{month.Key}</h2>""");
            foreach (var activity in month)
            {
                var date = StravaApi.ToUk(activity.StartDateLocal);
                var km = activity.Distance / 1000;
                var seconds = activity.MovingTime;
                var sport = activity.SportType ?? activity.LegacyType ?? "Activity";
                var name = string.IsNullOrWhiteSpace(activity.Name) ? sport : activity.Name;
                var pace = "";
                if (sport.EndsWith("Run", StringComparison.OrdinalIgnoreCase) && seconds > 0 && km > 0)
                {
                    var spk = (int)Math.Round(seconds / km);
                    pace = $"<div><dt>Pace</dt><dd>{spk / 60}:{spk % 60:00}/km</dd></div>";
                }
                body.AppendLine($"""
                    <a class="activity" href="{StravaApi.ActivityUrl(activity.Id)}" target="_blank" rel="noopener">
                      <div><time datetime="{date:yyyy-MM-dd}">{date:ddd d MMM}</time><h3>{Html.E(name)} ↗</h3></div>
                      <dl>
                        <div><dt>Distance</dt><dd>{km:0.00} km</dd></div>
                        <div><dt>Moving time</dt><dd>{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}</dd></div>
                        {pace}
                      </dl>
                    </a>
                    """);
            }
            body.AppendLine("</section>");
        }
        var count = activities.Count;
        var label = unavailable ? "Strava" : count == 1 ? "1 activity" : $"{count} activities";
        return Journal.Page("Fitness", label, illustration, body.ToString());
    }

    private static string Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(v))
            throw new InvalidOperationException($"Missing environment variable: {name}");
        return v!;
    }
}
