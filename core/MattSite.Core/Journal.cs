namespace MattSite.Core;

public static class Journal
{
    public static string Page(string title, string count, string illustration, string content) => $"""
        <!doctype html>
        <html lang="en-GB">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          {Html.PageHead(title == "Books" ? "/books/" : "/fitness/", $"{title} · Matt Durrant",
              title == "Books" ? "What I’ve been reading lately. Search my Goodreads shelf by title or author and filter by my star ratings."
                               : "My running archive, with distances, times and approximate paces for each outing.")}
          <link rel="stylesheet" href="../journal.css">
        </head>
        <body>
          {Html.SiteNavigation(title)}
          <main id="main">
            <header>
              <div><h1>{Html.E(title)}<span>.</span></h1><small class="page-count">{Html.E(count)}</small></div>
              <svg viewBox="0 0 120 100" width="120" aria-hidden="true">{illustration}</svg>
            </header>
            {content}
          </main>
          {Html.SiteFooter}
        </body>
        </html>
        """;
}
