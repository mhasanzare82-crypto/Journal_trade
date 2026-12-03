using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using JournalTrade.Models;

namespace JournalTrade.Services;

public sealed class MarketDataService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private const string LBankBaseUrl = "https://openapi.lbank.com";
    private const string BiQuoteBaseUrl = "https://biquote.io";

    public async Task<List<MarketQuote>> GetAllAsync(CancellationToken ct)
    {
        var tasks = new[]
        {
            CaptureProviderAsync(GetLBankLinearAsync, ct),
            CaptureProviderAsync(GetBiQuoteAsync, ct)
        };

        var results = await Task.WhenAll(tasks);
        return results.SelectMany(x => x)
            .Where(q => q.Price > 0 && !string.IsNullOrWhiteSpace(q.Symbol))
            .GroupBy(q => (Normalize(q.Symbol), q.Source), StringTupleComparer.Instance)
            .Select(g => g.OrderByDescending(q => q.UpdatedAt).First())
            .OrderBy(q => q.Source)
            .ThenBy(q => q.Symbol)
            .ToList();
    }

    private static async Task<List<MarketQuote>> CaptureProviderAsync(
        Func<CancellationToken, Task<List<MarketQuote>>> fetch, CancellationToken ct)
    {
        try { return await fetch(ct); }
        catch { return []; }
    }

    // LBank's full-ticker endpoint returns the complete linear-contract ticker list.
    // The symbols endpoint is also queried so the catalogue is not dependent on
    // a manually maintained list of popular contracts.
    private static async Task<List<MarketQuote>> GetLBankLinearAsync(CancellationToken ct)
    {
        var symbolsTask = PostLBankAsync("/api/v3/market/symbols", new { category = "linear" }, ct);
        var tickersTask = PostLBankAsync("/api/v3/market/tickers-full", new { category = "linear" }, ct);
        await Task.WhenAll(symbolsTask, tickersTask);

        using var symbolsDocument = symbolsTask.Result;
        using var tickersDocument = tickersTask.Result;
        var symbolMetadata = ReadLBankList(symbolsDocument, "symbol");
        var tickerItems = ReadLBankList(tickersDocument, "s");
        var metadata = symbolMetadata
            .Where(x => ReadString(x, "status").Equals("online", StringComparison.OrdinalIgnoreCase) ||
                        ReadLong(x, "state") == 1)
            .GroupBy(x => Normalize(ReadString(x, "symbol")), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var quotes = new List<MarketQuote>();
        foreach (var item in tickerItems)
        {
            var symbol = ReadString(item, "s");
            var normalized = Normalize(symbol);
            var last = ReadDecimal(item, "c");
            var mark = ReadDecimal(item, "m");
            var index = ReadDecimal(item, "i");
            if (string.IsNullOrWhiteSpace(symbol) || (mark <= 0 && last <= 0))
                continue;

            var hasDetails = metadata.TryGetValue(normalized, out var details);
            var timestamp = ReadLong(item, "t");
            var updatedAt = timestamp > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp).UtcDateTime
                : DateTime.UtcNow;

            var quoteCoin = hasDetails ? ReadString(details, "quoteCoin") : "USDT";
            var displayName = hasDetails ? ReadString(details, "symbolName") : symbol;

            quotes.Add(new MarketQuote
            {
                Symbol = symbol.ToUpperInvariant(),
                Description = string.IsNullOrWhiteSpace(displayName) ? symbol + " Perpetual" : displayName,
                Source = "LBank Perpetual",
                LastPrice = last,
                MarkPrice = mark,
                IndexPrice = index,
                Price = mark > 0 ? mark : last,
                PriceKind = mark > 0 ? "Mark Price" : "Last Price",
                FundingRate = ReadDecimal(item, "f"),
                Currency = string.IsNullOrWhiteSpace(quoteCoin) ? "USDT" : quoteCoin,
                UpdatedAt = updatedAt,
                Status = "Live"
            });
        }

        return quotes;
    }

    private static async Task<JsonDocument> PostLBankAsync(string path, object payload, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LBankBaseUrl + path)
        {
            Content = JsonContent.Create(payload)
        };
        // LBank v3 market endpoints document ex-timestamp as a request header.
        var timestampNs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1_000_000L;
        request.Headers.TryAddWithoutValidation("ex-timestamp", timestampNs.ToString(CultureInfo.InvariantCulture));
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (document.RootElement.TryGetProperty("code", out var code) && code.ToString() != "200")
        {
            document.Dispose();
            throw new InvalidOperationException("LBank returned an unsuccessful market-data response.");
        }
        return document;
    }

    // BiQuote publishes the active instrument catalogue separately from its
    // batched tick endpoint. This removes the old hard-coded seven-symbol list.
    private static async Task<List<MarketQuote>> GetBiQuoteAsync(CancellationToken ct)
    {
        // BiQuote recommends quotedWithinDays=7 for a useful picker catalogue:
        // unlike liveOnly/active lists, it does not disappear when a market closes.
        using var catalogResponse = await Http.GetAsync(
            BiQuoteBaseUrl + "/api/symbols?quotedWithinDays=7", ct);
        catalogResponse.EnsureSuccessStatusCode();
        using var catalogDoc = JsonDocument.Parse(await catalogResponse.Content.ReadAsStringAsync(ct));
        var catalogItems = EnumeratePayload(catalogDoc.RootElement).ToList();

        if (catalogItems.Count == 0)
        {
            using var activeResponse = await Http.GetAsync(BiQuoteBaseUrl + "/api/active", ct);
            activeResponse.EnsureSuccessStatusCode();
            using var activeDoc = JsonDocument.Parse(await activeResponse.Content.ReadAsStringAsync(ct));
            catalogItems = EnumeratePayload(activeDoc.RootElement).Select(x => x.Clone()).ToList();
        }

        var symbolDetails = catalogItems
            .Select(x => new
            {
                Symbol = ReadString(x, "name") is { Length: > 0 } name ? name : ReadString(x, "symbol"),
                Description = ReadString(x, "description")
            })
            .Where(x => !string.IsNullOrWhiteSpace(x.Symbol))
            .GroupBy(x => Normalize(x.Symbol), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var quotes = new List<MarketQuote>();
        foreach (var batch in symbolDetails.Chunk(40))
        {
            var query = string.Join("&", batch.Select(x =>
                "symbols=" + Uri.EscapeDataString(x.Symbol)));
            using var response = await Http.GetAsync(BiQuoteBaseUrl + "/api/latest?" + query, ct);
            if (!response.IsSuccessStatusCode)
                continue;

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var tick in EnumeratePayload(document.RootElement))
            {
                var symbol = ReadString(tick, "symbol");
                if (string.IsNullOrWhiteSpace(symbol))
                    continue;

                var mid = ReadDecimal(tick, "mid");
                var price = mid > 0 ? mid : ReadDecimal(tick, "last");
                if (price <= 0) price = ReadDecimal(tick, "bid");
                if (price <= 0) price = ReadDecimal(tick, "ask");
                if (price <= 0) continue;

                var detail = batch.FirstOrDefault(x =>
                    Normalize(x.Symbol).Equals(Normalize(symbol), StringComparison.OrdinalIgnoreCase));
                var timestampText = ReadString(tick, "timestamp");
                var updatedAt = DateTime.TryParse(timestampText, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
                    ? parsed
                    : DateTime.UtcNow;
                var stale = ReadBoolean(tick, "stale") ||
                            ReadDecimal(tick, "quoteAgeSeconds") > 30m ||
                            DateTime.UtcNow - updatedAt > TimeSpan.FromSeconds(30);
                var marketState = ReadString(tick, "marketState");
                var isClosed = marketState.Equals("closed", StringComparison.OrdinalIgnoreCase);

                quotes.Add(new MarketQuote
                {
                    Symbol = symbol.ToUpperInvariant(),
                    Description = ReadString(tick, "description") is { Length: > 0 } description
                        ? description
                        : detail?.Description ?? symbol,
                    Source = "BiQuote",
                    Price = price,
                    LastPrice = ReadDecimal(tick, "last"),
                    MarkPrice = 0,
                    IndexPrice = 0,
                    PriceKind = mid > 0 ? "Mid Price" : "Last/Bid/Ask",
                    Currency = InferQuoteCurrency(symbol),
                    UpdatedAt = updatedAt,
                    Status = stale || isClosed ? "Closed/Stale — last known price" : "Live"
                });
            }
        }

        return quotes;
    }

    private static IEnumerable<JsonElement> ReadLBankList(JsonDocument document, string symbolField)
    {
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("list", out var list) ||
            list.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unexpected LBank market-data response.");
        return list.EnumerateArray().Where(x => !string.IsNullOrWhiteSpace(ReadString(x, symbolField))).ToArray();
    }

    private static IEnumerable<JsonElement> EnumeratePayload(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray()) yield return item;
            yield break;
        }

        foreach (var property in new[] { "items", "data", "ticks", "results" })
        {
            if (root.TryGetProperty(property, out var nested) && nested.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in nested.EnumerateArray()) yield return item;
                yield break;
            }
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("symbol", out _))
            {
                yield return root;
                yield break;
            }

            // BiQuote /api/latest returns a dictionary keyed by symbol:
            // { "XAUUSD": { "symbol": "XAUUSD", ... }, ... }.
            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object &&
                    property.Value.TryGetProperty("symbol", out _))
                    yield return property.Value;
            }
        }
    }

    private static string ReadString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString();
    }

    private static decimal ReadDecimal(JsonElement element, string property)
    {
        var raw = ReadString(element, property);
        return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0m;
    }

    private static long ReadLong(JsonElement element, string property)
    {
        var raw = ReadString(element, property);
        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0L;
    }

    private static bool ReadBoolean(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return false;
        return value.ValueKind == JsonValueKind.True ||
               (value.ValueKind == JsonValueKind.String &&
                bool.TryParse(value.GetString(), out var parsed) && parsed);
    }

    private static string InferQuoteCurrency(string symbol)
    {
        var value = Normalize(symbol);
        foreach (var quote in new[] { "USDT", "USDC", "USD", "EUR", "BTC", "ETH" })
            if (value.EndsWith(quote, StringComparison.OrdinalIgnoreCase)) return quote;
        return "";
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private sealed class StringTupleComparer : IEqualityComparer<(string, string)>
    {
        public static readonly StringTupleComparer Instance = new();
        public bool Equals((string, string) x, (string, string) y) =>
            StringComparer.Ordinal.Equals(x.Item1, y.Item1) &&
            StringComparer.OrdinalIgnoreCase.Equals(x.Item2, y.Item2);
        public int GetHashCode((string, string) value) =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(value.Item1),
                StringComparer.OrdinalIgnoreCase.GetHashCode(value.Item2));
    }
}
