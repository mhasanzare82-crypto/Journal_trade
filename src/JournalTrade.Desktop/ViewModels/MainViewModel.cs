using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using JournalTrade.Models;
using JournalTrade.Services;

namespace JournalTrade.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly MarketDataService _service = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(60) };
    private bool _loading;
    private string _status = "در حال دریافت قیمت‌ها...";
    private string _search = "";

    private string _dailyTargetUsd = "100";
    private string _dailyActualUsd = "0";
    private string _weeklyTargetUsd = "500";
    private string _weeklyActualUsd = "0";
    private string _monthlyTargetUsd = "2000";
    private string _monthlyActualUsd = "0";

    public string DailyTargetUsd { get => _dailyTargetUsd; set { _dailyTargetUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(DailyPerformancePercent)); } }
    public string DailyActualUsd { get => _dailyActualUsd; set { _dailyActualUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(DailyPerformancePercent)); } }
    public string WeeklyTargetUsd { get => _weeklyTargetUsd; set { _weeklyTargetUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(WeeklyPerformancePercent)); } }
    public string WeeklyActualUsd { get => _weeklyActualUsd; set { _weeklyActualUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(WeeklyPerformancePercent)); } }
    public string MonthlyTargetUsd { get => _monthlyTargetUsd; set { _monthlyTargetUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(MonthlyPerformancePercent)); } }
    public string MonthlyActualUsd { get => _monthlyActualUsd; set { _monthlyActualUsd = value; OnPropertyChanged(); OnPropertyChanged(nameof(MonthlyPerformancePercent)); } }

    public string DailyPerformancePercent => CalculatePerformancePercent(DailyTargetUsd, DailyActualUsd);
    public string WeeklyPerformancePercent => CalculatePerformancePercent(WeeklyTargetUsd, WeeklyActualUsd);
    public string MonthlyPerformancePercent => CalculatePerformancePercent(MonthlyTargetUsd, MonthlyActualUsd);

    private static string CalculatePerformancePercent(string targetText, string actualText)
    {
        if (!TryParseAmount(targetText, out var target) || target <= 0 ||
            !TryParseAmount(actualText, out var actual))
            return "—";
        return $"{actual / target * 100m:N2}٪";
    }

    private static bool TryParseAmount(string value, out decimal amount) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) ||
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);

    private DateTime? _statisticsStartDate = DateTime.Today;
    private DateTime? _statisticsEndDate = DateTime.Today;
    public DateTime? StatisticsStartDate
    {
        get => _statisticsStartDate;
        set { _statisticsStartDate = value; OnPropertyChanged(); }
    }
    public DateTime? StatisticsEndDate
    {
        get => _statisticsEndDate;
        set { _statisticsEndDate = value; OnPropertyChanged(); }
    }


    public bool IsTradesListVisible { get; private set; } = true;
    public bool IsNewTradePageVisible { get; private set; }
    public ICommand ShowNewTradeCommand { get; }
    public ICommand BackToTradesCommand { get; }

    public string TakeProfitPrice { get; set; } = string.Empty;
    public string StopLossPrice { get; set; } = string.Empty;
    public string LiquidationPercent { get; set; } = string.Empty;
    public string LiquidationPrice { get; set; } = string.Empty;
    public string StopLossUsd { get; set; } = string.Empty;
    public string StopLossPercent { get; set; } = string.Empty;
    public string TakeProfitUsd { get; set; } = string.Empty;
    public string TakeProfitPercent { get; set; } = string.Empty;
    public string TotalPnl { get; set; } = string.Empty;
    public string LiveRiskReward { get; set; } = string.Empty;
    public string InitialRiskReward { get; set; } = string.Empty;
    public string CurrentRiskReward { get; set; } = string.Empty;
    public string Volume { get; set; } = string.Empty;
    public string CurrentPrice { get; set; } = string.Empty;
    public string EntryPrice { get; set; } = string.Empty;
    public string Margin { get; set; } = string.Empty;
    public string Leverage { get; set; } = string.Empty;

    public ObservableCollection<MarketQuote> Quotes { get; } = new();
    public ICollectionView FilteredQuotes { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Status { get => _status; private set { _status = value; OnPropertyChanged(); } }
    public string Search { get => _search; set { _search = value; FilteredQuotes.Refresh(); OnPropertyChanged(); } }
    public ICommand RefreshCommand { get; }
    public MainViewModel()
    {
        FilteredQuotes = CollectionViewSource.GetDefaultView(Quotes);
        FilteredQuotes.Filter = o => o is MarketQuote q && (string.IsNullOrWhiteSpace(Search) ||
            q.Symbol.Contains(Search, StringComparison.OrdinalIgnoreCase) || q.Description.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
            q.Source.Contains(Search, StringComparison.OrdinalIgnoreCase));
        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => !_loading);
        ShowNewTradeCommand = new RelayCommand(_ => SetTradePage(true));
        BackToTradesCommand = new RelayCommand(_ => SetTradePage(false));
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }
    private void SetTradePage(bool showNewTradePage)
    {
        IsNewTradePageVisible = showNewTradePage;
        IsTradesListVisible = !showNewTradePage;
        OnPropertyChanged(nameof(IsNewTradePageVisible));
        OnPropertyChanged(nameof(IsTradesListVisible));
    }

    private async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true; (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged();
        Status = "در حال به‌روزرسانی...";
        try
        {
            var data = await _service.GetAllAsync(CancellationToken.None);
            Application.Current.Dispatcher.Invoke(() =>
            {
                Quotes.Clear();
                foreach (var q in data) Quotes.Add(q);
                Status = data.Count == 0 ? "دریافت قیمت از منابع ناموفق بود؛ اتصال اینترنت یا API را بررسی کنید." :
                    $"تعداد {data.Count:N0} قیمت دریافت شد | آخرین به‌روزرسانی: {DateTime.Now:HH:mm:ss}";
            });
        }
        catch (Exception ex) { Status = "خطا در دریافت اطلاعات: " + ex.Message; }
        finally { _loading = false; (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged(); }
    }
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}