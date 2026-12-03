using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JournalTrade.Models;

public sealed class TradeRecord : INotifyPropertyChanged
{
    private decimal _currentPrice;
    private decimal _unrealizedPnl;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Symbol { get; set; } = "";
    public string Side { get; set; } = "خرید";
    public decimal EntryPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal Margin { get; set; }
    public decimal Leverage { get; set; }
    public decimal CurrentPrice { get => _currentPrice; set { _currentPrice = value; OnPropertyChanged(); } }
    public decimal UnrealizedPnl { get => _unrealizedPnl; private set { _unrealizedPnl = value; OnPropertyChanged(); } }
    public decimal TakeProfitPrice { get; set; }
    public decimal StopLossPrice { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "باز";

    public void Recalculate()
    {
        var difference = CurrentPrice - EntryPrice;
        UnrealizedPnl = (Side == "فروش" ? -difference : difference) * Quantity;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
