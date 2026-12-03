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
    private readonly string _quotesFile;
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
        _quotesFile = Path.Combine(_dataDirectory, "market-quotes.json");

        FilteredQuotes = new ObservableCollection<MarketQuote>();
        OpenTrades.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsOpenTradesEmpty));

        LoadTrades();
        LoadSettings();
        LoadQuotes();
        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => !_loading);
        ShowNewTradeCommand = new RelayCommand(_ => SetTradePage(true));
        BackToTradesCommand = new RelayCommand(_ => SetTradePage(false));
        SaveTradeCommand = new RelayCommand(_ => SaveTrade());
        AdjustPriceCommand = new RelayCommand(p => AdjustTradePrice(p?.ToString() ?? ""));
        NumericKeyCommand = new RelayCommand(p => EnterNumericKey(p?.ToString() ?? ""));
        AdjustSelectedValueCommand = new RelayCommand(p => AdjustSelectedInput(p?.ToString() ?? "1"));
        PreviousInputCommand = new RelayCommand(_ => MoveSelectedInput(-1));
        NextInputCommand = new RelayCommand(_ => MoveSelectedInput(1));
        AddLivePriceCommand = new RelayCommand(_ => AddCurrentPriceToEntry());
        OpenTradeDetailsCommand = new RelayCommand(p => OpenTradeDetails(p as TradeRecord));
        CloseTradeCommand = new RelayCommand(_ => CloseSelectedTrade());
        SaveTradeNotesCommand = new RelayCommand(_ => SaveSelectedTradeNotes());
        AddTradeAttachmentCommand = new RelayCommand(_ => AddTradeAttachment());
        BackFromTradeDetailsCommand = new RelayCommand(_ => SetTradeDetails(false));
        AddFontCommand = new RelayCommand(_ => AddFont());
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    public ObservableCollection<MarketQuote> Quotes { get; } = new();
    public ObservableCollection<MarketQuote> FilteredQuotes { get; }
    public ObservableCollection<TradeRecord> OpenTrades { get; } = new();
    public ObservableCollection<TradeRecord> ClosedTrades { get; } = new();
    public bool IsOpenTradesEmpty => OpenTrades.Count == 0;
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
    public ICommand AdjustPriceCommand { get; }
    public ICommand NumericKeyCommand { get; }
    public ICommand AdjustSelectedValueCommand { get; }
    public ICommand PreviousInputCommand { get; }
    public ICommand NextInputCommand { get; }
    public ICommand AddLivePriceCommand { get; }
    public ICommand OpenTradeDetailsCommand { get; }
    public ICommand CloseTradeCommand { get; }
    public ICommand SaveTradeNotesCommand { get; }
    public ICommand AddTradeAttachmentCommand { get; }
    public ICommand BackFromTradeDetailsCommand { get; }
    public ICommand AddFontCommand { get; }
    public ICommand RefreshCommand { get; }

    private MarketQuote? _activeTradeQuote;
    private bool _entryPriceManuallyEdited;
    private bool _updatingEntryPriceFromQuote;
    private string _takeProfitPrice = "", _stopLossPrice = "", _volume = "", _entryPrice = "";
    private string _leverage = "", _entryFee = "", _exitFee = "", _fundingFees = "", _margin = "";
    private string _marginInput = "100";
    private string _selectedInputField = nameof(EntryPrice);
    private decimal _selectedStepPercent = 0.1m;
    private int _priceDecimalPlaces = 2;
    public ObservableCollection<int> DecimalPrecisionOptions { get; } = new(Enumerable.Range(0, 6));
    public ObservableCollection<decimal> StepPercentOptions { get; } = new(Enumerable.Range(1, 10).Select(i => i / 10m));


    public int PriceDecimalPlaces
    {
        get => _priceDecimalPlaces;
        set { _priceDecimalPlaces = Math.Clamp(value, 0, 5); OnPropertyChanged(); OnPropertyChanged(nameof(CurrentPrice)); OnPropertyChanged(nameof(LiquidationPrice)); }
    }
    public decimal SelectedStepPercent
    {
        get => _selectedStepPercent;
        set { _selectedStepPercent = Math.Clamp(value, 0.1m, 1m); OnPropertyChanged(); }
    }
    public string MarginInput
    {
        get => _marginInput;
        set { _marginInput = value ?? ""; OnPropertyChanged(); RecalculateVolumeFromMarginLeverage(); }
    }
    public string SelectedInputField
    {
        get => _selectedInputField;
        set { _selectedInputField = value ?? nameof(EntryPrice); OnPropertyChanged(); OnPropertyChanged(nameof(SelectedInputLabel)); }
    }
    public string SelectedInputLabel => SelectedInputField switch
    {
        nameof(EntryPrice) => "قیمت ورود",
        nameof(TakeProfitPrice) => "حد سود",
        nameof(StopLossPrice) => "حد ضرر",
        nameof(Volume) => "حجم",
        nameof(MarginInput) => "مارجین",
        nameof(Leverage) => "لورج",
        _ => "قیمت ورود"
    };
    private void RecalculateVolumeFromMarginLeverage()
    {
        if (TryFormValue(MarginInput, out var margin) && margin >= 0 &&
            TryFormValue(Leverage, out var leverage) && leverage > 0)
            Volume = (margin * leverage).ToString("0.################", CultureInfo.InvariantCulture);
        else Volume = "";
    }
    private void AddCurrentPriceToEntry()
    {
        if (_activeTradeQuote is not { Price: > 0 } quote ||
            DateTime.UtcNow - quote.UpdatedAt.ToUniversalTime() > TimeSpan.FromSeconds(30))
        { Status = "قیمت زنده و تازه برای این نماد در دسترس نیست."; return; }
        EntryPrice = quote.Price.ToString("0.################", CultureInfo.InvariantCulture);
        SelectedInputField = nameof(EntryPrice);
    }
    private void MoveSelectedInput(int direction)
    {
        string[] fields = [nameof(EntryPrice), nameof(TakeProfitPrice), nameof(StopLossPrice), nameof(Volume), nameof(MarginInput), nameof(Leverage)];
        var index = Array.IndexOf(fields, SelectedInputField);
        if (index < 0) index = 0;
        SelectedInputField = fields[(index + direction + fields.Length) % fields.Length];
    }
    private void EnterNumericKey(string key)
    {
        var current = SelectedInputField switch
        {
            nameof(EntryPrice) => EntryPrice, nameof(TakeProfitPrice) => TakeProfitPrice,
            nameof(StopLossPrice) => StopLossPrice, nameof(Volume) => Volume,
            nameof(MarginInput) => MarginInput, nameof(Leverage) => Leverage, _ => ""
        };
        if (key == "CLEAR") current = "";
        else if (key == "BACK") current = current.Length > 0 ? current[..^1] : "";
        else if (key == "SIGN") current = current.StartsWith("-", StringComparison.Ordinal) ? current[1..] : "-" + current;
        else if (key == "PERCENT" && TryFormValue(current, out var percentValue)) current = (percentValue / 100m).ToString("0.################", CultureInfo.InvariantCulture);
        else if (key == ".") { if (!current.Contains('.')) current = current.Length == 0 ? "0." : current + "."; }
        else if (key.Length == 1 && char.IsDigit(key[0])) current += key;
        else return;
        switch (SelectedInputField)
        {
            case nameof(EntryPrice): EntryPrice = current; break;
            case nameof(TakeProfitPrice): TakeProfitPrice = current; break;
            case nameof(StopLossPrice): StopLossPrice = current; break;
            case nameof(Volume): Volume = current; break;
            case nameof(MarginInput): MarginInput = current; break;
            case nameof(Leverage): Leverage = current; break;
        }
    }
    private void AdjustSelectedInput(string directionText)
    {
        if (!int.TryParse(directionText, out var direction)) return;
        var currentText = SelectedInputField switch
        {
            nameof(EntryPrice) => EntryPrice, nameof(TakeProfitPrice) => TakeProfitPrice,
            nameof(StopLossPrice) => StopLossPrice, nameof(Volume) => Volume,
            nameof(MarginInput) => MarginInput, nameof(Leverage) => Leverage, _ => ""
        };
        var current = ParseOptional(currentText);
        if (current <= 0 && SelectedInputField is nameof(TakeProfitPrice) or nameof(StopLossPrice))
            current = ParseOptional(EntryPrice);
        if (current <= 0) return;
        var adjusted = current * (1m + direction * SelectedStepPercent / 100m);
        var value = adjusted.ToString("0.################", CultureInfo.InvariantCulture);
        switch (SelectedInputField)
        {
            case nameof(EntryPrice): EntryPrice = value; break;
            case nameof(TakeProfitPrice): TakeProfitPrice = value; break;
            case nameof(StopLossPrice): StopLossPrice = value; break;
            case nameof(Volume): Volume = value; break;
            case nameof(MarginInput): MarginInput = value; break;
            case nameof(Leverage): Leverage = value; break;
        }
    }
    public string TakeProfitPrice { get => _takeProfitPrice; set => SetFormValue(ref _takeProfitPrice, value); }
    public string StopLossPrice { get => _stopLossPrice; set => SetFormValue(ref _stopLossPrice, value); }
    public string Volume { get => _volume; set => SetFormValue(ref _volume, value); }
    public string Leverage { get => _leverage; set { _leverage = value ?? ""; OnPropertyChanged(); RecalculateTradeForm(); RecalculateVolumeFromMarginLeverage(); } }
    public string EntryFee { get => _entryFee; set => SetFormValue(ref _entryFee, value); }
    public string ExitFee { get => _exitFee; set => SetFormValue(ref _exitFee, value); }
    public string FundingFees { get => _fundingFees; set => SetFormValue(ref _fundingFees, value); }
    public string EntryPrice
    {
        get => _entryPrice;
        set
        {
            var next = value ?? "";
            if (_entryPrice == next) return;
            _entryPrice = next;
            if (!_updatingEntryPriceFromQuote) _entryPriceManuallyEdited = true;
            OnPropertyChanged();
            RecalculateTradeForm();
        }
    }

    // Read-only live values. Cached/stale quotes are deliberately excluded.
    public string CurrentPrice => _activeTradeQuote is { Price: > 0 } q
        ? q.Price.ToString("F" + PriceDecimalPlaces, CultureInfo.InvariantCulture) : "";
    public string LiveQuoteStatus => _activeTradeQuote is null
        ? "قیمت زنده این نماد در دسترس نیست"
        : $"{_activeTradeQuote.Source} | {_activeTradeQuote.PriceKind} | { _activeTradeQuote.UpdatedAt.ToLocalTime():HH:mm:ss}";
    public string Margin => TryFormValue(CurrentPrice, out var market) &&
                            TryFormValue(Volume, out var qty) && qty > 0 &&
                            TryFormValue(Leverage, out var lev) && lev > 0
        ? (market * qty / lev).ToString("0.####", CultureInfo.InvariantCulture) : "";
    public string LiquidationPercent => TryFormValue(Leverage, out var lev) && lev > 1
        ? (100m / lev).ToString("0.##", CultureInfo.InvariantCulture) : "";
    public string LiquidationPrice
    {
        get
        {
            if (!TryFormValue(EntryPrice, out var entry) || entry <= 0 ||
                !TryFormValue(Leverage, out var lev) || lev <= 1) return "";
            var factor = 1m / lev;
            var price = TradeSide == "فروش" ? entry * (1m + factor) : entry * (1m - factor);
            return price.ToString("F" + PriceDecimalPlaces, CultureInfo.InvariantCulture);
        }
    }
    public string StopLossUsd => CalculateTargetPnl(StopLossPrice);
    public string TakeProfitUsd => CalculateTargetPnl(TakeProfitPrice);
    public string StopLossPercent => CalculateTargetPercent(StopLossPrice);
    public string TakeProfitPercent => CalculateTargetPercent(TakeProfitPrice);
    public string TakeProfitPotential => FormatUsdAndPercent(TakeProfitUsd, TakeProfitPercent);
    public string StopLossPotential => FormatUsdAndPercent(StopLossUsd, StopLossPercent, true);
    public string LivePnlWithPercent => FormatUsdAndPercent(TotalPnl, CalculateCapitalPercent(TotalPnl));
    public string TotalPnl => CalculateFormPnl();
    public string InitialRiskReward => CalculateRiskReward(EntryPrice);
    public string CurrentRiskReward => CalculateRiskReward(CurrentPrice);
    public string LiveRiskReward => CurrentRiskReward;

    public string TradeSymbol
    {
        get => _tradeSymbol;
        set
        {
            var next = value ?? "";
            if (_tradeSymbol == next) return;
            _tradeSymbol = next;
            _entryPriceManuallyEdited = false;
            OnPropertyChanged();
            UpdateLiveTradeFormQuote();
        }
    }
    public string TradeSide
    {
        get => _tradeSide;
        set
        {
            var next = value ?? "خرید";
            if (_tradeSide == next) return;
            _tradeSide = next;
            OnPropertyChanged();
            RecalculateTradeForm();
        }
    }

    private void SetFormValue(ref string field, string? value, [CallerMemberName] string propertyName = "")
    {
        var next = value ?? "";
        if (field == next) return;
        field = next;
        OnPropertyChanged(propertyName);
        RecalculateTradeForm();
    }

    private static bool TryFormValue(string value, out decimal amount) =>
        TryParseAmount(value, out amount);

    private decimal FormDirection => TradeSide == "فروش" ? -1m : 1m;

    private string CalculateFormPnl()
    {
        if (!TryFormValue(CurrentPrice, out var market) || market <= 0 ||
            !TryFormValue(EntryPrice, out var entry) || entry <= 0 ||
            !TryFormValue(Volume, out var quantity) || quantity <= 0) return "";
        var pnl = (market - entry) * quantity * FormDirection
                  - ParseOptional(EntryFee) - ParseOptional(ExitFee) - ParseOptional(FundingFees);
        return pnl.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private string CalculateTargetPnl(string levelText)
    {
        if (!TryFormValue(EntryPrice, out var entry) || entry <= 0 ||
            !TryFormValue(levelText, out var level) || level <= 0 ||
            !TryFormValue(Volume, out var quantity) || quantity <= 0) return "";
        return ((level - entry) * quantity * FormDirection).ToString("0.####", CultureInfo.InvariantCulture);
    }

    private string CalculateTargetPercent(string levelText)
    {
        var pnlText = CalculateTargetPnl(levelText);
        return CalculateCapitalPercent(pnlText);
    }

    private string CalculateCapitalPercent(string pnlText)
    {
        if (!TryFormValue(pnlText, out var pnl) ||
            !TryFormValue(MarginInput, out var capital) || capital <= 0) return "";
        return (pnl / capital * 100m).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string FormatUsdAndPercent(string usdText, string percentText, bool absolutePercent = false)
    {
        if (string.IsNullOrWhiteSpace(usdText)) return "";
        var percent = absolutePercent && decimal.TryParse(percentText, NumberStyles.Number,
            CultureInfo.InvariantCulture, out var p) ? Math.Abs(p).ToString("0.##", CultureInfo.InvariantCulture) : percentText;
        return string.IsNullOrWhiteSpace(percent) ? $"{usdText} $" : $"{usdText} $  |  {percent}%";
    }

    private string CalculateLiveLevelPnl(string levelText)
    {
        if (!TryFormValue(CurrentPrice, out var market) || market <= 0 ||
            !TryFormValue(levelText, out var level) || level <= 0 ||
            !TryFormValue(Volume, out var quantity) || quantity <= 0) return "";
        var pnl = (level - market) * quantity * FormDirection;
        return pnl.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private string CalculateLiveLevelPercent(string levelText)
    {
        if (!TryFormValue(CurrentPrice, out var market) || market <= 0 ||
            !TryFormValue(levelText, out var level) || level <= 0) return "";
        return (Math.Abs(level - market) / market * 100m).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private string CalculateRiskReward(string referencePrice)
    {
        if (!TryFormValue(referencePrice, out var reference) || reference <= 0 ||
            !TryFormValue(StopLossPrice, out var stop) || stop <= 0 ||
            !TryFormValue(TakeProfitPrice, out var target) || target <= 0) return "";
        var isShort = TradeSide == "فروش";
        var validStop = isShort ? stop > reference : stop < reference;
        var validTarget = isShort ? target < reference : target > reference;
        if (!validStop || !validTarget) return "";
        var risk = Math.Abs(reference - stop);
        var reward = Math.Abs(target - reference);
        if (risk <= 0) return "";
        return (reward / risk).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void RecalculateTradeForm()
    {
        OnPropertyChanged(nameof(CurrentPrice));
        OnPropertyChanged(nameof(LiveQuoteStatus));
        OnPropertyChanged(nameof(Margin));
        OnPropertyChanged(nameof(LiquidationPercent));
        OnPropertyChanged(nameof(LiquidationPrice));
        OnPropertyChanged(nameof(StopLossUsd));
        OnPropertyChanged(nameof(StopLossPercent));
        OnPropertyChanged(nameof(TakeProfitUsd));
        OnPropertyChanged(nameof(TakeProfitPercent));
        OnPropertyChanged(nameof(TotalPnl));
        OnPropertyChanged(nameof(TakeProfitPotential));
        OnPropertyChanged(nameof(StopLossPotential));
        OnPropertyChanged(nameof(LivePnlWithPercent));
        OnPropertyChanged(nameof(InitialRiskReward));
        OnPropertyChanged(nameof(CurrentRiskReward));
        OnPropertyChanged(nameof(LiveRiskReward));
    }

    private void UpdateLiveTradeFormQuote()
    {
        _activeTradeQuote = FindQuote(TradeSymbol);
        if (!_entryPriceManuallyEdited && _activeTradeQuote is { Price: > 0 })
        {
            _updatingEntryPriceFromQuote = true;
            _entryPrice = _activeTradeQuote.Price.ToString("0.################", CultureInfo.InvariantCulture);
            _updatingEntryPriceFromQuote = false;
            OnPropertyChanged(nameof(EntryPrice));
        }
        RecalculateTradeForm();
    }
    public string SelectedFontName { get => _selectedFontName; private set { _selectedFontName = value; OnPropertyChanged(); } }
    public TradeRecord? SelectedTrade { get => _selectedTrade; private set { _selectedTrade = value; OnPropertyChanged(); OnPropertyChanged(nameof(SelectedTradeSummary)); } }
    public string SelectedTradeSummary => SelectedTrade is null ? "" :
        $"{SelectedTrade.Symbol} | {SelectedTrade.Side} | {(SelectedTrade.IsQuoteFresh ? "قیمت تازه" : "قیمت قدیمی/ناموجود")}";
    public string DetailErrors { get; set; } = "";
    public string DetailExperiences { get; set; } = "";
    public string DetailNotes { get; set; } = "";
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

    private bool MatchesSearch(MarketQuote q)
    {
        if (string.IsNullOrWhiteSpace(Search)) return true;
        var normalizedSearch = NormalizeSymbol(Search);
        return q.Symbol.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
               (normalizedSearch.Length > 0 &&
                NormalizeSymbol(q.Symbol).Contains(normalizedSearch, StringComparison.OrdinalIgnoreCase)) ||
               q.Description.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
               q.Source.Contains(Search, StringComparison.OrdinalIgnoreCase);
    }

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

        var isShort = TradeSide == "فروش";
        var stop = ParseOptional(StopLossPrice);
        var target = ParseOptional(TakeProfitPrice);
        if (stop > 0 && (isShort ? stop <= entry : stop >= entry))
        {
            Status = "حد ضرر برای جهت انتخاب‌شده معتبر نیست؛ برای خرید باید پایین‌تر از ورود و برای فروش بالاتر از ورود باشد.";
            return;
        }
        if (target > 0 && (isShort ? target >= entry : target <= entry))
        {
            Status = "حد سود برای جهت انتخاب‌شده معتبر نیست؛ برای خرید باید بالاتر از ورود و برای فروش پایین‌تر از ورود باشد.";
            return;
        }
        if (new[] { EntryFee, ExitFee, FundingFees }.Any(v => TryParseAmount(v, out var fee) && fee < 0))
        {
            Status = "مقادیر کارمزد و فاندینگ نمی‌توانند منفی باشند.";
            return;
        }
        if (!string.IsNullOrWhiteSpace(Leverage) &&
            (!TryParseAmount(Leverage, out var leverageValue) || leverageValue <= 0))
        {
            Status = "اهرم باید عددی بزرگ‌تر از صفر باشد.";
            return;
        }

        var symbol = NormalizeSymbol(TradeSymbol);
        var quote = FindQuote(symbol);
        if (quote is null)
        {
            Status = "برای این قرارداد قیمت زنده و معتبر از LBank یا BiQuote دریافت نشده است؛ معامله ذخیره نشد.";
            return;
        }

        var trade = new TradeRecord
        {
            Id = Guid.NewGuid(),
            Symbol = symbol,
            Side = TradeSide,
            EntryPrice = entry,
            Quantity = quantity,
            Margin = ParseOptional(MarginInput),
            Leverage = ParseOptional(Leverage),
            EntryFee = ParseOptional(EntryFee),
            ExitFee = ParseOptional(ExitFee),
            FundingFees = ParseOptional(FundingFees),
            CurrentPrice = quote.Price,
            PriceUpdatedAt = quote.UpdatedAt,
            PriceSource = quote.Source + " / " + quote.PriceKind,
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

    private void AdjustTradePrice(string parameter)
    {
        var parts = parameter.Split('|');
        if (parts.Length != 2 ||
            !decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var percent))
            return;

        var field = parts[0];
        var currentText = field switch
        {
            nameof(EntryPrice) => EntryPrice,
            nameof(StopLossPrice) => StopLossPrice,
            nameof(TakeProfitPrice) => TakeProfitPrice,
            _ => ""
        };

        var current = ParseOptional(currentText);
        if (current <= 0 && field != nameof(EntryPrice))
            current = ParseOptional(EntryPrice);
        if (current <= 0) return;

        var adjusted = current * (1m + percent / 100m);
        var value = adjusted.ToString("0.################", CultureInfo.InvariantCulture);
        switch (field)
        {
            case nameof(EntryPrice):
                EntryPrice = value;
                OnPropertyChanged(nameof(EntryPrice));
                break;
            case nameof(StopLossPrice):
                StopLossPrice = value;
                OnPropertyChanged(nameof(StopLossPrice));
                break;
            case nameof(TakeProfitPrice):
                TakeProfitPrice = value;
                OnPropertyChanged(nameof(TakeProfitPrice));
                break;
        }
    }

    private void ClearTradeForm()
    {
        TradeSymbol = "";
        _entryPriceManuallyEdited = false;
        _updatingEntryPriceFromQuote = true;
        _entryPrice = "";
        _updatingEntryPriceFromQuote = false;
        _volume = ""; _marginInput = ""; _leverage = ""; _entryFee = ""; _exitFee = ""; _fundingFees = "";
        _takeProfitPrice = ""; _stopLossPrice = "";
        _activeTradeQuote = null;
        OnPropertyChanged(nameof(EntryPrice));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(MarginInput));
        OnPropertyChanged(nameof(Leverage));
        OnPropertyChanged(nameof(EntryFee));
        OnPropertyChanged(nameof(ExitFee));
        OnPropertyChanged(nameof(FundingFees));
        OnPropertyChanged(nameof(TakeProfitPrice));
        OnPropertyChanged(nameof(StopLossPrice));
        RecalculateTradeForm();
    }

    private void OpenTradeDetails(TradeRecord? trade)
    {
        if (trade is null) return;
        SelectedTrade = trade;
        DetailErrors = trade.Errors;
        DetailExperiences = trade.Experiences;
        DetailNotes = trade.Notes;
        OnPropertyChanged(nameof(DetailErrors));
        OnPropertyChanged(nameof(DetailExperiences));
        OnPropertyChanged(nameof(DetailNotes));
        SetTradeDetails(true);
    }

    private void CloseSelectedTrade()
    {
        var trade = SelectedTrade;
        if (trade is null || trade.Status != "باز") return;

        var quote = FindQuote(trade.Symbol);
        if (quote is null)
        {
            Status = "برای بستن معامله، قیمت زنده و معتبر این قرارداد در دسترس نیست.";
            return;
        }

        try
        {
            trade.Close(quote.Price, DateTime.Now, "بستن دستی");
            trade.PriceUpdatedAt = quote.UpdatedAt;
            trade.PriceSource = quote.Source + " / " + quote.PriceKind;
            OpenTrades.Remove(trade);
            ClosedTrades.Insert(0, trade);
            PersistTrades();
            OnPropertyChanged(nameof(SelectedTradeSummary));
            Status = $"معامله {trade.Symbol} با قیمت خروج {trade.ExitPrice:N8} بسته شد. سود/زیان تحقق‌یافته خالص: {trade.NetRealizedPnl:N4}";
        }
        catch (Exception ex) { Status = "بستن معامله ناموفق بود: " + ex.Message; }
    }

    private void SaveSelectedTradeNotes()
    {
        if (SelectedTrade is null) return;
        SelectedTrade.Errors = DetailErrors;
        SelectedTrade.Experiences = DetailExperiences;
        SelectedTrade.Notes = DetailNotes;
        PersistTrades();
        Status = "اشتباهات، تجربیات و یادداشت‌های معامله ذخیره شد.";
    }

    private void AddTradeAttachment()
    {
        if (SelectedTrade is null) return;
        var dialog = new OpenFileDialog { Title = "انتخاب فایل‌های مربوط به معامله", Multiselect = true,
            Filter = "All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var folder = Path.Combine(_dataDirectory, "TradeAttachments", SelectedTrade.Id.ToString("N"));
            Directory.CreateDirectory(folder);
            var saved = new List<string>();
            foreach (var source in dialog.FileNames)
            {
                var destination = Path.Combine(folder, Path.GetFileName(source));
                var stem = Path.GetFileNameWithoutExtension(destination);
                var extension = Path.GetExtension(destination);
                var index = 1;
                while (File.Exists(destination))
                    destination = Path.Combine(folder, $"{stem}_{index++}{extension}");
                File.Copy(source, destination);
                saved.Add(destination);
            }
            var existing = string.IsNullOrWhiteSpace(SelectedTrade.Attachments)
                ? new List<string>() : SelectedTrade.Attachments.Split(Environment.NewLine).ToList();
            existing.AddRange(saved);
            SelectedTrade.Attachments = string.Join(Environment.NewLine, existing);
            PersistTrades();
            OnPropertyChanged(nameof(SelectedTrade));
            Status = $"{saved.Count} فایل به معامله پیوست شد.";
        }
        catch (Exception ex) { Status = "افزودن فایل ناموفق بود: " + ex.Message; }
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

    private void LoadQuotes()
    {
        try
        {
            if (!File.Exists(_quotesFile)) return;
            var cached = JsonSerializer.Deserialize<List<MarketQuote>>(File.ReadAllText(_quotesFile)) ?? [];
            Quotes.Clear();
            FilteredQuotes.Clear();
            AssetSymbols.Clear();

            foreach (var quote in cached)
            {
                quote.Status = "Cached — stale";
                Quotes.Add(quote);
                if (MatchesSearch(quote)) FilteredQuotes.Add(quote);
            }

            foreach (var symbol in Quotes.Select(q => q.Symbol)
                         .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s))
                AssetSymbols.Add(symbol);

            if (cached.Count > 0)
                Status = $"{cached.Count:N0} قیمت ذخیره‌شده بارگذاری شد؛ برای استفاده معاملاتی باید قیمت زنده تازه‌سازی شود.";
        }
        catch (Exception ex)
        {
            Status = "بازیابی حافظه قیمت‌ها ناموفق بود: " + ex.Message;
        }
    }

    private void PersistQuotes()
    {
        try
        {
            File.WriteAllText(_quotesFile, JsonSerializer.Serialize(
                Quotes.ToList(), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Status = "ذخیره حافظه قیمت‌ها ناموفق بود: " + ex.Message;
        }
    }

    private void LoadTrades()
    {
        try
        {
            if (!File.Exists(_tradesFile)) return;
            var trades = JsonSerializer.Deserialize<List<TradeRecord>>(File.ReadAllText(_tradesFile)) ?? [];
            foreach (var trade in trades.Where(t => t.Status == "باز")) OpenTrades.Add(trade);
            foreach (var trade in trades.Where(t => t.Status != "باز")) ClosedTrades.Add(trade);
        }
        catch (Exception ex) { Status = "خواندن معاملات ذخیره‌شده ناموفق بود: " + ex.Message; }
    }

    private void PersistTrades()
    {
        try { File.WriteAllText(_tradesFile, JsonSerializer.Serialize(OpenTrades.Concat(ClosedTrades).ToList(), new JsonSerializerOptions { WriteIndented = true })); }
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
                    // Keep the last known quote from a provider that temporarily failed.
                    // Quotes not refreshed in this cycle are retained as stale cache entries.
                    foreach (var cachedQuote in Quotes)
                        cachedQuote.Status = "Cached — stale";

                    foreach (var quote in data)
                    {
                        var existing = Quotes.FirstOrDefault(q =>
                            NormalizeSymbol(q.Symbol) == NormalizeSymbol(quote.Symbol) &&
                            q.Source.Equals(quote.Source, StringComparison.OrdinalIgnoreCase));
                        if (existing is not null) Quotes.Remove(existing);
                        Quotes.Add(quote);
                    }

                    AssetSymbols.Clear();
                    foreach (var symbol in Quotes.Select(q => q.Symbol)
                                 .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s))
                        AssetSymbols.Add(symbol);

                    PersistQuotes();
                    Search = Search;
                    foreach (var trade in OpenTrades)
                    {
                        var quote = FindQuote(trade.Symbol);
                        if (quote is not null)
                        {
                            trade.CurrentPrice = quote.Price;
                            trade.PriceUpdatedAt = quote.UpdatedAt;
                            trade.PriceSource = quote.Source + " / " + quote.PriceKind;
                            trade.Recalculate();
                        }
                    }
                    PersistTrades();
                    OnPropertyChanged(nameof(SelectedTradeSummary));
                }
                // Clear the form's live quote when the last known quote has become stale.
                UpdateLiveTradeFormQuote();
                foreach (var trade in OpenTrades) trade.NotifyQuoteFreshness();
                OnPropertyChanged(nameof(SelectedTradeSummary));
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
        var now = DateTime.UtcNow;
        return Quotes
            .Where(q => NormalizeSymbol(q.Symbol) == normalized)
            .Where(q => q.Status == "Live" && q.Price > 0)
            .Where(q => now - q.UpdatedAt.ToUniversalTime() <= TimeSpan.FromSeconds(30))
            .OrderBy(q => q.Source == "LBank Perpetual" ? 0 : 1)
            .ThenByDescending(q => q.UpdatedAt)
            .FirstOrDefault();
    }

    private static string NormalizeSymbol(string value)
    {
        var normalizedInput = value.Trim();
        if (normalizedInput.EndsWith(".P", StringComparison.OrdinalIgnoreCase))
            normalizedInput = normalizedInput[..^2];

        return new(normalizedInput.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }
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
