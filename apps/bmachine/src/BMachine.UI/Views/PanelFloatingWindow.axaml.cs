using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace BMachine.UI.Views;

/// <summary>Chrome only: the existing live workspace is supplied by its host.</summary>
public partial class PanelFloatingWindow : Window
{
    public PanelFloatingWindow()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public void SetPanel(string title, Control content)
    {
        Title = title;
        this.FindControl<TextBlock>("PanelTitle")!.Text = title;
        this.FindControl<ContentControl>("PanelContent")!.Content = content;
    }

    public void ReleasePanel() => this.FindControl<ContentControl>("PanelContent")!.Content = null;

    private void OnDragRegionPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
