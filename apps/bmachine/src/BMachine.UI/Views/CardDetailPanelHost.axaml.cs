using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Views;

public partial class CardDetailPanelHost : UserControl
{
    public CardDetailPanelHost()
    {
        InitializeComponent();
        CompactCommentComposer.Attach(CommentsViewport, ComposerArea, ComposerToggle, Part_CommentTextBox);
        // Teks deskripsi/komentar yang gain focus memicu BringIntoView berulang di
        // ScrollViewer bersarang: offset melompat saat memilih teks = flicker.
        this.FindControl<ScrollViewer>("Part_DetailScrollViewer")?.AddHandler(
            Control.RequestBringIntoViewEvent,
            (_, e) => e.Handled = true,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        var descriptionScroll = this.FindControl<ScrollViewer>("Part_DescriptionScrollViewer");
        if (descriptionScroll != null) ScrollViewer.SetIsScrollChainingEnabled(descriptionScroll, false);
        this.AddHandler(InputElement.KeyDownEvent, OnCardDetailKeyDown, RoutingStrategies.Tunnel);
        var detailPanel = this.FindControl<Border>("Part_DetailPanel");
        if (detailPanel != null) detailPanel.SizeChanged += OnDetailPanelSizeChanged;
    }

    private void OnDetailPanelSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var header = this.FindControl<ScrollViewer>("Part_DetailHeaderScroll");
        if (header == null) return;
        // Sisakan ruang minimal untuk area Description agar tetap terlihat saat window kecil.
        header.MaxHeight = Math.Max(80, e.NewSize.Height - 200);
    }

    private void OnCardDetailKeyDown(object? sender, KeyEventArgs e)
    {
        var isCtrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!isCtrl || e.Key != Key.F) return;
        if (DataContext is not BaseTrelloListViewModel vm) return;
        vm.IsCardSearchOpen = true;
        FocusCardSearchBox();
        e.Handled = true;
    }

    private void FocusCardSearchBox()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var box = this.FindControl<TextBox>("Part_CardSearchBox");
            box?.Focus();
            box?.SelectAll();
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    private void OnCardSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not BaseTrelloListViewModel vm) return;
        if (e.Key == Key.Enter)
        {
            vm.NextCardSearchResultCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CloseCardSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        var textBox = this.FindControl<TextBox>("Part_CommentTextBox");
        if (textBox != null)
        {
            textBox.AddHandler(InputElement.KeyDownEvent, CommentTextBox_KeyDown, RoutingStrategies.Tunnel);
            textBox.PropertyChanged -= CommentTextBox_PropertyChanged;
            textBox.PropertyChanged += CommentTextBox_PropertyChanged;

            DragDrop.SetAllowDrop(textBox, true);
            textBox.AddHandler(DragDrop.DragOverEvent, OnAttachDragOver);
            textBox.AddHandler(DragDrop.DropEvent, OnAttachDrop);
        }

        var attachButton = this.FindControl<Button>("Part_InlineAttachButton");
        if (attachButton != null)
        {
            DragDrop.SetAllowDrop(attachButton, true);
            attachButton.AddHandler(DragDrop.DragOverEvent, OnAttachDragOver);
            attachButton.AddHandler(DragDrop.DropEvent, OnAttachDrop);
        }

        var moveBoardBox = this.FindControl<AutoCompleteBox>("Part_MoveBoardBox");
        if (moveBoardBox != null) BMachine.UI.Controls.AutoCompleteBoxHelper.Hook(moveBoardBox);

        var checklistBox = this.FindControl<AutoCompleteBox>("Part_ChecklistSourceBox");
        if (checklistBox != null) BMachine.UI.Controls.AutoCompleteBoxHelper.Hook(checklistBox);

        var moveListBox = this.FindControl<AutoCompleteBox>("Part_MoveListBox");
        if (moveListBox != null) BMachine.UI.Controls.AutoCompleteBoxHelper.Hook(moveListBox);

    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        var textBox = this.FindControl<TextBox>("Part_CommentTextBox");
        if (textBox != null)
        {
            textBox.RemoveHandler(InputElement.KeyDownEvent, CommentTextBox_KeyDown);
            textBox.PropertyChanged -= CommentTextBox_PropertyChanged;
            textBox.RemoveHandler(DragDrop.DragOverEvent, OnAttachDragOver);
            textBox.RemoveHandler(DragDrop.DropEvent, OnAttachDrop);
        }

        var attachButton = this.FindControl<Button>("Part_InlineAttachButton");
        if (attachButton != null)
        {
            attachButton.RemoveHandler(DragDrop.DragOverEvent, OnAttachDragOver);
            attachButton.RemoveHandler(DragDrop.DropEvent, OnAttachDrop);
        }

        if (DataContext is BaseTrelloListViewModel vm)
            vm.PropertyChanged -= ViewModel_PropertyChanged;

        base.OnDetachedFromVisualTree(e);
    }

    private void OnMoveBoardBoxGotFocus(object? sender, GotFocusEventArgs e)
    {
        if (DataContext is BaseTrelloListViewModel vm) vm.BeginMoveBoardSearch();
    }

    private async void OnMoveBoardBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        await System.Threading.Tasks.Task.Delay(150);
        if (sender is not AutoCompleteBox box || box.IsKeyboardFocusWithin) return;
        if (DataContext is BaseTrelloListViewModel vm && vm.IsMovePanelOpen)
            vm.RestoreDefaultMoveBoardIfUnselected();
    }

    private void OnChecklistItemTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox { DataContext: TrelloChecklist checklist }) return;
        if (DataContext is BaseTrelloListViewModel vm)
        {
            vm.AddCheckItemCommand.Execute(checklist);
            e.Handled = true;
        }
    }

    private void OnDetailPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(sender as Visual).Properties;
        if (!props.IsRightButtonPressed || DataContext is not BaseTrelloListViewModel vm) return;

        vm.IsDetailPanelOpen = false;
        if (vm.SelectedCard != null)
        {
            vm.SelectedCard.IsActive = false;
            vm.SelectedCard = null;
        }
        e.Handled = true;
    }

    private void OnSubPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(sender as Visual).Properties;
        if (!props.IsRightButtonPressed || DataContext is not BaseTrelloListViewModel vm) return;

        vm.IsCommentPanelOpen = false;
        vm.IsChecklistPanelOpen = false;
        vm.IsMovePanelOpen = false;
        vm.IsAttachmentPanelOpen = false;
        if (vm.SelectedCard != null) vm.IsDetailPanelOpen = true;
        e.Handled = true;
    }

    private async void OnOpenCommentWindowClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BaseTrelloListViewModel vm) return;
        var card = vm.SelectedCard;
        if (card == null) return;

        // Muat comment card yang DIKLIK dulu, baru jendelanya dibuka,
        // supaya jendela tidak menampilkan comment card lain yang terakhir dimuat.
        await vm.PrepareCommentsForWindowAsync(card);

        var win = new CommentWindow
        {
            DataContext = vm
        };
        win.Show();
        vm.IsCommentPanelOpen = false;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is BaseTrelloListViewModel vm)
        {
            vm.PropertyChanged -= ViewModel_PropertyChanged;
            vm.PropertyChanged += ViewModel_PropertyChanged;
            vm.PickAttachmentFilesFunc = PickAttachmentFilesAsync;
            _ = vm.LoadBoardMembers();
        }
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (DataContext is not BaseTrelloListViewModel vm) return;

        // Reset teks AutoCompleteBox saat SelectedItem berubah ke null
        if (e.PropertyName == nameof(BaseTrelloListViewModel.SelectedMoveBoard))
        {
            if (vm.SelectedMoveBoard == null)
            {
                var boardBox = this.FindControl<AutoCompleteBox>("Part_MoveBoardBox");
                if (boardBox != null) boardBox.Text = "";
            }
        }

        if (e.PropertyName == nameof(BaseTrelloListViewModel.SelectedMoveList))
        {
            if (vm.SelectedMoveList == null)
            {
                var listBox = this.FindControl<AutoCompleteBox>("Part_MoveListBox");
                if (listBox != null) listBox.Text = "";
            }
        }

        // Reset semua saat Move Panel ditutup
        if (e.PropertyName == nameof(BaseTrelloListViewModel.IsCardSearchOpen) && vm.IsCardSearchOpen)
        {
            FocusCardSearchBox();
        }

        if (e.PropertyName == nameof(BaseTrelloListViewModel.IsMovePanelOpen))
        {
            if (!vm.IsMovePanelOpen)
            {
                var boardBox = this.FindControl<AutoCompleteBox>("Part_MoveBoardBox");
                var listBox = this.FindControl<AutoCompleteBox>("Part_MoveListBox");
                if (boardBox != null) boardBox.Text = "";
                if (listBox != null) listBox.Text = "";
            }
        }

        // Reset AutoCompleteBox checklist saat tertutup
        if (e.PropertyName == nameof(BaseTrelloListViewModel.SelectedSourceChecklist))
        {
            if (vm.SelectedSourceChecklist == null)
            {
                var checklistBox = this.FindControl<AutoCompleteBox>("Part_ChecklistSourceBox");
                if (checklistBox != null) checklistBox.Text = "";
            }
        }
    }

    private async System.Threading.Tasks.Task<IReadOnlyList<string>> PickAttachmentFilesAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return Array.Empty<string>();

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Select Images to Attach",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                Avalonia.Platform.Storage.FilePickerFileTypes.ImageAll,
                new Avalonia.Platform.Storage.FilePickerFileType("All Files") { Patterns = new[] { "*.*" } }
            }
        });

        return files.Select(f => f.Path.LocalPath).ToList();
    }

    private async void CommentTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        bool isCmdOrCtrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);

        if (isCmdOrCtrl && e.Key == Key.C)
        {
            if (sender is TextBox tb && !string.IsNullOrEmpty(tb.SelectedText))
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel?.Clipboard != null)
                {
                    await topLevel.Clipboard.SetTextAsync(tb.SelectedText);
                    e.Handled = true;
                }
            }
        }
        else if (isCmdOrCtrl && e.Key == Key.V)
        {
            _ = HandleClipboardPaste();
        }
    }

    private void CommentTextBox_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty) return;
        if (sender is not TextBox tb || DataContext is not BaseTrelloListViewModel vm) return;
        var text = tb.Text ?? "";
        var caret = tb.CaretIndex;
        vm.HandleCommentTextChanged(text, caret);
    }

    private void OnAttachDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnAttachDrop(object? sender, DragEventArgs e)
    {
        if (!e.Data.Contains(DataFormats.Files)) return;
        if (DataContext is not BaseTrelloListViewModel vm) return;
        var files = e.Data.GetFiles()?.ToList();
        if (files == null || files.Count == 0) return;
        foreach (var file in files)
            vm.AddAttachmentFromPath(file.Path.LocalPath);
    }

    private async System.Threading.Tasks.Task HandleClipboardPaste()
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard == null) return;
            var formats = await topLevel.Clipboard.GetFormatsAsync();
            if (formats == null) return;
            if (DataContext is not BaseTrelloListViewModel vm) return;

            if (formats.Contains(DataFormats.Files))
            {
                var data = await topLevel.Clipboard.GetDataAsync(DataFormats.Files);
                if (data is IEnumerable<Avalonia.Platform.Storage.IStorageItem> items)
                {
                    foreach (var item in items)
                        vm.AddAttachmentFromPath(item.Path.LocalPath);
                    return;
                }
            }

            string[] imageFormats = { "PNG", "image/png", "JPEG", "image/jpeg", "public.png", "public.jpeg", "Avalonia.Media.Imaging.Bitmap" };
            foreach (var format in imageFormats)
            {
                if (!formats.Contains(format)) continue;
                var data = await topLevel.Clipboard.GetDataAsync(format);
                if (data is byte[] bytes)
                {
                    var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"paste_{Guid.NewGuid()}.png");
                    await System.IO.File.WriteAllBytesAsync(tempFile, bytes);
                    vm.AddAttachmentFromPath(tempFile);
                    return;
                }
                if (data is Avalonia.Media.Imaging.Bitmap bitmap)
                {
                    var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"paste_{Guid.NewGuid()}.png");
                    bitmap.Save(tempFile);
                    vm.AddAttachmentFromPath(tempFile);
                    return;
                }
            }
        }
        catch (System.Exception failure){ BMachine.Core.Diagnostics.FailureDiagnostics.TryWrite("WARNING", "CardDetailPanelHost", "HandleClipboardPaste", failure);  /* Ignore clipboard errors */ }
    }
}
