using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JournalTrade.ViewModels;

namespace JournalTrade;

public partial class MainWindow : Window
{
    private TextBox? _lastFocusedInput;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void RememberFocusedInput(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is TextBox textBox && !textBox.IsReadOnly)
            _lastFocusedInput = textBox;
        else if (e.NewFocus is ComboBox comboBox && comboBox.IsEditable)
            _lastFocusedInput = FindVisualChild<TextBox>(comboBox);
    }

    private void AdjustFocusedInput(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || _lastFocusedInput is null ||
            !decimal.TryParse(Convert.ToString(button.Tag, CultureInfo.InvariantCulture),
                NumberStyles.Number, CultureInfo.InvariantCulture, out var adjustment) ||
            !decimal.TryParse(_lastFocusedInput.Text, NumberStyles.Number,
                CultureInfo.CurrentCulture, out var current))
            return;

        var updated = current * (1m + adjustment);
        _lastFocusedInput.Text = updated.ToString("G29", CultureInfo.InvariantCulture);
        _lastFocusedInput.Focus();
        _lastFocusedInput.CaretIndex = _lastFocusedInput.Text.Length;
    }

    private void FocusPreviousInput(object sender, RoutedEventArgs e) => MoveInputFocus(-1);
    private void FocusNextInput(object sender, RoutedEventArgs e) => MoveInputFocus(1);

    private void MoveInputFocus(int direction)
    {
        var inputs = FindInputs(NewTradePageRoot).ToList();
        if (inputs.Count == 0) return;
        var index = _lastFocusedInput is null ? -1 : inputs.IndexOf(_lastFocusedInput);
        var next = (index + direction + inputs.Count) % inputs.Count;
        _lastFocusedInput = inputs[next];
        _lastFocusedInput.Focus();
        _lastFocusedInput.SelectAll();
    }

    private static IEnumerable<TextBox> FindInputs(DependencyObject parent)
    {
        foreach (var child in GetChildren(parent))
        {
            if (child is TextBox textBox && textBox.IsEnabled && !textBox.IsReadOnly)
                yield return textBox;
            else if (child is ComboBox comboBox && comboBox.IsEnabled && comboBox.IsEditable)
            {
                var editor = FindVisualChild<TextBox>(comboBox);
                if (editor is not null) yield return editor;
            }
            foreach (var nested in FindInputs(child))
                yield return nested;
        }
    }

    private static IEnumerable<DependencyObject> GetChildren(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            yield return VisualTreeHelper.GetChild(parent, i);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
}
