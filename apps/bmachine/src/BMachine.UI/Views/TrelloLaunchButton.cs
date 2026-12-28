using System.Windows.Input;
using Avalonia.Controls;
using BMachine.UI.ViewModels;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.Views;

public sealed class TrelloLaunchButton : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    public ICommand LaunchCommand { get; }
    // Enter is consumed even while sending is unavailable; only Shift+Enter adds a line.
    public TrelloLaunchButton() => LaunchCommand = new RelayCommand(() =>
    {
        if (IsEffectivelyEnabled && Command?.CanExecute(CommandParameter) == true)
            OnClick();
    });
    protected override void OnClick()
    {
        if (!IsEffectivelyEnabled || Command?.CanExecute(CommandParameter) != true) return;
        if (DataContext is BaseTrelloListViewModel { SelectedCard: not null } vm &&
            (!string.IsNullOrWhiteSpace(vm.NewCommentText) || vm.HasPendingAttachments) && Command?.CanExecute(CommandParameter) == true)
            TrelloSakugaBeat.Play(this, "doon");
        base.OnClick(); // same routed click/command for mouse, button activation and composer Enter
    }
}
