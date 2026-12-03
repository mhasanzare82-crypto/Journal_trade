namespace JournalTrade.Models;

public sealed class MarketQuote
{
    public string Symbol { get; set; } = "";
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    public decimal Price { get; set; }
    public decimal MarkPrice { get; set; }
    public decimal LastPrice { get; set; }
    public decimal IndexPrice { get; set; }
    public decimal FundingRate { get; set; }
    public string PriceKind { get; set; } = "Last";
    public string Currency { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string Status { get; set; } = "Live";
}
