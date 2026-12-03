using System.Net.Http;
using System.Text.Json;
using JournalTrade.Models;

namespace JournalTrade.Services;

public sealed class MarketDataService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly string[] BiQuoteSymbols = ["BTCUSD", "ETHUSD", "XAUUSD", "EURUSD", "GBPUSD", "US30", "NAS100"];

    public async Task<List<MarketQuote>> GetAllAsync(CancellationToken ct)
    {
        var results = new List<MarketQuote>();
        var tasks = new[] { GetLBankAsync(ct), GetBiQuoteAsync(ct) };
        foreach (var task in tasks)
        {
            try { results.AddRange(await task); }
            catch { /* Each provider fails independently; retain results from the other provider. */ }
        }
        return results.OrderBy(x => x.Source).ThenBy(x => x.Symbol).ToList();
    }

    private static async Task<List<MarketQuote>> GetLBankAsync(CancellationToken ct)
    {
        using var response = await Http.GetAsync("https://api.lbank.info/v2/ticker/24hr.do?symbol=all", ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.TryGetProperty("result", out var ok) && ok.ToString().Equals("false", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("LBank returned an unsuccessful response.");
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unexpected LBank response.");
        var list = new List<MarketQuote>();
        foreach (var item in data.EnumerateArray())
        {
            if (!item.TryGetProperty("ticker", out var ticker) || !ticker.TryGetProperty("latest", out var price) ||
                !decimal.TryParse(price.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var value)) continue;
            var symbol = item.TryGetProperty("symbol", out var s) ? s.GetString() ?? "" : "";
            list.Add(new MarketQuote { Symbol = symbol.ToUpperInvariant(), Description = symbol.ToUpperInvariant(),
                Source = "LBank", Price = value, Currency = "USDT", UpdatedAt = DateTime.Now });
        }
        return list;
    }

    private static async Task<List<MarketQuote>> GetBiQuoteAsync(CancellationToken ct)
    {
        var url = "https://biquote.io/api/latest?" + string.Join("&", BiQuoteSymbols.Select(s => "symbols=" + Uri.EscapeDataString(s)));
        using var response = await Http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array) throw new InvalidOperationException("Unexpected BiQuote response.");
        var list = new List<MarketQuote>();
        foreach (var item in root.EnumerateArray())
        {
            var symbol = item.TryGetProperty("symbol", out var s) ? s.GetString() ?? "" : "";
            var description = item.TryGetProperty("description", out var d) ? d.GetString() ?? symbol : symbol;
            decimal? price = null;
            foreach (var field in new[] { "mid", "last", "bid" })
                if (item.TryGetProperty(field, out var p) && decimal.TryParse(p.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0) { price = v; break; }
            if (price is null) continue;
            var state = item.TryGetProperty("marketState", out var ms) ? ms.GetString() ?? "unknown" : "unknown";
            list.Add(new MarketQuote { Symbol = symbol, Description = description, Source = "BiQuote", Price = price.Value,
                Currency = symbol.EndsWith("USD", StringComparison.OrdinalIgnoreCase) ? "USD" : "",
                UpdatedAt = DateTime.Now, Status = state.Equals("closed", StringComparison.OrdinalIgnoreCase) ? "Market closed — last price" : "Live" });
        }
        return list;
    }
}