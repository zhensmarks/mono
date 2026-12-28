using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using BMachine.UI.ViewModels;
using BMachine.UI.Services;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace BMachine.UI.Views;

/// <summary>
/// Tab TONE: simpan adjustment layer Photoshop (jumlah &amp; urutan) lalu
/// kirim ulang. Chip nomor menyimpan beberapa preset tone sekaligus.
/// </summary>
public partial class TonePanelView : UserControl
{
    private BatchViewModel? _trackedVm;

    public TonePanelView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => SubscribeActiveTabTracking();
        SubscribeActiveTabTracking();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void SubscribeActiveTabTracking()
    {
        var vm = ResolveBatchVm();
        if (ReferenceEquals(_trackedVm, vm)) return;

        if (_trackedVm != null)
        {
            _trackedVm.PropertyChanged -= OnVmPropertyChanged;
            _trackedVm.ToneTabs.CollectionChanged -= OnToneTabsChanged;
        }

        _trackedVm = vm;

        if (_trackedVm != null)
        {
            _trackedVm.PropertyChanged += OnVmPropertyChanged;
            _trackedVm.ToneTabs.CollectionChanged += OnToneTabsChanged;
        }

        UpdateActiveChips();
    }

    private void OnToneTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateActiveChips,
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BatchViewModel.ActiveToneTab))
            UpdateActiveChips();
    }

    private void UpdateActiveChips()
    {
        var active = _trackedVm?.ActiveToneTab;
        var chips = this.GetVisualDescendants()
            .OfType<Border>()
            .Where(b => b.Classes.Contains("toneChip"))
            .ToList();

        foreach (var chip in chips)
        {
            if (ReferenceEquals(chip.DataContext, active))
                chip.Classes.Add("toneTabActive");
            else
                chip.Classes.Remove("toneTabActive");
        }
    }

    private void OnToneChipPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border chip) return;
        if (chip.DataContext is not BatchViewModel.ToneTabItem tab) return;
        var vm = ResolveBatchVm();
        if (vm == null) return;

        var props = e.GetCurrentPoint(chip).Properties;

        if (props.IsMiddleButtonPressed)
        {
            vm.CloseToneTabCommand.Execute(tab);
            e.Handled = true;
            return;
        }

        if (props.IsRightButtonPressed)
        {
            ShowToneChipMenu(chip, tab, vm);
            e.Handled = true;
            return;
        }

        vm.SetActiveToneTabCommand.Execute(tab);
        e.Handled = true;
    }

    private void OnToneAddChipPressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint((Control?)sender).Properties;
        if (!props.IsLeftButtonPressed) return;

        ResolveBatchVm()?.AddToneTabCommand.Execute(null);
        e.Handled = true;
    }

    private void OnRemoveLayerClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not BatchViewModel.ToneLayerItem layer) return;
        ResolveBatchVm()?.RemoveToneLayerCommand.Execute(layer);
        e.Handled = true;
    }

    private void ShowToneChipMenu(Border chip, BatchViewModel.ToneTabItem tab, BatchViewModel vm)
    {
        var menu = new ContextMenu();

        var info = new MenuItem
        {
            Header = tab.Layers.Count == 0
                ? LocalizationRuntime.Current?.GetString("workflowextra.tone.emptyTab", "(empty tab)") ?? "(tab kosong)"
                : LocalizationRuntime.Current?.Format("workflowextra.tone.adjustmentLayers", "{0} adjustment layers", tab.Layers.Count) ?? $"{tab.Layers.Count} adjustment layer",
            IsEnabled = false
        };

        var delete = new MenuItem
        {
            Header = LocalizationRuntime.Current?.Format("workflowextra.tone.deleteTab", "Delete tab {0}", tab.Number) ?? $"Hapus tab {tab.Number}",
            IsEnabled = vm.ToneTabs.Count > 1
        };
        delete.Click += (_, _) => vm.CloseToneTabCommand.Execute(tab);

        menu.Items.Add(info);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        menu.Open(chip);
    }

    private BatchViewModel? ResolveBatchVm()
    {
        if (DataContext is DashboardViewModel dashboard)
            return dashboard.BatchVM;
        if (DataContext is BatchViewModel vm)
            return vm;
        return null;
    }
}
