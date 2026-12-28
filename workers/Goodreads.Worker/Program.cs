using MattSite.Core;
using System.Text;

namespace Goodreads.Worker;

internal class Program
{
    static async Task<int> Main()
    {
        try
        {
            var outputBase = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "out";
            var outDir = Path.Combine(outputBase, "books");
            Directory.CreateDirectory(outDir);

            var rss = Env("GOODREADS_RSS_URL");

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            var shelf = await GoodreadsShelf.FetchAsync(http, rss);

            var body = new StringBuilder();
            if (shelf.Books.Count == 0)
            {
                body.AppendLine("""<p class="notice">No books available from Goodreads right now.</p>""");
            }
            else if (shelf.Stale)
                body.AppendLine($"""<p class="notice">Showing my Goodreads shelf from {shelf.FetchedUtc:d MMM yyyy}.</p>""");

            if (shelf.Books.Count > 0)
            {
                body.AppendLine("""
                    <div class="tools" hidden>
                      <output aria-live="polite"></output>
                      <input type="search" placeholder="Find a book or author" aria-label="Find a book or author">
                      <select aria-label="Filter by rating">
                        <option value="">All ratings</option>
                        <option value="5">5 stars</option><option value="4">4 stars</option>
                        <option value="3">3 stars</option><option value="2">2 stars</option>
                        <option value="1">1 star</option><option value="0">Unrated</option>
                      </select>
                    </div>
                    <ul class="books">
                    """);
                foreach (var book in shelf.Books)
                {
                    var cover = string.IsNullOrWhiteSpace(book.Cover) ? "" :
                        $"""<img loading="lazy" src="{Html.E(book.Cover)}" alt="">""";
                    var rating = book.Rating == 0 ? "Unrated" :
                        $"<span aria-label=\"{book.Rating} out of 5 stars\">{new string('★', book.Rating)}{new string('☆', 5 - book.Rating)}</span>";
                    body.AppendLine($"""
                        <li data-rating="{book.Rating}">
                          <a href="{Html.E(book.Link)}" target="_blank" rel="noopener">
                            <div class="cover">{cover}</div>
                            <div><h2>{Html.E(book.Title)}</h2><p>{Html.E(book.Author)}</p>{rating}</div>
                          </a>
                        </li>
                        """);
                }
                body.AppendLine("""
                    </ul>
                    <script>
                      const tools = document.querySelector('.tools');
                      const search = tools.querySelector('input');
                      const rating = tools.querySelector('select');
                      const books = document.querySelectorAll('.books li');
                      tools.hidden = false;
                      function filter() {
                        let count = 0;
                        const query = search.value.trim().toLowerCase();
                        for (const book of books) {
                          book.hidden = !book.textContent.toLowerCase().includes(query)
                            || (rating.value !== '' && book.dataset.rating !== rating.value);
                          if (!book.hidden) count++;
                        }
                        tools.querySelector('output').textContent = count === 0 ? 'No matches'
                          : count === books.length ? 'Latest reads' : `${count} of ${books.length} books`;
                      }
                      tools.addEventListener('input', filter);
                      filter();
                    </script>
                    """);
            }
            const string illustration = """
                <g transform="rotate(-6 60 50)">
                  <path fill="#cc542c" d="M105 68H23a12 12 0 0 0 0 24h82z"/>
                  <path fill="#fff5d9" d="M105 73H24a7 7 0 0 0 0 14h81z"/>
                  <path fill="#285442" d="M20 40h79a14 14 0 0 1 0 28H20z"/>
                  <path fill="#fff5d9" d="M20 45h77a9 9 0 0 1 0 18H20z"/>
                  <path fill="#dba142" d="M96 15H29a12.5 12.5 0 0 0 0 25h67z"/>
                  <path fill="#fff5d9" d="M96 20H30a7.5 7.5 0 0 0 0 15h66z"/>
                  <path fill="#b3441d" d="M65 26h10v24l-5-5-5 5z"/>
                </g>
                """;
            var count = shelf.Books.Count;
            NumberSnapshots.Save(new NumberSnapshots.Reading(
                shelf.Books.Select(b => new NumberSnapshots.Book(b.Author, b.Rating)).ToArray(),
                shelf.FetchedUtc, shelf.Stale));
            var html = Journal.Page("Books", count == 1 ? "1 book" : $"{count} books", illustration, body.ToString());

            var outPath = Path.Combine(outDir, "index.html");
            await File.WriteAllTextAsync(outPath, html, Encoding.UTF8);

            Console.WriteLine($"Goodreads: wrote {outPath} ({shelf.Books.Count} books).");

            // Important: succeed even if Goodreads was blocked (empty list)
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("❌ " + ex);
            return 1;
        }
    }

    private static string Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(v))
            throw new InvalidOperationException($"Missing environment variable: {name}");
        return v;
    }

}
