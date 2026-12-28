using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.Messaging;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia;
using BMachine.UI.ViewModels;
using System.Collections.Generic;
using System.Linq;

namespace BMachine.UI.Views;

public partial class RevisionCardListView : UserControl
{
    public RevisionCardListView()
    {
        InitializeComponent();
        this.PointerPressed += OnRootPointerPressed;
    }

    private void OnRootPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsRightButtonPressed)
        {
            if (DataContext is RevisionCardListViewModel vm)
            {
                // If any panel is open, close it first
                if (vm.IsDetailPanelOpen || vm.IsCommentPanelOpen || vm.IsChecklistPanelOpen || vm.IsMovePanelOpen || vm.IsAttachmentPanelOpen)
                {
                    vm.IsDetailPanelOpen = false;
                    vm.IsCommentPanelOpen = false;
                    vm.IsChecklistPanelOpen = false;
                    vm.IsMovePanelOpen = false;
                    vm.IsAttachmentPanelOpen = false;
                    e.Handled = true;
                    return;
                }
                
                // Navigate Back using Message
                CommunityToolkit.Mvvm.Messaging.IMessenger messenger = CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default;
                messenger.Send(new BMachine.UI.Messages.NavigateBackMessage());
                e.Handled = true;
            }
        }
    }

    private void OnDetailPanelPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
         var props = e.GetCurrentPoint(sender as Visual).Properties;
         if (props.IsRightButtonPressed)
         {
             if (DataContext is RevisionCardListViewModel vm)
             {
                 vm.IsDetailPanelOpen = false;
                 if (vm.SelectedCard != null)
                 {
                     vm.SelectedCard.IsActive = false;
                     vm.SelectedCard = null;
                 }
                 e.Handled = true;
             }
         }
    }

    private void OnSubPanelPointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
         var props = e.GetCurrentPoint(sender as Visual).Properties;
         if (props.IsRightButtonPressed)
         {
             if (DataContext is RevisionCardListViewModel vm)
             {
                 // Close the sub-panel and return to Card Detail
                 vm.IsCommentPanelOpen = false;
                 vm.IsChecklistPanelOpen = false;
                 vm.IsMovePanelOpen = false;
                 vm.IsAttachmentPanelOpen = false;
                 if (vm.SelectedCard != null) vm.IsDetailPanelOpen = true;
                 e.Handled = true;
             }
         }
    }

    private void OnRootGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid grid) return;
        
        var commentPanel = this.FindControl<Border>("Part_CommentPanel");
        var checklistPanel = this.FindControl<Border>("Part_ChecklistPanel");
        var movePanel = this.FindControl<Border>("Part_MovePanel");
        var attachmentPanel = this.FindControl<Border>("Part_AttachmentPanel");
        var detailPanel = this.FindControl<Border>("Part_DetailPanel");
        var mainContent = this.FindControl<Grid>("Part_MainContent");

        if (commentPanel == null || mainContent == null) return;

        double threshold = 800; 
        bool isMobile = e.NewSize.Width < threshold;
        
        if (isMobile)
        {
            UpdatePanelForMobile(commentPanel);
            UpdatePanelForMobile(checklistPanel);
            UpdatePanelForMobile(movePanel);
            UpdatePanelForMobile(attachmentPanel);
            UpdatePanelForMobile(detailPanel);
        }
        else
        {
            UpdatePanelForDesktop(commentPanel);
            UpdatePanelForDesktop(checklistPanel);
            UpdatePanelForDesktop(movePanel);
            UpdatePanelForDesktop(attachmentPanel);
            UpdatePanelForDesktop(detailPanel);
        }
    }

    private void UpdatePanelForMobile(Border? panel)
    {
        if (panel == null) return;
        Grid.SetColumn(panel, 0); 
        panel.Width = double.NaN; 
        panel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        panel.Margin = new Avalonia.Thickness(0);
        if (Avalonia.Application.Current!.TryGetResource("AppBackgroundBrush", out var res) && res is Avalonia.Media.IBrush brush)
        {
             panel.Background = brush;
        }
    }

    private void UpdatePanelForDesktop(Border? panel)
    {
        if (panel == null) return;
        Grid.SetColumn(panel, 1);
        panel.Width = 400;
        panel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        panel.Margin = new Avalonia.Thickness(0);
        // Ensure solid background for embedded view
        if (Application.Current!.TryGetResource("AppBackgroundBrush", out var res) && res is IBrush brush)
        {
             panel.Background = brush;
        }
    }

    private void AutoCompleteBox_GotFocus(object? sender, GotFocusEventArgs e)
    {
        if (sender is AutoCompleteBox acb)
        {
            BMachine.UI.Controls.AutoCompleteBoxHelper.OnGotFocus(acb, e);
        }
    }

    private void OnNextViewClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        object? sourceWindow = null;
        if (this.VisualRoot is BMachine.UI.Views.CardListWindow win)
        {
            sourceWindow = win;
        }
        WeakReferenceMessenger.Default.Send(new BMachine.UI.Messages.NavigateToNextTrelloViewMessage("Revisi", sourceWindow));
    }

    private void OnOpenCommentWindowClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is BaseTrelloListViewModel vm)
        {
            var win = new CommentWindow
            {
                DataContext = vm
            };
            win.Show();
            
            // Optional: Close the inline panel if desired. 
            // For now, let's keep it open or maybe close it to avoid confusion?
            // "saat saya sedang kerjakan yang ada di komentar saya bisa langsung scroll tanpa harus di klik dulu untuk fokus atau dia kehilangan fokus setelah beberapa lama membuatnya menjadi harus ke atas lagi"
            // The user wants a persistent window. Closing the panel seems appropriate to avoid clutter.
            vm.IsCommentPanelOpen = false;
        }
    }

    private Vector _savedCommentScrollOffset;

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
        // Only save/restore scroll when comments are intentionally reloaded, NOT on click or focus.
        if (e.PropertyName == nameof(BaseTrelloListViewModel.IsLoadingComments))
        {
             if (DataContext is BaseTrelloListViewModel vm)
             {
                 var scrollViewer = this.FindControl<ScrollViewer>("Part_CommentScrollViewer");
                 if (scrollViewer == null) return;

                 if (vm.IsLoadingComments)
                 {
                     // Save BEFORE the reload begins
                     _savedCommentScrollOffset = scrollViewer.Offset;
                 }
                 else
                 {
                     // Restore ONLY if we had a real saved position from a reload
                     if (_savedCommentScrollOffset.Y > 0)
                     {
                         Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => 
                         {
                             scrollViewer.Offset = _savedCommentScrollOffset;
                         }, Avalonia.Threading.DispatcherPriority.Loaded);
                     }
                 }
             }
        }
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        this.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, OnCardDragPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        this.AddHandler(Control.ContextRequestedEvent, OnCardContextRequested, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        this.AddHandler(Avalonia.Input.InputElement.PointerMovedEvent, OnCardDragPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        this.AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent, OnCardDragPointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        this.AddHandler(Avalonia.Input.InputElement.PointerCaptureLostEvent, OnCardDragPointerCaptureLost, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        this.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnCardDragKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        var textBox = this.FindControl<TextBox>("Part_CommentTextBox");
        if (textBox != null)
        {
            textBox.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, CommentTextBox_KeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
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

        this.AddHandler(
            Avalonia.Controls.Control.RequestBringIntoViewEvent,
            OnRequestBringIntoView,
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true);

        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.Deactivated -= OnWindowDeactivated;
            window.Activated -= OnWindowActivated;
            window.Deactivated += OnWindowDeactivated;
            window.Activated += OnWindowActivated;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        this.RemoveHandler(
            Avalonia.Controls.Control.RequestBringIntoViewEvent,
            OnRequestBringIntoView);
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.Deactivated -= OnWindowDeactivated;
            window.Activated -= OnWindowActivated;
        }
        CancelCardDrag();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnRequestBringIntoView(object? sender, Avalonia.Controls.RequestBringIntoViewEventArgs e)
    {
        e.Handled = true;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        var scrollViewer = this.FindControl<ScrollViewer>("Part_CommentScrollViewer");
        if (scrollViewer != null)
            _savedCommentScrollOffset = scrollViewer.Offset;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (_savedCommentScrollOffset.Y > 0)
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                var scrollViewer = this.FindControl<ScrollViewer>("Part_CommentScrollViewer");
                if (scrollViewer != null)
                    scrollViewer.Offset = _savedCommentScrollOffset;
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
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
        vm.HandleCommentTextChanged(tb.Text ?? "", tb.CaretIndex);
    }

    private async System.Threading.Tasks.Task<IReadOnlyList<string>> PickAttachmentFilesAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return System.Array.Empty<string>();
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("trellobase.selectImagesToAttachTitle", "Select Images to Attach") ?? "Select Images to Attach",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                Avalonia.Platform.Storage.FilePickerFileTypes.ImageAll,
                new Avalonia.Platform.Storage.FilePickerFileType("All Files") { Patterns = new[] { "*.*" } }
            }
        });
        return files.Select(f => f.Path.LocalPath).ToList();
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

            if (formats.Contains(Avalonia.Input.DataFormats.Files))
            {
                var data = await topLevel.Clipboard.GetDataAsync(Avalonia.Input.DataFormats.Files);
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
                if (formats.Contains(format))
                {
                    var data = await topLevel.Clipboard.GetDataAsync(format);
                    if (data is byte[] bytes)
                    {
                        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"paste_{System.Guid.NewGuid()}.png");
                        await System.IO.File.WriteAllBytesAsync(tempFile, bytes);
                        vm.AddAttachmentFromPath(tempFile);
                        return;
                    }
                    if (data is Avalonia.Media.Imaging.Bitmap bitmap)
                    {
                        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"paste_{System.Guid.NewGuid()}.png");
                        bitmap.Save(tempFile);
                        vm.AddAttachmentFromPath(tempFile);
                        return;
                    }
                }
            }
        }
        catch { /* Ignore clipboard errors */ }
    }

    // ===== Ghost drag ala Trello Rust =====
    // Pointer-driven (bukan OLE DragDrop): ghost kartu miring ~3° mengikuti kursor,
    // kartu asli jadi placeholder gap, daftar di-preview reorder live, Esc membatalkan
    // dan mengembalikan urutan snapshot, lepas = PUT pos ke API.
    private Point? _cardPressPoint;
    private Point _cardGrabOffset;
    private BMachine.UI.Models.TrelloCard? _pressedCard;
    private BMachine.UI.Models.TrelloCard? _dragCard;
    private List<BMachine.UI.Models.TrelloCard>? _dragOriginalOrder;
    private IPointer? _dragPointer;
    private RenderTargetBitmap? _ghostBitmap;
    private bool _dragActive;
    private bool _dragCancelled;
    private bool _dragMoved;
    private bool _suppressCardClick;
    private DateTime _suppressClickUntil;

    private void OnCardButtonClick(object? sender, RoutedEventArgs e)
    {
        // CheckBox raises its own bubbling Button.Click. Only the row button opens detail.
        if (!ReferenceEquals(e.Source, sender)) return;
        if (sender is Control { DataContext: BMachine.UI.Models.TrelloCard card } &&
            DataContext is BMachine.UI.ViewModels.BaseTrelloListViewModel vm)
        {
            if (_suppressCardClick)
            {
                bool recent = DateTime.UtcNow < _suppressClickUntil;
                _suppressCardClick = false;
                if (recent) return;
            }
            if (vm.SelectCardCommand.CanExecute(card))
                vm.SelectCardCommand.Execute(card);
        }
    }

    private static bool IsInsideCheckBox(Visual? from, Visual stopAt)
    {
        Visual? v = from;
        while (v != null && !ReferenceEquals(v, stopAt))
        {
            if (v is CheckBox) return true;
            v = v.GetVisualParent();
        }
        return false;
    }

    private BMachine.UI.Models.TrelloCard? FindCardFrom(Visual? from)
    {
        Visual? v = from;
        while (v != null && !ReferenceEquals(v, this))
        {
            if (v is Control c && c.DataContext is BMachine.UI.Models.TrelloCard card)
                return card;
            v = v.GetVisualParent();
        }
        return null;
    }

    private Border? FindCardContainer(Visual? from)
    {
        Visual? v = from;
        while (v != null && !ReferenceEquals(v, this))
        {
            if (v is Border b && b.Name == "CardContainer")
                return b;
            v = v.GetVisualParent();
        }
        return null;
    }

    private Border? FindCardContainerFor(BMachine.UI.Models.TrelloCard card)
    {
        foreach (var c in this.GetVisualDescendants())
        {
            if (c is Border b && b.Name == "CardContainer" && ReferenceEquals(b.DataContext, card))
                return b;
        }
        return null;
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Handled) return;
        var card = FindCardFrom(e.Source as Visual);
        if (card == null || card.IsSeparator || DataContext is not BMachine.UI.ViewModels.BaseTrelloListViewModel vm) return;
        var target = FindCardContainer(e.Source as Visual) as Control ?? this;
        CardContextMenuHelper.OpenForCard(vm, card, target);
        e.Handled = true;
    }

    private void OnCardDragPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed || IsInsideCheckBox(e.Source as Visual, this)) return;
        var card = FindCardFrom(e.Source as Visual);
        if (card == null || card.IsSeparator) return;

        // Shift + klik kiri = toggle multi-select kartu (ala Trello), tanpa mengosongkan seleksi lain.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (DataContext is BMachine.UI.ViewModels.BaseTrelloListViewModel svm)
            {
                card.IsSelected = !card.IsSelected;
                if (svm.SelectionChangedCommand.CanExecute(null))
                    svm.SelectionChangedCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        var row = FindCardContainer(e.Source as Visual) ?? FindCardContainerFor(card);
        if (row == null) return;
        _cardGrabOffset = e.GetPosition(row); // Before the row button applies its pressed transform.
        _pressedCard = card;
        _cardPressPoint = e.GetPosition(this);
        _dragPointer = e.Pointer;
    }

    private void OnCardDragPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragActive)
        {
            if (_cardPressPoint is not Point start || _pressedCard == null) return;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _cardPressPoint = null; _pressedCard = null; return;
            }
            var pos = e.GetPosition(this);
            if (System.Math.Abs(pos.X - start.X) < 6 && System.Math.Abs(pos.Y - start.Y) < 6) return;
            StartCardDrag(e);
            if (!_dragActive) return;
        }

        MoveCardDrag(e.GetPosition(Part_RootGrid));
    }

    private IDisposable? _dragFocusScope;

    private void StartCardDrag(PointerEventArgs e)
    {
        if (DataContext is not BMachine.UI.ViewModels.BaseTrelloListViewModel vm || _pressedCard == null) return;
        var card = _pressedCard;
        var container = FindCardContainerFor(card) ?? FindCardContainer(e.Source as Visual);
        if (container != null && container.Bounds.Width > 0 && container.Bounds.Height > 0)
        {
            int pw = System.Math.Max(1, (int)System.Math.Round(container.Bounds.Width));
            int ph = System.Math.Max(1, (int)System.Math.Round(container.Bounds.Height));
            var bmp = new RenderTargetBitmap(new PixelSize(pw, ph), new Vector(96, 96));
            bmp.Render(container);
            _ghostBitmap?.Dispose();
            _ghostBitmap = bmp;
            Part_DragGhost.Width = container.Bounds.Width;
            Part_DragGhost.Height = container.Bounds.Height;
            Part_DragGhostImage.Source = bmp;
            Part_DragGhost.RenderTransformOrigin = new RelativePoint(_cardGrabOffset, RelativeUnit.Absolute);
            Part_DragGhost.Begin();
            container.Classes.Add("dragging");
        }

        _dragCard = card;
        _dragOriginalOrder = vm.Cards.ToList();
        _dragActive = true;
        _dragCancelled = false;
        _dragMoved = false;
        _cardPressPoint = null;
        _pressedCard = null;
        // The card button is recycled by the live reorder. Keep Escape routed to the list.
        _dragFocusScope = SetValue(FocusableProperty, true, Avalonia.Data.BindingPriority.Animation);
        Focus();
        _dragPointer?.Capture(this);

        LayoutUpdated += OnDragPreviewLayoutUpdated;
    }

    private void MoveCardDrag(Point pointer)
    {
        if (DataContext is not BMachine.UI.ViewModels.BaseTrelloListViewModel vm || _dragCard == null) return;
        Part_DragGhost.Track(pointer);
        if (!vm.Cards.Contains(_dragCard)) return;

        // Hitung slot sisip dari posisi Y pointer terhadap kartu lain (tanpa kartu yang di-drag).
        var others = vm.Cards.Where(c => !ReferenceEquals(c, _dragCard)).ToList();
        int insertion = others.Count;
        for (int i = 0; i < others.Count; i++)
        {
            var other = others[i];
            if (other.IsSeparator) continue;
            var c = FindCardContainerFor(other);
            if (c == null || c.Bounds.Height <= 0) continue;
            var pt = c.TranslatePoint(default, Part_RootGrid);
            if (pt == null) continue;
            double mid = pt.Value.Y + c.Bounds.Height / 2;
            if (pointer.Y < mid) { insertion = i; break; }
        }

        int oldIndex = vm.Cards.IndexOf(_dragCard);
        if (oldIndex >= 0 && insertion != oldIndex && insertion >= 0 && insertion < vm.Cards.Count)
        {
            vm.Cards.Move(oldIndex, insertion);
            _dragMoved = true;
            var nc = FindCardContainerFor(_dragCard);
            if (nc != null && !nc.Classes.Contains("dragging")) nc.Classes.Add("dragging");
        }
        ShowDropLineForDragged();
    }

    private void OnDragPreviewLayoutUpdated(object? sender, EventArgs e) => ShowDropLineForDragged();

    private void ShowDropLineForDragged() => Part_MechaSlot.Follow(
        _dragCard == null ? null : FindCardContainerFor(_dragCard), Part_DropLine, Part_RootGrid);

    private void RestoreDragOrder(BMachine.UI.ViewModels.BaseTrelloListViewModel vm)
    {
        if (_dragOriginalOrder == null || _dragCard == null) return;
        for (int i = 0; i < _dragOriginalOrder.Count && i < vm.Cards.Count; i++)
        {
            var want = _dragOriginalOrder[i];
            if (!ReferenceEquals(vm.Cards[i], want))
            {
                int cur = vm.Cards.IndexOf(want);
                if (cur >= 0 && cur != i) vm.Cards.Move(cur, i);
            }
        }
    }

    private void CommitDragPosition(BMachine.UI.ViewModels.BaseTrelloListViewModel vm)
    {
        if (_dragCard == null || !vm.Cards.Contains(_dragCard)) return;
        int idx = vm.Cards.IndexOf(_dragCard);
        if (idx < 0 || _dragOriginalOrder?.IndexOf(_dragCard) == idx) return;
        double newPos;
        if (idx == 0) newPos = vm.Cards.Count > 1 ? vm.Cards[1].Pos / 2.0 : 10000;
        else if (idx == vm.Cards.Count - 1) newPos = vm.Cards[idx - 1].Pos + 10000;
        else newPos = (vm.Cards[idx - 1].Pos + vm.Cards[idx + 1].Pos) / 2.0;
        _dragCard.Pos = newPos;
        if (vm.UpdateCardPositionCommand.CanExecute(_dragCard))
        {
            if (FindCardContainerFor(_dragCard) is { } landed) TrelloSakugaBeat.Play(landed, "gachan");
            vm.UpdateCardPositionCommand.Execute(_dragCard);
        }
    }

    private void EndCardDragVisual()
    {
        LayoutUpdated -= OnDragPreviewLayoutUpdated;
        Part_DragGhost.End();
        Part_DragGhostImage.Source = null;
        _ghostBitmap?.Dispose();
        _ghostBitmap = null;
        Part_MechaSlot.Follow(null, Part_DropLine, Part_RootGrid);
        if (_dragCard != null)
        {
            var container = FindCardContainerFor(_dragCard);
            container?.Classes.Remove("dragging");
        }
        _dragActive = false;
        // The live move can recycle the original button. Resolve the current card target.
        if (IsFocused && _dragCard is { } focusCard)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (TopLevel.GetTopLevel(this) is not { } owner || _dragActive) return;
                var focused = owner.FocusManager?.GetFocusedElement();
                if (focused == null || ReferenceEquals(focused, this))
                    FindCardContainerFor(focusCard)?.FindAncestorOfType<Button>()?.Focus();
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        _dragFocusScope?.Dispose();
        _dragFocusScope = null;
    }

    private void CancelCardDrag()
    {
        if (!_dragActive) return;
        if (DataContext is BMachine.UI.ViewModels.BaseTrelloListViewModel vm)
            RestoreDragOrder(vm);
        EndCardDragVisual();
        _dragPointer?.Capture(null);
        _dragPointer = null;
        _dragCard = null;
        _dragOriginalOrder = null;
        _dragMoved = false;
        _dragCancelled = false;
    }

    private void OnCardDragKeyDown(object? sender, KeyEventArgs e)
    {
        if (_dragActive && e.Key == Key.Escape)
        {
            _suppressCardClick = true;
            _suppressClickUntil = DateTime.UtcNow.AddMilliseconds(300);
            CancelCardDrag();
            e.Handled = true;
        }
    }

    private void OnCardDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragActive)
        {
            if (DataContext is BMachine.UI.ViewModels.BaseTrelloListViewModel vm)
            {
                if (_dragCancelled) RestoreDragOrder(vm);
                else if (_dragMoved) CommitDragPosition(vm);
            }
            _suppressCardClick = true;
            _suppressClickUntil = DateTime.UtcNow.AddMilliseconds(300);
            EndCardDragVisual();
            e.Pointer.Capture(null);
            _dragPointer = null;
            _dragCard = null;
            _dragOriginalOrder = null;
            _dragMoved = false;
            _dragCancelled = false;
        }
        _cardPressPoint = null;
        _pressedCard = null;
        _dragPointer = null;
    }

    private void OnCardDragPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragActive) CancelCardDrag();
        _cardPressPoint = null;
        _pressedCard = null;
        _dragPointer = null;
    }

    // Event DragDrop lama tetap ada karena masih direferensikan oleh XAML kartu.
    private void OnCardDragLeave(object? sender, DragEventArgs e) { }
    private void OnCardDragOver(object? sender, DragEventArgs e) { e.DragEffects = DragDropEffects.None; }
    private void OnCardDrop(object? sender, DragEventArgs e) { }
}
