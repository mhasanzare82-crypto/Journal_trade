namespace JournalTrade.Models;

public sealed class TradeRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Symbol { get; set; } = "";
    public string Side { get; set; } = "خرید";
    public decimal EntryPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal Margin { get; set; }
    public decimal Leverage { get; set; }
    public decimal CurrentPrice { get; set; }
    public decimal UnrealizedPnl { get; private set; }
    public decimal TakeProfitPrice { get; set; }
    public decimal StopLossPrice { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "باز";

    public void Recalculate()
    {
        var difference = CurrentPrice - EntryPrice;
        UnrealizedPnl = (Side == "فروش" ? -difference : difference) * Quantity;
    }
}
