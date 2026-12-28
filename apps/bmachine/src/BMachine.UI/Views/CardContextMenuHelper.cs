using Avalonia.Controls;
using BMachine.UI.Models;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views;

/// <summary>
/// Context menu klik-kanan kartu Trello memakai ContextMenu + MenuItem standar
/// aplikasi (sama seperti menu Batch tree / Comment / Explorer).
/// </summary>
internal static class CardContextMenuHelper
{
    private static string CtxText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    public static ContextMenu? OpenForCard(BaseTrelloListViewModel vm, TrelloCard card, Control target)
    {
        if (card == null) return null;
        var menu = new ContextMenu();
        var items = new List<object>();

        MenuItem Item(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            return item;
        }

        items.Add(Item(CtxText("trellomsg.ctx.openDetail", "Open Details"), () =>
        {
            if (vm.SelectedCard == card && vm.IsDetailPanelOpen) return;
            if (vm.SelectCardCommand.CanExecute(card)) vm.SelectCardCommand.Execute(card);
        }));
        items.Add(Item(CtxText("trellomsg.ctx.duplicateChecklist", "Duplicate Checklist"), () =>
        {
            if (vm.DuplicateChecklistForCardCommand.CanExecute(card)) vm.DuplicateChecklistForCardCommand.Execute(card);
        }));
        items.Add(Item(CtxText("trellomsg.ctx.openIdInSheet", "Open ID in Spreadsheet"), () =>
        {
            if (!string.IsNullOrWhiteSpace(card.DisplayId) && vm.OpenSpreadsheetAndSearchCommand.CanExecute(card.DisplayId))
                vm.OpenSpreadsheetAndSearchCommand.Execute(card.DisplayId);
        }, !string.IsNullOrWhiteSpace(card.DisplayId)));
        items.Add(new Separator());
        items.Add(Item(CtxText("trellomsg.ctx.move", "Move…"), () =>
        {
            if (vm.StartMoveCardCommand.CanExecute(card)) vm.StartMoveCardCommand.Execute(card);
        }, !card.IsManual));
        items.Add(Item(CtxText("trellomsg.ctx.moveBatch", "Move Batch (Shift+Click)"), () =>
        {
            if (vm.StartBatchMoveForCardCommand.CanExecute(card)) vm.StartBatchMoveForCardCommand.Execute(card);
        }));

        menu.ItemsSource = items;
        menu.Open(target);
        return menu;
    }
}
