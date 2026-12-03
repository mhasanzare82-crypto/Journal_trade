using System.Windows;
using JournalTrade.ViewModels;
namespace JournalTrade;
public partial class MainWindow : Window
{
    public MainWindow() { InitializeComponent(); DataContext = new MainViewModel(); }
}