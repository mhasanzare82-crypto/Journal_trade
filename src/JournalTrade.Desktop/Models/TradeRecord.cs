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
    public decimal NetUnrealizedPnl => UnrealizedPnl - EntryFee - ExitFee - FundingFees;

    // Linear-contract calculations. Quantity is interpreted as base-asset units.
    // These values are not valid for inverse contracts or contracts with a non-unit multiplier.
    // Live market notional: recalculated whenever the current quote changes.
    public decimal PositionNotional => CurrentPrice > 0 && Quantity > 0
        ? CurrentPrice * Quantity
        : EntryPrice > 0 && Quantity > 0 ? EntryPrice * Quantity : 0m;
    public decimal EstimatedInitialMargin =>
        Leverage > 0 ? PositionNotional / Leverage : Margin;
    public decimal? UnrealizedPnlPercent =>
        EstimatedInitialMargin > 0 ? UnrealizedPnl / EstimatedInitialMargin * 100m : null;

    public decimal? StopLossRisk
    {
        get
        {
            if (EntryPrice <= 0 || Quantity <= 0 || StopLossPrice <= 0) return null;
            var validStop = Side == "فروش" ? StopLossPrice > EntryPrice : StopLossPrice < EntryPrice;
            return validStop ? Math.Abs(EntryPrice - StopLossPrice) * Quantity : null;
        }
    }

    public decimal? TakeProfitReward
    {
        get
        {
            if (EntryPrice <= 0 || Quantity <= 0 || TakeProfitPrice <= 0) return null;
            var validTarget = Side == "فروش" ? TakeProfitPrice < EntryPrice : TakeProfitPrice > EntryPrice;
            return validTarget ? Math.Abs(TakeProfitPrice - EntryPrice) * Quantity : null;
        }
    }

    public decimal? InitialRiskReward =>
        StopLossRisk is > 0 && TakeProfitReward.HasValue
            ? TakeProfitReward.Value / StopLossRisk.Value
            : null;

    public decimal? StopLossPnl =>
        StopLossRisk.HasValue ? -StopLossRisk.Value : null;

    public decimal? TakeProfitPnl =>
        TakeProfitReward;

    // Live risk/reward distances are measured from the latest valid market price.
    public decimal? CurrentStopLossRisk
    {
        get
        {
            if (CurrentPrice <= 0 || Quantity <= 0 || StopLossPrice <= 0) return null;
            var validStop = Side == "فروش" ? StopLossPrice > CurrentPrice : StopLossPrice < CurrentPrice;
            return validStop ? Math.Abs(CurrentPrice - StopLossPrice) * Quantity : null;
        }
    }

    public decimal? CurrentTakeProfitReward
    {
        get
        {
            if (CurrentPrice <= 0 || Quantity <= 0 || TakeProfitPrice <= 0) return null;
            var validTarget = Side == "فروش" ? TakeProfitPrice < CurrentPrice : TakeProfitPrice > CurrentPrice;
            return validTarget ? Math.Abs(TakeProfitPrice - CurrentPrice) * Quantity : null;
        }
    }

    public decimal? CurrentRiskReward =>
        CurrentStopLossRisk is > 0 && CurrentTakeProfitReward.HasValue
            ? CurrentTakeProfitReward.Value / CurrentStopLossRisk.Value
            : null;

    public DateTime PriceUpdatedAt
    {
        get => _priceUpdatedAt;
        set
        {
            _priceUpdatedAt = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsQuoteFresh));
            OnPropertyChanged(nameof(QuoteStatus));
        }
    }

    public string PriceSource
    {
        get => _priceSource;
        set { _priceSource = value; OnPropertyChanged(); }
    }

    public bool IsQuoteFresh =>
        PriceUpdatedAt != default &&
        DateTime.UtcNow - PriceUpdatedAt.ToUniversalTime() <= TimeSpan.FromSeconds(30);

    public string QuoteStatus => IsQuoteFresh
        ? "قیمت بازار تازه است"
        : "هشدار: قیمت بازار قدیمی یا ناموجود است";

    public void NotifyQuoteFreshness()
    {
        OnPropertyChanged(nameof(IsQuoteFresh));
        OnPropertyChanged(nameof(QuoteStatus));
    }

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
        OnPropertyChanged(nameof(PositionNotional));
        OnPropertyChanged(nameof(EstimatedInitialMargin));
        OnPropertyChanged(nameof(UnrealizedPnlPercent));
        OnPropertyChanged(nameof(StopLossRisk));
        OnPropertyChanged(nameof(TakeProfitReward));
        OnPropertyChanged(nameof(InitialRiskReward));
        OnPropertyChanged(nameof(StopLossPnl));
        OnPropertyChanged(nameof(TakeProfitPnl));
        OnPropertyChanged(nameof(CurrentStopLossRisk));
        OnPropertyChanged(nameof(CurrentTakeProfitReward));
        OnPropertyChanged(nameof(CurrentRiskReward));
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
