using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

public partial class ForjaRegulerView : UserControl
{
    public ForjaRegulerView() => InitializeComponent();
    private void OnSchoolDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ForjaRegulerViewModel vm && sender is Control { DataContext: ForjaSchoolRow row })
        {
            vm.OpenSchoolCommand.Execute(row);
            e.Handled = true;
        }
    }
    private void OnOpenExplorer(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Retain the entire original multi-tab Explorer and its existing independent-window API.
        var dashboard = this.GetVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<DashboardViewModel>().FirstOrDefault();
        dashboard?.OutputExplorerVM?.NewExplorerWindowCommand.Execute(null);
    }
}
