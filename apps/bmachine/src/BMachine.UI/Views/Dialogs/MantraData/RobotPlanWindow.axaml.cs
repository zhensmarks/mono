using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BMachine.UI.Services;
using BMachine.UI.Services.MantraData;
using BMachine.UI.ViewModels;

namespace BMachine.UI.Views.Dialogs.MantraData;

/// <summary>
/// Dialog Robot (port Dater v0.15.33): pilih sheet + format foto, daftar konflik
/// dengan pilihan manual, pratinjau Robot Semua/Bagi, dan eksekusi satu batch
/// per eksekusi dengan Lanjut Batch eksplisit. Code-behind murni UI (pemilih
/// folder, radio mode, drag bar); seluruh logika ada di MantraDataViewModel.Robot.cs.
/// </summary>
public partial class RobotPlanWindow : MantraDialogBase
{
    public static readonly IReadOnlyList<PairPhotoFormat> PhotoFormatLabels =
        new[] { PairPhotoFormat.Semua, PairPhotoFormat.Png, PairPhotoFormat.Jpg, PairPhotoFormat.Psd };

    public RobotPlanWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private MantraDataViewModel? Vm => DataContext as MantraDataViewModel;

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        RadioSemua.IsChecked = Vm.RobotMode == RobotMode.Semua;
        RadioBagi.IsChecked = Vm.RobotMode == RobotMode.Bagi;
        Vm.RefreshRobotSheetOptions(selectAll: false);
    }

    private void OnRobotModeChecked(object? sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not RadioButton radio) return;
        Vm.RobotMode = string.Equals(radio.Tag as string, "Bagi", StringComparison.Ordinal)
            ? RobotMode.Bagi
            : RobotMode.Semua;
    }

    private async void OnPickPsdFolder(object? sender, RoutedEventArgs e)
    {
        var title = LocalizationRuntime.Current?.GetString("workflowpresetmsg.robot.pickPsdFolder", "Choose the PSD template folder")
            ?? "Choose the PSD template folder";
        var path = await PickFolderAsync(title);
        if (string.IsNullOrWhiteSpace(path) || Vm is null) return;
        Vm.RobotPsdFolder = path;
        PsdBox.Text = path;
    }

    private async void OnPickPhotoFolder(object? sender, RoutedEventArgs e)
    {
        var title = LocalizationRuntime.Current?.GetString("workflowpresetmsg.robot.pickPhotoFolder", "Choose the student photo folder")
            ?? "Choose the student photo folder";
        var path = await PickFolderAsync(title);
        if (string.IsNullOrWhiteSpace(path) || Vm is null) return;
        Vm.RobotPhotoFolder = path;
        PhotoBox.Text = path;
    }

    private async System.Threading.Tasks.Task<string?> PickFolderAsync(string title)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return null;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e) => Close();
}
