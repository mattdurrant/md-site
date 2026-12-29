using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Albums.Worker;

public static class EbayApi
{
    // Result model
    public sealed record EbayItem(
        string ItemId,
        string Title,
        string WebUrl,
        string? ImageUrl,
        string Currency,
        decimal Price,           // current bid (if auction) else listing price
        decimal Shipping,        // explicitly quoted, including free delivery
        decimal Total,           // Price + Shipping (same currency)
        DateTime? EndTimeUtc,    // auction end time if available
        string? SellerUsername,
        string[] BuyingOptions,  // e.g., ["AUCTION"] or ["FIXED_PRICE"]
        string? LocationCountry  // ISO 3166-1 alpha-2, e.g. "GB", "DE" — from itemLocation.country
    );

    // ---- OAuth: client-credentials ----
    public static async Task<string> GetAppAccessTokenAsync(HttpClient http, string clientId, string clientSecret)
    {
        var tokenUrl = "https://api.ebay.com/identity/v1/oauth2/token";
        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{clientId}:{clientSecret}"));

        using var req = new HttpRequestMessage(HttpMethod.Post, tokenUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["scope"] = "https://api.ebay.com/oauth/api_scope"
        });

        var res = await http.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"eBay OAuth failed: {(int)res.StatusCode} {res.ReasonPhrase}\n{body}");

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("access_token", out var at))
            throw new InvalidOperationException("eBay OAuth response missing access_token.");
        return at.GetString()!;
    }

    // ---- Search AUCTION or FIXED_PRICE; we post-filter by Total ≤ maxPriceGbp ----
    public static async IAsyncEnumerable<EbayItem> SearchAuctionsAsync(
        HttpClient http,
        string accessToken,
        string marketplaceId,         // e.g., "EBAY_GB"
        string deliveryCountry,       // e.g., "GB"
        string query,                 // e.g., "<artist> <album> vinyl"
        decimal maxPriceGbp = 30m,
        int limitPerPage = 50,
        int maxPages = 3,
        Action<string>? log = null,
        string? deliveryPostcode = null)
    {
        // Keep server-side filter broad; rely on client-side Total filter
        var filter = $"buyingOptions:{{AUCTION|FIXED_PRICE}},deliveryCountry:{deliveryCountry}";
        string? location = null;
        if (!string.IsNullOrWhiteSpace(deliveryPostcode))
        {
            var postcode = deliveryPostcode.Replace(" ", "").ToUpperInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(postcode, @"\A[A-Z0-9]{5,7}\z"))
                throw new ArgumentException("Invalid delivery postcode.");
            filter += $",deliveryPostalCode:{postcode}";
            location = $"country={deliveryCountry},zip={postcode}";
        }
        var baseUrl = "https://api.ebay.com/buy/browse/v1/item_summary/search";

        int offset = 0;
        int pages = 0;

        while (pages < maxPages)
        {
            // Limit to Vinyl/Records category (176985) + your query
            const string vinylCategory = "176985";

            // Keep only 12" (and 10") records via aspect_filter (Record Size)
            var allowedSizes = new[] { "12\"", "10\"" }; // change if you ever want to include 7"
            var sizesJoined = string.Join('|', allowedSizes.Select(s => s.Replace("\"", "%22"))); // 12%22, 10%22
            var aspect = $"categoryId:{vinylCategory},Record Size:{{{sizesJoined}}}";

            var url = $"{baseUrl}"
                    + $"?q={Uri.EscapeDataString(query)}"
                    + $"&category_ids={vinylCategory}"
                    + $"&aspect_filter={aspect}" // eBay Browse supports aspect_filter with categoryId + aspect. 
                    + $"&limit={limitPerPage}"
                    + $"&offset={offset}"
                    + $"&filter={Uri.EscapeDataString(filter)}";


            async Task<HttpResponseMessage> SearchAsync()
            {
                for (int attempt = 0; ; attempt++)
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                    req.Headers.Add("X-EBAY-C-MARKETPLACE-ID", marketplaceId);
                    if (location != null)
                        req.Headers.Add("X-EBAY-C-ENDUSERCTX", $"contextualLocation={Uri.EscapeDataString(location)}");
                    var response = await http.SendAsync(req);
                    if ((int)response.StatusCode != 429 || attempt > 0) return response;
                    var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    response.Dispose();
                    await Task.Delay(delay);
                }
            }
            using var res = await SearchAsync();

            var json = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException($"eBay search failed: {(int)res.StatusCode}");

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            // eBay may return 200 while ignoring invalid filters or a delivery postcode.
            if (root.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array &&
                warnings.EnumerateArray().Any(w => GetInt(w, "errorId") is 12002 or 12015))
                throw new InvalidOperationException("eBay could not apply the requested delivery filters.");

            int returnedCount = 0;

            if (root.TryGetProperty("itemSummaries", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                returnedCount = items.GetArrayLength();

                foreach (var it in items.EnumerateArray())
                {
                    var itemId = GetString(it, "itemId") ?? "";
                    var title = GetString(it, "title") ?? "";
                    var urlWeb = GetString(it, "itemWebUrl") ?? "";

                    string? imageUrl = null;
                    if (it.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object)
                        imageUrl = GetString(img, "imageUrl");

                    // Prefer currentBidPrice for auctions; fallback to price
                    var priceAmt = GetAmountFromChild(it, "currentBidPrice")
                                   ?? GetAmountFromChild(it, "price");
                    if (priceAmt is not { Currency: "GBP", Value: > 0 } || !urlWeb.StartsWith("https://")) continue;
                    if (GetShippingAmount(it) is not decimal postage) continue;
                    decimal totalCost = priceAmt.Value + postage;
                    if (totalCost > maxPriceGbp) continue;

                    DateTime? endUtc = GetDateTime(it, "itemEndDate");

                    string? seller = null;
                    if (it.TryGetProperty("seller", out var sellerObj) && sellerObj.ValueKind == JsonValueKind.Object)
                        seller = GetString(sellerObj, "username");

                    // buyingOptions is an array of strings
                    var buying = Array.Empty<string>();
                    if (it.TryGetProperty("buyingOptions", out var bo) && bo.ValueKind == JsonValueKind.Array)
                        buying = bo.EnumerateArray().Select(x => x.GetString() ?? "").Where(s => s.Length > 0).ToArray();

                    string? locationCountry = null;
                    if (it.TryGetProperty("itemLocation", out var loc) && loc.ValueKind == JsonValueKind.Object)
                        locationCountry = GetString(loc, "country");

                    yield return new EbayItem(
                        ItemId: itemId,
                        Title: title,
                        WebUrl: urlWeb,
                        ImageUrl: imageUrl,
                        Currency: priceAmt.Currency,
                        Price: priceAmt.Value,
                        Shipping: postage,
                        Total: totalCost,
                        EndTimeUtc: endUtc,
                        SellerUsername: seller,
                        BuyingOptions: buying,
                        LocationCountry: locationCountry
                    );
                }
            }

            // pagination
            int totalCount = GetInt(root, "total") ?? 0;
            offset += limitPerPage;
            pages++;

            log?.Invoke($"   eBay page {pages}: got {returnedCount} / total ≈ {totalCount}");

            if (offset >= totalCount) break;
        }
    }

    // ----- helpers -----
    private sealed record Amount(string Currency, decimal Value);

    private static Amount? GetAmount(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        var currency = GetString(el, "currency");
        if (currency != null && decimal.TryParse(GetString(el, "value"), System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture, out var v)) return new Amount(currency, v);
        return null;
    }

    private static Amount? GetAmountFromChild(JsonElement parent, string childName)
    {
        if (parent.TryGetProperty(childName, out var child))
            return GetAmount(child);
        return null;
    }

    private static decimal? GetShippingAmount(JsonElement it)
    {
        if (!it.TryGetProperty("shippingOptions", out var opts) || opts.ValueKind != JsonValueKind.Array) return null;
        decimal? cheapest = null;
        foreach (var option in opts.EnumerateArray())
        {
            if (option.ValueKind != JsonValueKind.Object ||
                GetString(option, "type") is "PICKUP" or "LOCAL_PICKUP" ||
                GetAmountFromChild(option, "shippingCost") is not { Currency: "GBP", Value: >= 0 } cost) continue;
            if (cheapest == null || cost.Value < cheapest) cheapest = cost.Value;
        }
        return cheapest;
    }

    private static string? GetString(JsonElement obj, string name)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var p))
        {
            if (p.ValueKind == JsonValueKind.String) return p.GetString();
            if (p.ValueKind == JsonValueKind.Number) return p.ToString();
        }
        return null;
    }

    private static DateTime? GetDateTime(JsonElement obj, string name)
    {
        var s = GetString(obj, name);
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var dt)) return dt.UtcDateTime;
        return null;
    }

    private static int? GetInt(JsonElement obj, string name)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number)
            return p.TryGetInt32(out var n) ? n : (int?)null;
        return null;
    }
}
