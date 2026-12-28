using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Albums.Worker;

public sealed class VinylMatcher
{
    // Strip edition labels at the end, but keep meaningful parentheses and subtitles.
    private static readonly Regex Edition = new(
        @"(?:\s+[-–—:]\s+|\s*[\[(])(?:[^\[\]()]*\b(?:remaster(?:ed)?|deluxe|expanded|anniversary|bonus|reissue|mix/master|special edition|uk version)\b[^\[\]()]*|\d{4} mix)[\])]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NotAlbum = new(
        @"\b(?:singles?|maxi|ep|eps|cds?|dvd|cassette|tape|minidisc|blu ray|vhs|compact disc|promo|remix(?:es)?|tribute|karaoke|medley|compilation|bundle|job lot|various artists|greatest hits|best of|a companion|live|b w)\b");
    private static readonly Regex Incomplete = new(
        @"\b(?:(?:sleeve|cover|jacket|insert|poster|vinyl|disc|record)s? only|(?:no|without|missing) (?:the )?(?:record|disc|vinyl|sleeve|cover|jacket)|(?:outer|inner) (?:sleeve|cover) and (?:outer|inner) (?:sleeve|cover)|replacement (?:cover|sleeve)|empty sleeve|wall art|framed|slipmat)\b");
    private static readonly Regex AlbumFormat = new(@"\b(?:album|(?:[2-9]\s*x?\s*|double |d)?lps?)\b");
    private static readonly Regex SingleFormat = new("""\b(?:10|12)\s*(?:"|''|”|″|[- ]?in(?:ch)?\b)|\b45\s*rpm\b|\b(?:vinyl|record)\s+12\b""");
    private static readonly Regex SevenInch = new("""\b7\s*(?:"|''|”|″|[- ]?in(?:ch)?\b)""");

    private readonly Regex? identity;

    public static string BaseTitle(string title)
    {
        var result = title.Trim();
        while (Edition.IsMatch(result))
        {
            var shorter = Edition.Replace(result, "").Trim();
            if (shorter.Length == 0) break;
            result = shorter;
        }
        return result;
    }

    public VinylMatcher(string artistName, string albumName)
    {
        var artist = WithoutArticle(Normalize(artistName));
        var album = Normalize(BaseTitle(albumName));
        if (artist.Length == 0 || album.Length == 0) return;

        // Require separate phrases: "Curtis Mayfield" by itself cannot also
        // supply the title "Curtis". Allow format descriptors between them.
        const string gap = @" (?:(?:the|vinyl|lp|album|record|uk|original|sealed|new|black|double|2lp|2xlp) ){0,5}";
        var a = Regex.Escape(artist);
        var t = Regex.Escape(album);
        if (artist == WithoutArticle(album))
        {
            // A single mention could be any album by the artist. Anchoring
            // also prevents "Lone Justice - Lone Justice" matching "Justice".
            identity = new Regex($@"^(?:(?:the|new|sealed|rare|vinyl|lp|ex|vg|nm|mint) )*{a}{gap}(?:{a}|self titled|selftitled|eponymous|s t|debut album)\b");
        }
        else if (album.Split(' ').Length >= 3 && $" {album} ".Contains($" {artist} "))
        {
            // e.g. The Freewheelin' Bob Dylan
            identity = new Regex($@"\b{t}\b");
        }
        else
        {
            var title = album.StartsWith("the ", StringComparison.Ordinal) ? $"(?:the )?{Regex.Escape(album[4..])}" : t;
            identity = new Regex($@"\b(?:{a}{gap}{title}|{title}{gap}{a})\b");
        }
    }

    public bool Matches(string? listingTitle)
    {
        if (identity == null || string.IsNullOrWhiteSpace(listingTitle)) return false;
        var raw = WebUtility.HtmlDecode(listingTitle).ToLowerInvariant();
        var text = Normalize(raw);
        if (Incomplete.IsMatch(text.Replace("record and sleeve only", "record and sleeve")) || SevenInch.IsMatch(raw)) return false;
        var lp = AlbumFormat.IsMatch(text);
        if (!lp && (!Regex.IsMatch(text, @"\bvinyl\b") || SingleFormat.IsMatch(raw))) return false;

        var match = identity.Match(text);
        if (!match.Success) return false;
        // A slash directly after the album often introduces a second title.
        // Keep slashes within artist names (AC/DC) and grading (VG/VG).
        foreach (Match slash in Regex.Matches(raw, @"/\s*\p{L}"))
        {
            var before = Normalize(raw[..slash.Index]);
            if (before.Length == match.Index + match.Length && identity.IsMatch(before)) return false;
        }
        // Only check descriptors outside the matched title: a real album may
        // itself be called "Greatest Hits" or include the word "Remixes".
        return !NotAlbum.IsMatch(text.Remove(match.Index, match.Length));
    }

    private static string WithoutArticle(string text) => text.StartsWith("the ", StringComparison.Ordinal) ? text[4..] : text;

    internal static string Normalize(string value)
    {
        var text = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        text = Regex.Replace(text, @"\p{Mn}|['’‘`]", "");
        text = Regex.Replace(text, @"(?<=\p{L})\.(?=\p{L}\b)", "");
        return Regex.Replace(text.Replace("&", " and "), @"[^\p{L}\p{Nd}]+", " ").Trim();
    }
}
