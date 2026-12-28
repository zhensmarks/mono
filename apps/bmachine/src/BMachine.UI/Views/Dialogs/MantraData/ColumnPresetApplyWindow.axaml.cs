using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using BMachine.UI.Models.MantraData;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views.Dialogs.MantraData;

/// <summary>
/// Dialog penerapan preset Atur Kolom ke beberapa sheet: pilih preset,
/// pratinjau per sheet (dihitung ulang oleh VM lewat previewBuilder), lalu
/// terapkan ke sheet terpilih. Dialog tidak mengubah data apa pun — hanya
/// mengumpulkan pilihan; VM (ApplyColumnPresetAsync) yang menerapkan.
/// </summary>
public partial class ColumnPresetApplyWindow : MantraDialogBase
{
    private readonly Func<ColumnPreset, bool, List<ColumnPresetSheetPreviewRow>> _previewBuilder;
    private bool _overwriteAllowed;

    public bool Confirmed { get; private set; }
    public ColumnPreset? SelectedPreset { get; private set; }
    public IReadOnlyList<string> SelectedSheetNames { get; private set; } = Array.Empty<string>();
    public bool OverwriteAllowed => _overwriteAllowed;

    public ColumnPresetApplyWindow(
        IReadOnlyList<ColumnPreset> presets,
        Func<ColumnPreset, bool, List<ColumnPresetSheetPreviewRow>> previewBuilder)
    {
        InitializeComponent();
        _previewBuilder = previewBuilder;

        CmbPreset.ItemsSource = presets.ToList();
        if (presets.Count > 0)
            CmbPreset.SelectedIndex = 0;
    }

    private void OnPresetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RebuildPreviews();
    }

    private void OnOverwriteChanged(object? sender, RoutedEventArgs e)
    {
        RebuildPreviews();
    }

    private void RebuildPreviews()
    {
        if (CmbPreset == null || LstSheets == null) return;
        if (CmbPreset.SelectedItem is not ColumnPreset preset) return;

        _overwriteAllowed = ChkOverwrite?.IsChecked == true;
        var rows = _previewBuilder(preset, _overwriteAllowed);
        LstSheets.ItemsSource = rows;
        UpdateApplyButton(rows);
    }

    private void UpdateApplyButton(List<ColumnPresetSheetPreviewRow> rows)
    {
        if (BtnApply == null) return;
        bool anyReady = rows.Any(r => r.IsAllowed && r.IsSelected);
        BtnApply.IsEnabled = anyReady;
    }

    private void OnApplyClick(object? sender, RoutedEventArgs e)
    {
        if (CmbPreset.SelectedItem is not ColumnPreset preset) return;
        if (LstSheets.ItemsSource is not IEnumerable<ColumnPresetSheetPreviewRow> rows) return;

        var selected = rows
            .Where(r => r.IsAllowed && r.IsSelected)
            .Select(r => r.SheetName)
            .ToList();
        if (selected.Count == 0) return;

        SelectedPreset = preset;
        SelectedSheetNames = selected;
        _overwriteAllowed = ChkOverwrite?.IsChecked == true;
        Confirmed = true;
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close(false);
    }
}
