using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using JournalTrade.Models;
using JournalTrade.Services;

namespace JournalTrade.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly MarketDataService _service = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly string _dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JournalTrade");
    private readonly string _tradesFile;
    private readonly string _settingsFile;
    private bool _loading;
    private string _status = "در حال دریافت قیمت‌ها...";
    private string _search = "";
    private string _tradeSymbol = "";
    private string _tradeSide = "خرید";
    private string _selectedFontName = "فونت پیش‌فرض ویندوز";
    private string? _selectedFontPath;
    private TradeRecord? _selectedTrade;

    private string _dailyTargetUsd = "100", _dailyActualUsd = "0";
    private string _weeklyTargetUsd = "500", _weeklyActualUsd = "0";
    private string _monthlyTargetUsd = "2000", _monthlyActualUsd = "0";

    public MainViewModel()
    {
        Directory.CreateDirectory(_dataDirectory);
        _tradesFile = Path.Combine(_dataDirectory, "trades.json");
        _settingsFile = Path.Combine(_dataDirectory, "settings.json");
        LoadTrades();
        LoadSettings();

        FilteredQuotes = new ObservableCollection<MarketQuote>();
        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => !_loading);
        ShowNewTradeCommand = new RelayCommand(_ => SetTradePage(true));
        BackToTradesCommand = new RelayCommand(_ => SetTradePage(false));
        SaveTradeCommand = new RelayCommand(_ => SaveTrade());
        ResetTradeFormCommand = new RelayCommand(_ => { ClearTradeForm(); Status = "فرم معامله پاک شد."; });
        SetCurrentPriceCommand = new RelayCommand(_ => SetCurrentPriceFromQuote());
        OpenTradeDetailsCommand = new RelayCommand(p => OpenTradeDetails(p as TradeRecord));
        BackFromTradeDetailsCommand = new RelayCommand(_ => SetTradeDetails(false));
        AddFontCommand = new RelayCommand(_ => AddFont());
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    public ObservableCollection<MarketQuote> Quotes { get; } = new();
    public ObservableCollection<MarketQuote> FilteredQuotes { get; }
    public ObservableCollection<TradeRecord> OpenTrades { get; } = new();
    public ObservableCollection<string> AssetSymbols { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;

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
        if (!TryParseAmount(targetText, out var target) || target <= 0 || !TryParseAmount(actualText, out var actual)) return "—";
        return $"{actual / target * 100m:N2}٪";
    }
    private static bool TryParseAmount(string? value, out decimal amount) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out amount) ||
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);

    private DateTime? _statisticsStartDate = DateTime.Today, _statisticsEndDate = DateTime.Today;
    public DateTime? StatisticsStartDate { get => _statisticsStartDate; set { _statisticsStartDate = value; OnPropertyChanged(); } }
    public DateTime? StatisticsEndDate { get => _statisticsEndDate; set { _statisticsEndDate = value; OnPropertyChanged(); } }

    public bool IsTradesListVisible { get; private set; } = true;
    public bool IsNewTradePageVisible { get; private set; }
    public bool IsTradeDetailsVisible { get; private set; }
    public ICommand ShowNewTradeCommand { get; }
    public ICommand BackToTradesCommand { get; }
    public ICommand SaveTradeCommand { get; }
    public ICommand ResetTradeFormCommand { get; }
    public ICommand SetCurrentPriceCommand { get; }
    public ICommand OpenTradeDetailsCommand { get; }
    public ICommand BackFromTradeDetailsCommand { get; }
    public ICommand AddFontCommand { get; }
    public ICommand RefreshCommand { get; }

    public string TakeProfitPrice { get; set; } = "";
    public string StopLossPrice { get; set; } = "";
    public string LiquidationPercent { get; set; } = "";
    public string LiquidationPrice { get; set; } = "";
    public string StopLossUsd { get; set; } = "";
    public string StopLossPercent { get; set; } = "";
    public string TakeProfitUsd { get; set; } = "";
    public string TakeProfitPercent { get; set; } = "";
    public string TotalPnl { get; set; } = "";
    public string LiveRiskReward { get; set; } = "";
    public string InitialRiskReward { get; set; } = "";
    public string CurrentRiskReward { get; set; } = "";
    public string Volume { get; set; } = "";
    public string CurrentPrice { get; set; } = "";
    public string EntryPrice { get; set; } = "";
    public string Margin { get; set; } = "";
    public string Leverage { get; set; } = "";

    public string TradeSymbol { get => _tradeSymbol; set { _tradeSymbol = NormalizeSymbol(value ?? ""); OnPropertyChanged(); } }
    public string TradeSide { get => _tradeSide; set { _tradeSide = value; OnPropertyChanged(); } }
    public string SelectedFontName { get => _selectedFontName; private set { _selectedFontName = value; OnPropertyChanged(); } }
    public TradeRecord? SelectedTrade { get => _selectedTrade; private set { _selectedTrade = value; OnPropertyChanged(); } }
    public string Status { get => _status; private set { _status = value; OnPropertyChanged(); } }
    public string Search
    {
        get => _search;
        set
        {
            _search = value ?? "";
            FilteredQuotes.Clear();
            foreach (var quote in Quotes.Where(MatchesSearch)) FilteredQuotes.Add(quote);
            OnPropertyChanged();
        }
    }

    private bool MatchesSearch(MarketQuote q) => string.IsNullOrWhiteSpace(Search) ||
        q.Symbol.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
        q.Description.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
        q.Source.Contains(Search, StringComparison.OrdinalIgnoreCase);

    private void SetTradePage(bool show)
    {
        IsNewTradePageVisible = show;
        IsTradesListVisible = !show;
        IsTradeDetailsVisible = false;
        OnPropertyChanged(nameof(IsNewTradePageVisible));
        OnPropertyChanged(nameof(IsTradesListVisible));
        OnPropertyChanged(nameof(IsTradeDetailsVisible));
    }

    private void SetTradeDetails(bool show)
    {
        IsTradeDetailsVisible = show;
        IsTradesListVisible = !show;
        IsNewTradePageVisible = false;
        OnPropertyChanged(nameof(IsTradeDetailsVisible));
        OnPropertyChanged(nameof(IsTradesListVisible));
        OnPropertyChanged(nameof(IsNewTradePageVisible));
    }

    private void SaveTrade()
    {
        if (string.IsNullOrWhiteSpace(TradeSymbol) ||
            !TryParseAmount(EntryPrice, out var entry) || entry <= 0 ||
            !TryParseAmount(Volume, out var quantity) || quantity <= 0)
        {
            Status = "نماد دارایی، قیمت ورود و حجم معتبر را وارد کنید.";
            return;
        }

        var symbol = NormalizeSymbol(TradeSymbol);
        var quote = FindQuote(symbol);
        var current = quote?.Price ?? (TryParseAmount(CurrentPrice, out var enteredCurrent) ? enteredCurrent : entry);
        var trade = new TradeRecord
        {
            Id = Guid.NewGuid(),
            Symbol = symbol,
            Side = TradeSide,
            EntryPrice = entry,
            Quantity = quantity,
            Margin = ParseOptional(Margin),
            Leverage = ParseOptional(Leverage),
            CurrentPrice = current,
            CreatedAt = DateTime.Now,
            Status = "باز",
            TakeProfitPrice = ParseOptional(TakeProfitPrice),
            StopLossPrice = ParseOptional(StopLossPrice)
        };
        trade.Recalculate();
        OpenTrades.Insert(0, trade);
        PersistTrades();
        Status = $"معامله {symbol} با موفقیت ذخیره شد.";
        SetTradePage(false);
        ClearTradeForm();
    }

    private void ClearTradeForm()
    {
        TradeSymbol = ""; TradeSide = "خرید";
        EntryPrice = ""; Volume = ""; Margin = ""; Leverage = "";
        CurrentPrice = ""; TakeProfitPrice = ""; StopLossPrice = "";
        LiquidationPercent = ""; LiquidationPrice = ""; StopLossUsd = ""; StopLossPercent = "";
        TakeProfitUsd = ""; TakeProfitPercent = ""; TotalPnl = ""; LiveRiskReward = "";
        InitialRiskReward = ""; CurrentRiskReward = "";
        foreach (var name in new[] { nameof(EntryPrice), nameof(Volume), nameof(Margin), nameof(Leverage),
            nameof(CurrentPrice), nameof(TakeProfitPrice), nameof(StopLossPrice), nameof(LiquidationPercent),
            nameof(LiquidationPrice), nameof(StopLossUsd), nameof(StopLossPercent), nameof(TakeProfitUsd),
            nameof(TakeProfitPercent), nameof(TotalPnl), nameof(LiveRiskReward), nameof(InitialRiskReward),
            nameof(CurrentRiskReward), nameof(TradeSide) }) OnPropertyChanged(name);
    }

    private void SetCurrentPriceFromQuote()
    {
        var quote = FindQuote(TradeSymbol);
        if (quote is null)
        {
            Status = "برای این نماد قیمت لحظه‌ای در داده‌های فعلی پیدا نشد.";
            return;
        }
        CurrentPrice = quote.Price.ToString(CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(CurrentPrice));
        Status = $"قیمت لحظه‌ای {quote.Symbol} در فرم قرار گرفت.";
    }

    private void OpenTradeDetails(TradeRecord? trade)
    {
        if (trade is null) return;
        SelectedTrade = trade;
        SetTradeDetails(true);
    }

    private void AddFont()
    {
        var dialog = new OpenFileDialog
        {
            Title = "انتخاب فایل فونت",
            Filter = "Font files (*.ttf;*.otf)|*.ttf;*.otf",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var fontDirectory = Path.Combine(_dataDirectory, "Fonts");
            Directory.CreateDirectory(fontDirectory);
            var destination = Path.Combine(fontDirectory, Path.GetFileName(dialog.FileName));
            File.Copy(dialog.FileName, destination, true);
            var family = CreateFontFamily(destination);
            Application.Current.MainWindow.FontFamily = family;
            _selectedFontPath = destination;
            SelectedFontName = Path.GetFileName(dialog.FileName);
            PersistSettings();
            Status = "فونت انتخاب‌شده روی نوشته‌های برنامه اعمال شد.";
        }
        catch (Exception ex) { Status = "بارگذاری فونت ناموفق بود: " + ex.Message; }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsFile)) return;
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsFile));
            var path = settings?.FontPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                Application.Current.MainWindow.FontFamily = CreateFontFamily(path);
                _selectedFontPath = path;
                SelectedFontName = Path.GetFileName(path);
            });
        }
        catch { /* Invalid optional settings must not prevent startup. */ }
    }

    private static System.Windows.Media.FontFamily CreateFontFamily(string fontPath)
    {
        var glyph = new System.Windows.Media.GlyphTypeface(new Uri(Path.GetFullPath(fontPath)));
        var familyName = glyph.FamilyNames.Values.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(fontPath);
        var directory = Path.GetDirectoryName(fontPath)!;
        var baseUri = new Uri(Path.GetFullPath(directory) + Path.DirectorySeparatorChar);
        return new System.Windows.Media.FontFamily(baseUri, $"./#{familyName}");
    }

    private void PersistSettings()
    {
        try { File.WriteAllText(_settingsFile, JsonSerializer.Serialize(new AppSettings { FontPath = _selectedFontPath })); }
        catch (Exception ex) { Status = "ذخیره تنظیمات فونت ناموفق بود: " + ex.Message; }
    }

    private void LoadTrades()
    {
        try
        {
            if (!File.Exists(_tradesFile)) return;
            var trades = JsonSerializer.Deserialize<List<TradeRecord>>(File.ReadAllText(_tradesFile)) ?? [];
            foreach (var trade in trades.Where(t => t.Status == "باز")) OpenTrades.Add(trade);
        }
        catch (Exception ex) { Status = "خواندن معاملات ذخیره‌شده ناموفق بود: " + ex.Message; }
    }

    private void PersistTrades()
    {
        try { File.WriteAllText(_tradesFile, JsonSerializer.Serialize(OpenTrades.ToList(), new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Status = "ذخیره معاملات ناموفق بود: " + ex.Message; }
    }

    private async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true;
        (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged();
        try
        {
            var data = await _service.GetAllAsync(CancellationToken.None);
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (data.Count > 0)
                {
                    Quotes.Clear();
                    foreach (var quote in data) Quotes.Add(quote);
                    AssetSymbols.Clear();
                    foreach (var symbol in Quotes.Select(q => q.Symbol).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s))
                        AssetSymbols.Add(symbol);
                    Search = Search;
                    foreach (var trade in OpenTrades)
                    {
                        var quote = FindQuote(trade.Symbol);
                        if (quote is not null) { trade.CurrentPrice = quote.Price; trade.Recalculate(); }
                    }
                    PersistTrades();
                }
                Status = data.Count == 0
                    ? "دریافت قیمت از منابع ناموفق بود؛ آخرین داده معتبر حفظ شد."
                    : $"{data.Count:N0} قیمت دریافت شد | آخرین به‌روزرسانی: {DateTime.Now:HH:mm:ss} | فاصله دریافت شبکه: ۵ ثانیه";
            });
        }
        catch (Exception ex) { Status = "خطا در دریافت اطلاعات: " + ex.Message; }
        finally { _loading = false; (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged(); }
    }

    private MarketQuote? FindQuote(string symbol)
    {
        var normalized = NormalizeSymbol(symbol);
        return Quotes.Where(q => NormalizeSymbol(q.Symbol) == normalized)
            .OrderByDescending(q => q.UpdatedAt).FirstOrDefault();
    }

    private static string NormalizeSymbol(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static decimal ParseOptional(string value) => TryParseAmount(value, out var parsed) ? parsed : 0m;

    private sealed class AppSettings { public string? FontPath { get; set; } }
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
