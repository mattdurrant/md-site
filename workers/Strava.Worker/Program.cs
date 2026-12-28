using MattSite.Core;
using System.Text;

namespace Fitness.Worker;

internal class Program
{
    static async Task Main()
    {
        var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
        var outDir = Path.Combine(outputBase, "fitness");
        Directory.CreateDirectory(outDir);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var log = await RunLog.LoadAsync(http);
        NumberSnapshots.Save(log);
        await File.WriteAllTextAsync(Path.Combine(outDir, "index.html"), Render(log));
        Console.WriteLine($"Fitness: wrote {log.Runs.Count} runs (archive: {log.Archived}).");
    }

    internal static string Render(RunLog.Result log)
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
        if (log.Runs.Count == 0)
            body.AppendLine("""<p class="notice">No runs to show.</p>""");
        else if (log.Archived)
            body.AppendLine($"""<p class="notice">Running archive through {log.Runs[0].Date:d MMMM yyyy}. Paces are approximate.</p>""");

        var days = new HashSet<DateTime>();
        foreach (var month in log.Runs.GroupBy(run => run.Date.ToString("MMMM yyyy")))
        {
            body.AppendLine($"""<section><h2>{month.Key}</h2>""");
            foreach (var run in month)
            {
                var anchor = days.Add(run.Date) ? $" id=\"day-{run.Date:yyyy-MM-dd}\"" : "";
                body.AppendLine($"""
                    <article class="activity"{anchor}>
                      <div><time datetime="{run.Date:yyyy-MM-dd}">{run.Date:ddd d MMM}</time><h3>Run</h3></div>
                      <dl>
                        <div><dt>Distance</dt><dd>{run.Distance}</dd></div>
                        <div><dt>Moving time</dt><dd>{run.Duration}</dd></div>
                        <div><dt>Pace</dt><dd>{run.Pace}</dd></div>
                      </dl>
                    </article>
                    """);
            }
            body.AppendLine("</section>");
        }
        var count = log.Runs.Count;
        return Journal.Page("Running", count == 1 ? "1 run" : $"{count} runs", illustration, body.ToString());
    }
}
