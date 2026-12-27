namespace TheSequelCommittee.Worker;

internal static class Catalogue
{
    // Start with the October 2025 catalogue. Refresh a rotating batch instead
    // of crawling thousands of individual film pages on every Pages build.
    public static async Task<List<MemberRow>> LoadAsync(string path, CliOptions options)
    {
        var seed = Path.Combine(AppContext.BaseDirectory, "catalogue.csv");
        var collections = Csv.LoadMembersCsv(seed).GroupBy(m => m.CollectionId)
            .ToDictionary(g => g.Key, g => g.ToList());
        if (File.Exists(path))
        {
            foreach (var group in Csv.LoadMembersCsv(path).GroupBy(m => m.CollectionId))
                if (group.Key > 0 && group.All(m => m.MovieTmdbId > 0))
                    collections[group.Key] = group.ToList();
        }

        if (!options.NoFill && !string.IsNullOrWhiteSpace(options.TmdbKey))
        {
            using var client = Tmdb.NewClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            int.TryParse(Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER"), out var run);
            var ids = collections.Keys.Order().ToArray();
            int batch = Math.Min(ids.Length, options.FillLimit);
            int failures = 0, updated = 0;
            for (int i = 0; i < batch; i++)
            {
                var id = ids[(Math.Max(0, run - 1) * batch + i) % ids.Length];
                var collection = await Tmdb.GetCollectionAsync(client, options.TmdbKey, id);
                if (collection?.Id != id || collection.Parts.Count == 0 ||
                    collection.Parts.Any(m => m.Id <= 0 || string.IsNullOrWhiteSpace(m.Title)))
                {
                    if (++failures >= 3)
                    {
                        Console.WriteLine("::warning::TMDB refresh interrupted. Using saved data for remaining collections.");
                        break;
                    }
                    continue;
                }
                failures = 0;
                var previous = collections[id];
                collections[id] = collection.Parts.DistinctBy(p => p.Id).Select(p => new MemberRow
                {
                    CollectionId = id, CollectionName = collection.Name, MovieTmdbId = p.Id,
                    Title = p.Title!, ReleaseDate = p.ReleaseDate, PosterPath = p.PosterPath,
                    Popularity = p.Popularity, VoteCount = p.VoteCount, VoteAverage = p.VoteAverage,
                    ImdbId = previous.FirstOrDefault(m => m.MovieTmdbId == p.Id)?.ImdbId ?? ""
                }).ToList();
                updated++;
                await Task.Delay(options.SleepMs);
            }
            Console.WriteLine($"Refreshed {updated} collections from TMDB.");
        }

        var members = collections.Values.SelectMany(group => group).ToList();
        Console.WriteLine($"Catalogue: {collections.Count} collections, {members.Count} films.");
        await File.WriteAllTextAsync(path, Csv.BuildMembersCsv(members));
        return members;
    }
}
