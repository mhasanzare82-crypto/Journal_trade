using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JournalTrade.Models;

public sealed class TradeRecord : INotifyPropertyChanged
{
    private decimal _currentPrice;
    private decimal _unrealizedPnl;
    private DateTime _priceUpdatedAt;
    private string _priceSource = "";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Symbol { get; set; } = "";
    public string Side { get; set; } = "خرید";
    public decimal EntryPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal Margin { get; set; }
    public decimal Leverage { get; set; }

    public decimal CurrentPrice
    {
        get => _currentPrice;
        set { _currentPrice = value; OnPropertyChanged(); }
    }

    public decimal UnrealizedPnl
    {
        get => _unrealizedPnl;
        private set { _unrealizedPnl = value; OnPropertyChanged(); }
    }

    public DateTime PriceUpdatedAt
    {
        get => _priceUpdatedAt;
        set { _priceUpdatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsQuoteFresh)); }
    }

    public string PriceSource
    {
        get => _priceSource;
        set { _priceSource = value; OnPropertyChanged(); }
    }

    public bool IsQuoteFresh =>
        PriceUpdatedAt != default &&
        DateTime.UtcNow - PriceUpdatedAt.ToUniversalTime() <= TimeSpan.FromSeconds(30);

    public decimal TakeProfitPrice { get; set; }
    public decimal StopLossPrice { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "باز";

    // Linear-contract PnL assumes Quantity is expressed in the contract's base-asset units.
    // Contract multipliers and inverse-contract settlement require contract metadata and are
    // deliberately not guessed here.
    public void Recalculate()
    {
        if (CurrentPrice <= 0 || EntryPrice <= 0 || Quantity <= 0)
        {
            UnrealizedPnl = 0m;
            return;
        }

        var priceDifference = CurrentPrice - EntryPrice;
        var direction = Side == "فروش" ? -1m : 1m;
        UnrealizedPnl = priceDifference * Quantity * direction;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
