using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using JournalTrade.Models;

namespace JournalTrade.Services;

public sealed class MarketDataService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly string[] BiQuoteSymbols =
        ["BTCUSD", "ETHUSD", "XAUUSD", "EURUSD", "GBPUSD", "US30", "NAS100"];

    public async Task<List<MarketQuote>> GetAllAsync(CancellationToken ct)
    {
        var results = new List<MarketQuote>();

        try
        {
            results.AddRange(await GetLBankLinearAsync(ct));
        }
        catch
        {
            // Keep the second provider available if LBank is temporarily unreachable.
        }

        try
        {
            results.AddRange(await GetBiQuoteAsync(ct));
        }
        catch
        {
            // Provider failures are isolated; valid quotes from the other provider survive.
        }

        return results
            .GroupBy(q => (Normalize(q.Symbol), q.Source), StringTupleComparer.Instance)
            .Select(g => g.OrderByDescending(q => q.UpdatedAt).First())
            .OrderBy(q => q.Source)
            .ThenBy(q => q.Symbol)
            .ToList();
    }

    private static async Task<List<MarketQuote>> GetLBankLinearAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://openapi.lbank.com/api/v3/market/tickers-full")
        {
            Content = JsonContent.Create(new { category = "linear" })
        };

        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;

        if (root.TryGetProperty("code", out var code) &&
            code.ToString() != "200")
            throw new InvalidOperationException("LBank linear market API returned an unsuccessful response.");

        if (!root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("list", out var list) ||
            list.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unexpected LBank linear ticker response.");

        var quotes = new List<MarketQuote>();
        foreach (var item in list.EnumerateArray())
        {
            var symbol = ReadString(item, "s");
            var last = ReadDecimal(item, "c");
            var mark = ReadDecimal(item, "m");
            var index = ReadDecimal(item, "i");
            if (string.IsNullOrWhiteSpace(symbol) || (mark <= 0 && last <= 0))
                continue;

            var timestamp = ReadLong(item, "t");
            var updatedAt = timestamp > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp).UtcDateTime
                : DateTime.UtcNow;

            quotes.Add(new MarketQuote
            {
                Symbol = symbol.ToUpperInvariant(),
                Description = symbol.ToUpperInvariant() + " Perpetual",
                Source = "LBank Perpetual",
                LastPrice = last,
                MarkPrice = mark,
                IndexPrice = index,
                Price = mark > 0 ? mark : last,
                PriceKind = mark > 0 ? "Mark Price" : "Last Price",
                FundingRate = ReadDecimal(item, "f"),
                Currency = "USDT",
                UpdatedAt = updatedAt,
                Status = "Live"
            });
        }

        return quotes;
    }

    private static async Task<List<MarketQuote>> GetBiQuoteAsync(CancellationToken ct)
    {
        var url = "https://biquote.io/api/latest?" +
                  string.Join("&", BiQuoteSymbols.Select(s => "symbols=" + Uri.EscapeDataString(s)));

        using var response = await Http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unexpected BiQuote response.");

        var quotes = new List<MarketQuote>();
        foreach (var item in root.EnumerateArray())
        {
            var symbol = ReadString(item, "symbol");
            if (string.IsNullOrWhiteSpace(symbol))
                continue;

            var description = ReadString(item, "description");
            var price = ReadDecimal(item, "mid");
            if (price <= 0) price = ReadDecimal(item, "last");
            if (price <= 0) price = ReadDecimal(item, "bid");
            if (price <= 0) continue;

            var state = ReadString(item, "marketState");
            var isClosed = state.Equals("closed", StringComparison.OrdinalIgnoreCase);

            quotes.Add(new MarketQuote
            {
                Symbol = symbol.ToUpperInvariant(),
                Description = string.IsNullOrWhiteSpace(description) ? symbol : description,
                Source = "BiQuote",
                Price = price,
                LastPrice = price,
                PriceKind = "BiQuote",
                Currency = symbol.EndsWith("USD", StringComparison.OrdinalIgnoreCase) ? "USD" : "",
                UpdatedAt = DateTime.UtcNow,
                Status = isClosed ? "Closed — last known price" : "Live"
            });
        }

        return quotes;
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
