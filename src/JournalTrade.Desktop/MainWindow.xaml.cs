using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using JournalTrade.ViewModels;

namespace JournalTrade;

public sealed class PricePrecisionConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not string raw || string.IsNullOrWhiteSpace(raw))
            return values.Length > 0 ? values[0]?.ToString() ?? "" : "";
        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            return raw;
        var places = values[1] is int count ? Math.Clamp(count, 0, 5) : 2;
        return number.ToString("F" + places, CultureInfo.InvariantCulture);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        [value?.ToString() ?? "", Binding.DoNothing];
}

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void TradeInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel &&
            sender is TextBox textBox &&
            textBox.Tag is string propertyName)
            viewModel.SelectedInputField = propertyName;
    }
}