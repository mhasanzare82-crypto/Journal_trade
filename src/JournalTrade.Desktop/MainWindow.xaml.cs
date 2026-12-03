using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using JournalTrade.ViewModels;

namespace JournalTrade;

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
        {
            viewModel.SelectedInputField = propertyName;
        }
    }
}