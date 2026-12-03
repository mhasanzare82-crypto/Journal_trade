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
    public string TradeType { get; set; } = "Perpetual";
    public decimal EntryPrice { get; set; }
    public decimal ExitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal Margin { get; set; }
    public decimal Leverage { get; set; }
    public decimal EntryFee { get; set; }
    public decimal ExitFee { get; set; }
    public decimal FundingFees { get; set; }
    public decimal RealizedPnl { get; set; }
    public decimal NetRealizedPnl => RealizedPnl - EntryFee - ExitFee - FundingFees;
    public string CloseReason { get; set; } = "";
    public DateTime? ClosedAt { get; set; }
    public string Errors { get; set; } = "";
    public string Experiences { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Attachments { get; set; } = "";

    public decimal CurrentPrice
    {
        get => _currentPrice;
        set { _currentPrice = value; OnPropertyChanged(); }
    }

    public decimal UnrealizedPnl
    {
        get => _unrealizedPnl;
        private set { _unrealizedPnl = value; OnPropertyChanged(); OnPropertyChanged(nameof(TotalPnl)); }
    }

    public decimal TotalPnl => UnrealizedPnl;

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

    // For linear contracts, Quantity must be expressed in base-asset units.
    // Contract multipliers and inverse contracts require exchange contract metadata.
    public void Recalculate()
    {
        if (CurrentPrice <= 0 || EntryPrice <= 0 || Quantity <= 0)
        {
            UnrealizedPnl = 0m;
            return;
        }

        var direction = Side == "فروش" ? -1m : 1m;
        UnrealizedPnl = (CurrentPrice - EntryPrice) * Quantity * direction;
    }

    public void Close(decimal exitPrice, DateTime closedAt, string reason)
    {
        if (exitPrice <= 0) throw new ArgumentOutOfRangeException(nameof(exitPrice));
        if (Status != "باز") throw new InvalidOperationException("Only open trades can be closed.");

        ExitPrice = exitPrice;
        ClosedAt = closedAt;
        CloseReason = reason;
        var direction = Side == "فروش" ? -1m : 1m;
        RealizedPnl = (ExitPrice - EntryPrice) * Quantity * direction;
        Status = "بسته";
        CurrentPrice = exitPrice;
        UnrealizedPnl = 0m;
        OnPropertyChanged(nameof(NetRealizedPnl));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ExitPrice));
        OnPropertyChanged(nameof(ClosedAt));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
