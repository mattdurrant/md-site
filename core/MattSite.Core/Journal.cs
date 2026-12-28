namespace MattSite.Core;

public static class Journal
{
    public static string Page(string title, string count, string illustration, string content) => $"""
        <!doctype html>
        <html lang="en-GB">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>{Html.E(title)} · Matt Durrant</title>
          <script src="/theme.js"></script>
          <link rel="stylesheet" href="/theme.css">
          <link rel="stylesheet" href="../journal.css">
        </head>
        <body>
          {Html.SiteNavigation(title)}
          <main>
            <header>
              <div><h1>{Html.E(title)}<span>.</span></h1><small class="page-count">{Html.E(count)}</small></div>
              <svg viewBox="0 0 120 100" width="120" aria-hidden="true">{illustration}</svg>
            </header>
            {content}
          </main>
        </body>
        </html>
        """;
}
