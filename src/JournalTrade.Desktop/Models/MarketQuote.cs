namespace JournalTrade.Models;
public sealed class MarketQuote
{
    public string Symbol { get; set; } = "";
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    public decimal Price { get; set; }
    public string Currency { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string Status { get; set; } = "Live";
}