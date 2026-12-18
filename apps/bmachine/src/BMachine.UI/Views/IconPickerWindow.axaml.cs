using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class IconPickerWindow : Window
{
    public IconPickerViewModel Picker { get; }
    public IconPickerWindow() : this(null) { }
    public IconPickerWindow(string? selectedKey)
    {
        InitializeComponent();
        Picker = new IconPickerViewModel(selectedKey);
        DataContext = Picker;
    }
    protected override void OnOpened(System.EventArgs e)
    {
        base.OnOpened(e);
        CompactDialogSizing.FitToScreen(this);
    }
    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
            e.Handled = true;
        }
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            Close(Picker.Cancel());
            e.Handled = true;
        }
    }
    private void OnIconClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key } && Picker.Select(key) is string selected)
            Close(selected);
    }
    private void OnClearClick(object? sender, RoutedEventArgs e) => Close(Picker.Clear());
    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(Picker.Cancel());
}

