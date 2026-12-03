using System.Collections.ObjectModel;
using System.ComponentModel;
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
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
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