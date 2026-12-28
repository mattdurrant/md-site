using System.Text;

namespace MattSite.Core;

public static class Html
{
    public const string Origin = "https://mattdurrant.com";
    public static string PageHead(string path, string title, string description)
    {
        var section = path.Split('/')[1];
        var image = section is "" or "404.html" ? "home" : section;
        var url = E(Origin + path);
        var indexing = path == "/404.html" ? """<meta name="robots" content="noindex">"""
            : $"""<link rel="canonical" href="{url}">""";
        return $"""
            <title>{E(title)}</title>
            <meta name="description" content="{E(description)}">
            {indexing}
            <meta property="og:type" content="website">
            <meta property="og:site_name" content="Matt Durrant">
            <meta property="og:url" content="{url}">
            <meta property="og:title" content="{E(title)}">
            <meta property="og:description" content="{E(description)}">
            <meta property="og:image" content="{Origin}/share/{image}.png">
            <meta property="og:image:width" content="1200">
            <meta property="og:image:height" content="630">
            <meta name="twitter:card" content="summary_large_image">
            <link rel="icon" type="image/png" sizes="32x32" href="/favicon.png">
            <link rel="icon" type="image/svg+xml" href="/favicon.svg">
            <link rel="apple-touch-icon" sizes="180x180" href="/apple-touch-icon.png">
            <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
            <script src="/theme.js"></script>
            <link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=DM+Sans:wght@400;600;700&amp;family=Fraunces:opsz,wght@9..144,650&amp;display=swap">
            <link rel="stylesheet" href="/theme.css">
            """;
    }

    public const string SiteFooter = """
        <footer class="site-footer">
          <a href="/">Matt Durrant</a>
          <a href="/#contact">Say hello</a>
          <a href="#top">Back to top ↑</a>
        </footer>
        """;

    public static string SiteNavigation(string section)
    {
        string Current(string name) => section == name ? " aria-current=\"location\"" : "";
        string Link(string name, string path) => $"""<a href="{path}"{Current(name)}>{name}</a>""";

        return $"""
            <a class="skip" href="#main">Skip to content</a>
            <nav class="site-nav" aria-label="Main">
              <a class="brand" href="/"{Current("Home")}>
                <svg viewBox="0 0 80 50" width="54" aria-hidden="true">
                  <path fill="#ce5329" d="M19 35a21 21 0 0 1 42 0Z"/>
                  <g fill="none" stroke-linecap="round" stroke-width="3">
                    <path stroke="#ce5329" d="M40 2v6M23 6l3 6M11 17l5 4M4 30l7 1M57 6l-3 6M69 17l-5 4M76 30l-7 1"/>
                    <path stroke="var(--pine)" d="M3 36h74M14 42h52M29 48h22"/>
                  </g>
                </svg>
                Matt Durrant
              </a>
              <button hidden type="button" aria-expanded="false" aria-controls="site-links">Menu</button>
              <div id="site-links">
                {Link("Photos", "/photos/")}
                {Link("Albums", "/albums/")}
                {Link("Vinyl", "/ebay/")}
                {Link("Books", "/books/")}
                {Link("Running", "/fitness/")}
                {Link("Films", "/thesequelcommittee/")}
                {Link("Numbers", "/numbers/")}
                <a class="contact" href="/#contact">Say hello ↗</a>
              </div>
            </nav>
            """;
    }

    public static string Page(string title, string body)
    => Page(title, body, navHtml: null, showTitle: true);

    public static string BackHomeNav() => @"
<nav class=""back-nav""><a href=""/"">← Home</a></nav>
<style>
.back-nav{margin:6px 0 16px}
.back-nav a{text-decoration:none}
</style>";

    public static string Page(string title, string body, string? navHtml, bool showTitle)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html><meta charset=\"utf-8\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine("<link rel=\"stylesheet\" href=\"/styles.css\">");
        sb.AppendLine("<link rel=\"stylesheet\" href=\"/albums.css\">");
        sb.AppendLine("<title>" + E(string.IsNullOrWhiteSpace(title) ? " " : title) + "</title>");
        sb.AppendLine("<main class=\"container\">");

        // NEW: top nav position
        if (navHtml is not null && navHtml.Length > 0)
            sb.Append(navHtml);

        if (showTitle && !string.IsNullOrWhiteSpace(title))
            sb.AppendLine("<h1>" + E(title) + "</h1>");

        // Default nav only if navHtml is null (explicit empty string suppresses)
        if (navHtml is null)
            sb.Append(DefaultNav());

        sb.Append(body);
        sb.Append("</main>");
        return sb.ToString();
    }

    // (keep your existing DefaultNav() and E(...) helpers)


    private static string DefaultNav() => @"
        <nav class=""top-nav"">
          <a href=""/"">Home</a>
          <span>·</span>
          <a href=""/albums/"">Albums</a>
          <span>·</span>
          <a href=""/ebay/"">eBay</a>
          <span>·</span>
          <a href=""/photos/"">Photos</a>
          <span>·</span>
          <a href=""/books/"">Books</a>
          <span>·</span>
          <a href=""/fitness/"">Fitness</a>
        </nav>";


    public static string Page(string title, string bodyHtml, string? navHtml = null)
    {
        var sb = new StringBuilder();
        sb.Append(@"<!doctype html><html lang=""en""><head><meta charset=""utf-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1"">
            <title>").Append(E(title)).Append(@"</title>
            <link rel=""stylesheet"" type=""text/css"" href=""https://www.mattdurrant.com/styles.css"">
            <link rel=""stylesheet"" type=""text/css"" href=""https://www.mattdurrant.com/albums.css"">
            </head><body class=""albums-page""><div class=""container"">
            <header>
              <div class=""site-nav""><a href=""https://www.mattdurrant.com/"">← Home</a></div>
              <h1>").Append(E(title)).Append(@"</h1>");

        sb.Append(!string.IsNullOrWhiteSpace(navHtml) ? navHtml : DefaultNav());

        sb.Append("</header><main>").Append(bodyHtml).Append("</main>");
        sb.Append(@"<div class=""footer"">Last updated: ")
          .Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'"))
          .Append("</div></div></body></html>");
        return sb.ToString();
    }

 

    public static string E(string s) => s
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    public static class UkDate
    {
        public static string D(DateTime dt) => dt.ToString("dd/MM/yyyy");
        public static string Dm(DateTime dt) => dt.ToString("dd/MM/yyyy HH:mm");
        public static string? D(DateTime? dt) => dt is null ? null : D(dt.Value);
        public static string? Dm(DateTime? dt) => dt is null ? null : Dm(dt.Value);
    }
}
