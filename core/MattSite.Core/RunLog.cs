using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace MattSite.Core;

public sealed record Run(DateTime Date, decimal Kilometres, int Seconds)
{
    public string Distance => Kilometres.ToString("0.0#", CultureInfo.InvariantCulture) + " km";
    public string Duration => $"{Seconds / 3600}:{Seconds / 60 % 60:00}:{Seconds % 60:00}";
    public string Pace
    {
        get
        {
            var seconds = (int)Math.Round(Seconds / Kilometres);
            return $"{seconds / 60}:{seconds % 60:00}/km";
        }
    }
}

public static class RunLog
{
    public sealed record Result(List<Run> Runs, bool Archived);

    public static async Task<Result> LoadAsync(HttpClient http)
    {
        var local = Environment.GetEnvironmentVariable("RUNS_CSV");
        if (!string.IsNullOrWhiteSpace(local))
            return new Result(Parse(await File.ReadAllTextAsync(local)), false);

        var path = Environment.GetEnvironmentVariable("DROPBOX_RUNS_FILE");
        var snapshot = Environment.GetEnvironmentVariable("RUNS_SNAPSHOT");
        if (!string.IsNullOrWhiteSpace(snapshot) && File.Exists(snapshot))
            return JsonSerializer.Deserialize<Result>(await File.ReadAllTextAsync(snapshot))!;

        Result? result = null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                var access = await DropboxApi.GetAccessTokenAsync(http, Required("DROPBOX_APP_KEY"),
                    Required("DROPBOX_APP_SECRET"), Required("DROPBOX_REFRESH_TOKEN"));
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://content.dropboxapi.com/2/files/download");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                request.Headers.Add("Dropbox-API-Arg", JsonSerializer.Serialize(new { path }));
                using var response = await http.SendAsync(request);
                response.EnsureSuccessStatusCode();
                var runs = Parse(await response.Content.ReadAsStringAsync());
                result = new Result(runs, false);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException
                or InvalidDataException or MalformedLineException or TaskCanceledException { InnerException: TimeoutException })
            {
                // Do not log the contents of an account export or token response.
                var reason = ex is HttpRequestException { StatusCode: { } status } ? $"HTTP {(int)status}" : ex.GetType().Name;
                Console.WriteLine($"::warning::Could not import running CSV ({reason}). Check the Dropbox path and English CSV format.");
            }
        }
        result ??= new Result(Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "runs.csv"))), true);
        // The two workers share only these public fields, outside the Pages output.
        if (!string.IsNullOrWhiteSpace(snapshot))
            await File.WriteAllTextAsync(snapshot, JsonSerializer.Serialize(result));
        return result;
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Missing {name}");

    public static List<Run> Parse(string csv)
    {
        using var parser = new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF')));
        parser.SetDelimiters(",");
        var headers = parser.ReadFields() ?? throw new InvalidDataException("Empty CSV.");
        int Column(string name) => Array.FindIndex(headers, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        var simple = Column("kilometres") >= 0;
        int date = Column(simple ? "date" : "Activity Date");
        int duration = Column(simple ? "moving_time" : "Moving Time");
        int type = Column("Activity Type");
        int visibility = Column("Activity Visibility");
        if (visibility < 0) visibility = Column("Visibility");
        int privacy = Column("Private");
        // Strava's first Distance follows the athlete's display units. The later
        // Distance is always in metres. Do not guess the units of a single column.
        int distance = simple ? Column("kilometres") :
            Array.FindLastIndex(headers, h => h.Equals("Distance", StringComparison.OrdinalIgnoreCase));
        if (date < 0 || duration < 0 || distance < 0 || (!simple && (type < 0 || distance == Column("Distance"))))
            throw new InvalidDataException("Expected an English Strava export or date,kilometres,moving_time.");

        var runs = new List<Run>();
        var ids = new HashSet<string>();
        int id = Column("Activity ID");
        while (parser.ReadFields() is { } row)
        {
            string Field(int index) => index >= 0 && index < row.Length ? row[index].Trim() : "";
            if (!simple && Field(type).ToLowerInvariant() is not ("run" or "trail run" or "trailrun" or "virtual run" or "virtualrun")) continue;
            if (visibility >= 0 && Field(visibility).ToLowerInvariant() is not ("everyone" or "public")) continue;
            if (privacy >= 0 && Field(privacy).ToLowerInvariant() is not ("false" or "0" or "no")) continue;
            if (Field(id) is { Length: > 0 } key && !ids.Add(key)) continue;

            var culture = CultureInfo.InvariantCulture;
            if (!DateTime.TryParse(Field(date).Replace("Sept ", "Sep "), culture, DateTimeStyles.AllowWhiteSpaces, out var when)
                || !decimal.TryParse(Field(distance), NumberStyles.Float, culture, out var length))
                throw new InvalidDataException($"Invalid run date or distance at CSV line {parser.LineNumber}.");
            var km = Math.Round(simple ? length : length / 1000m, 2);
            if (km <= 0) continue;
            decimal seconds;
            if (Field(duration).Contains(':') && TimeSpan.TryParseExact(Field(duration), "c", culture, out var time))
                seconds = (decimal)time.TotalSeconds;
            else if (!decimal.TryParse(Field(duration), NumberStyles.Float, culture, out seconds))
                throw new InvalidDataException($"Invalid moving time at CSV line {parser.LineNumber}.");
            if (seconds >= 1 && seconds <= int.MaxValue) runs.Add(new Run(when.Date, km, (int)Math.Round(seconds)));
        }
        return runs.OrderByDescending(run => run.Date).ToList();
    }
}
