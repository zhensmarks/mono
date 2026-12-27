using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BMachine.UI.Services;

namespace BMachine.UI.Views.Dialogs.MantraData;

public partial class ProcessPsdWindow : MantraDialogBase
{
    public string PsdFolder { get; private set; } = string.Empty;
    public string PhotoFolder { get; private set; } = string.Empty;
    public bool Confirmed { get; private set; } = false;
    public bool IsRevision { get; private set; } = false;
    public List<string> RevisionFields { get; private set; } = new();
    public bool UseDirectRender => !IsRevision && ChkDirectRender.IsChecked == true;

    private readonly List<CheckBox> _revisionFieldBoxes = new();

    private readonly IBrush _defaultBadgeBg = SolidColorBrush.Parse("#21262D");
    private readonly IBrush _defaultBadgeText = SolidColorBrush.Parse("#8B949E");
    private readonly IBrush _successBadgeBg = SolidColorBrush.Parse("#0D2818");
    private readonly IBrush _successBadgeText = SolidColorBrush.Parse("#3FB950");
    private readonly IBrush _successBorder = SolidColorBrush.Parse("#2EA043");
    private readonly IBrush _defaultBorder = SolidColorBrush.Parse("#30363D");
    private readonly IBrush _dragBorder = SolidColorBrush.Parse("#388BFD");

    public ProcessPsdWindow()
    {
        InitializeComponent();
    }

    public ProcessPsdWindow(string initialPsdFolder, string initialPhotoFolder, IEnumerable<string>? columnHeaders = null) : this()
    {
        if (!string.IsNullOrEmpty(initialPsdFolder) && Directory.Exists(initialPsdFolder))
            PsdFolder = initialPsdFolder;

        if (!string.IsNullOrEmpty(initialPhotoFolder) && Directory.Exists(initialPhotoFolder))
            PhotoFolder = initialPhotoFolder;

        if (columnHeaders != null)
        {
            foreach (var header in columnHeaders.Where(h => !string.IsNullOrWhiteSpace(h)))
            {
                var box = new CheckBox
                {
                    Content = header,
                    FontSize = 11.5,
                    Foreground = SolidColorBrush.Parse("#C9D1D9"),
                    Margin = new Avalonia.Thickness(0, 0, 12, 6)
                };
                box.IsCheckedChanged += (_, _) => UpdateRevisionUi();
                _revisionFieldBoxes.Add(box);
                RevFieldsWrap.Children.Add(box);
            }
        }

        UpdatePsdUi();
        UpdatePhotoUi();
        UpdateRevisionUi();
    }

    private void UpdatePsdUi()
    {
        if (Directory.Exists(PsdFolder))
        {
            try
            {
                int count = Directory.EnumerateFiles(PsdFolder, "*.psd", SearchOption.AllDirectories).Count();
                var dirName = Path.GetFileName(PsdFolder);
                if (string.IsNullOrEmpty(dirName)) dirName = PsdFolder;

                TxtPsdFolderName.Text = dirName;
                TxtPsdFolderName.Foreground = SolidColorBrush.Parse("#F0F6FC");
                TxtPsdPath.Text = PsdFolder;
                TxtPsdPath.Foreground = SolidColorBrush.Parse("#8B949E");

                BadgePsd.Background = _successBadgeBg;
                TxtBadgePsd.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.psdFileCount", "{0} PSD files", count) ?? $"{count} PSD files";
                TxtBadgePsd.Foreground = _successBadgeText;

                DropZonePsd.BorderBrush = _successBorder;
                BtnClearPsd.IsVisible = true;

                PillPsdReady.Background = _successBadgeBg;
                TxtPillPsd.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.psdCountPill", "PSD: {0} files", count) ?? $"PSD: {count} files";
                TxtPillPsd.Foreground = _successBadgeText;
            }
            catch (Exception ex)
            {
                TxtPsdPath.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.error", "Error: {0}", ex.Message) ?? $"Error: {ex.Message}";
            }
        }
        else
        {
            TxtPsdFolderName.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.psdFolderNameDrop", "Drag and drop a PSD folder here, or click to browse") ?? "Drag and drop a PSD folder here, or click to browse";
            TxtPsdFolderName.Foreground = SolidColorBrush.Parse("#C9D1D9");
            TxtPsdPath.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.psdFolderDescription", "Supports folders containing .psd files") ?? "Supports folders containing .psd files";
            TxtPsdPath.Foreground = SolidColorBrush.Parse("#8B949E");

            BadgePsd.Background = _defaultBadgeBg;
            TxtBadgePsd.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.notSelected", "Not selected") ?? "Not selected";
            TxtBadgePsd.Foreground = _defaultBadgeText;

            DropZonePsd.BorderBrush = _defaultBorder;
            BtnClearPsd.IsVisible = false;

            PillPsdReady.Background = _defaultBadgeBg;
            TxtPillPsd.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.psdEmptyPill", "PSD: —") ?? "PSD: —";
            TxtPillPsd.Foreground = _defaultBadgeText;
        }
    }

    private void UpdatePhotoUi()
    {
        if (Directory.Exists(PhotoFolder))
        {
            try
            {
                var extensions = new[] { ".jpg", ".jpeg", ".png", ".psd" };
                int count = Directory.EnumerateFiles(PhotoFolder, "*.*", SearchOption.AllDirectories)
                    .Count(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()));

                var dirName = Path.GetFileName(PhotoFolder);
                if (string.IsNullOrEmpty(dirName)) dirName = PhotoFolder;

                TxtPhotoFolderName.Text = dirName;
                TxtPhotoFolderName.Foreground = SolidColorBrush.Parse("#F0F6FC");
                TxtPhotoPath.Text = PhotoFolder;
                TxtPhotoPath.Foreground = SolidColorBrush.Parse("#8B949E");

                BadgePhoto.Background = _successBadgeBg;
                TxtBadgePhoto.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.photoCount", "{0} photos", count) ?? $"{count} photos";
                TxtBadgePhoto.Foreground = _successBadgeText;

                DropZonePhoto.BorderBrush = _successBorder;
                BtnClearPhoto.IsVisible = true;

                PillPhotoReady.Background = _successBadgeBg;
                TxtPillPhoto.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.photoCountPill", "Photos: {0} files", count) ?? $"Photos: {count} files";
                TxtPillPhoto.Foreground = _successBadgeText;
            }
            catch (Exception ex)
            {
                TxtPhotoPath.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.error", "Error: {0}", ex.Message) ?? $"Error: {ex.Message}";
            }
        }
        else
        {
            TxtPhotoFolderName.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.photoFolderNameDrop", "Drag and drop a photo folder here, or click to browse") ?? "Drag and drop a photo folder here, or click to browse";
            TxtPhotoFolderName.Foreground = SolidColorBrush.Parse("#C9D1D9");
            TxtPhotoPath.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.photoFolderDescription", "Supports .png, .jpg, .jpeg, and .psd photo files") ?? "Supports .png, .jpg, .jpeg, and .psd photo files";
            TxtPhotoPath.Foreground = SolidColorBrush.Parse("#8B949E");

            BadgePhoto.Background = _defaultBadgeBg;
            TxtBadgePhoto.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.notSelected", "Not selected") ?? "Not selected";
            TxtBadgePhoto.Foreground = _defaultBadgeText;

            DropZonePhoto.BorderBrush = _defaultBorder;
            BtnClearPhoto.IsVisible = false;

            PillPhotoReady.Background = _defaultBadgeBg;
            TxtPillPhoto.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.photoEmptyPill", "Photos: —") ?? "Photos: —";
            TxtPillPhoto.Foreground = _defaultBadgeText;
        }
    }

    private void UpdateOverallSummary()
    {
        bool psdOk = Directory.Exists(PsdFolder);
        bool photoOk = Directory.Exists(PhotoFolder);
        bool isRev = ChkRevision.IsChecked == true;
        int selected = _revisionFieldBoxes.Count(b => b.IsChecked == true);

        if (isRev)
        {
            if (psdOk && selected > 0)
            {
                TxtSummaryMessage.Text = LocalizationRuntime.Current?.FormatWithFallback("mantracontrolsmsg.process.revisionReady", "Revision ready. {0} columns will be updated without replacing photos.", selected) ?? $"Revision ready. {selected} columns will be updated without replacing photos.";
                TxtSummaryMessage.Foreground = _successBadgeText;
                BtnSubmit.IsEnabled = true;
            }
            else if (psdOk)
            {
                TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.revisionSelectColumn", "Select at least one column to update.") ?? "Select at least one column to update.";
                TxtSummaryMessage.Foreground = SolidColorBrush.Parse("#FBBF24");
                BtnSubmit.IsEnabled = false;
            }
            else
            {
                TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.revisionSelectPsd", "Select a PSD template folder to revise.") ?? "Select a PSD template folder to revise.";
                TxtSummaryMessage.Foreground = _defaultBadgeText;
                BtnSubmit.IsEnabled = false;
            }
            return;
        }

        if (psdOk && photoOk)
        {
            TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.ready", "Ready to process. PSD and photo folders are valid.") ?? "Ready to process. PSD and photo folders are valid.";
            TxtSummaryMessage.Foreground = _successBadgeText;
            BtnSubmit.IsEnabled = true;
        }
        else if (psdOk)
        {
            TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.selectPhotoFolder", "Select a photo folder to continue.") ?? "Select a photo folder to continue.";
            TxtSummaryMessage.Foreground = SolidColorBrush.Parse("#FBBF24");
            BtnSubmit.IsEnabled = false;
        }
        else if (photoOk)
        {
            TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.selectPsdFolder", "Select a PSD template folder to continue.") ?? "Select a PSD template folder to continue.";
            TxtSummaryMessage.Foreground = SolidColorBrush.Parse("#FBBF24");
            BtnSubmit.IsEnabled = false;
        }
        else
        {
            TxtSummaryMessage.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.waitingForFolders", "Waiting for folder selection…") ?? "Waiting for folder selection…";
            TxtSummaryMessage.Foreground = _defaultBadgeText;
            BtnSubmit.IsEnabled = false;
        }
    }

    private async void OnBrowsePsdClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.psdPicker", "Select PSD Layout Folder") ?? "Select PSD Layout Folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            PsdFolder = folders[0].Path.LocalPath;
            UpdatePsdUi();
            UpdateOverallSummary();
        }
    }

    private async void OnBrowsePhotoClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.photoPicker", "Select Student / Teacher Photo Folder") ?? "Select Student / Teacher Photo Folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            PhotoFolder = folders[0].Path.LocalPath;
            UpdatePhotoUi();
            UpdateOverallSummary();
        }
    }

    private void OnClearPsdClick(object? sender, RoutedEventArgs e)
    {
        PsdFolder = string.Empty;
        UpdatePsdUi();
        UpdateOverallSummary();
    }

    private void OnClearPhotoClick(object? sender, RoutedEventArgs e)
    {
        PhotoFolder = string.Empty;
        UpdatePhotoUi();
        UpdateOverallSummary();
    }

    private void OnRevisionModeChanged(object? sender, RoutedEventArgs e) => UpdateRevisionUi();
    private void OnDirectModeChanged(object? sender, RoutedEventArgs e) => UpdateOverallSummary();

    private void OnClearRevisionFieldsClick(object? sender, RoutedEventArgs e)
    {
        foreach (var box in _revisionFieldBoxes) box.IsChecked = false;
        UpdateRevisionUi();
    }

    private void UpdateRevisionUi()
    {
        bool isRev = ChkRevision.IsChecked == true;
        IsRevision = isRev;
        PanelRevision.IsVisible = isRev;
        ChkDirectRender.IsEnabled = !isRev;
        DropZonePhoto.IsEnabled = !isRev;
        DropZonePhoto.Opacity = isRev ? 0.55 : 1.0;

        if (isRev)
        {
            TxtPhotoFolderName.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.revisionPhotoOptional", "Optional in revision mode — photos will not be added again") ?? "Optional in revision mode — photos will not be added again";
            TxtPhotoFolderName.Foreground = SolidColorBrush.Parse("#C9D1D9");
            TxtPhotoPath.Text = LocalizationRuntime.Current?.GetString("mantracontrolsmsg.process.keepOrClearPhoto", "Keep the previous selection or clear it") ?? "Keep the previous selection or clear it";
            TxtPhotoPath.Foreground = SolidColorBrush.Parse("#8B949E");
            DropZonePhoto.BorderBrush = _defaultBorder;
        }
        else
        {
            UpdatePhotoUi();
        }

        UpdateOverallSummary();
    }

    private void OnPsdDragEnter(object? sender, DragEventArgs e) => HandleDragEnter(DropZonePsd, e);
    private void OnPsdDragOver(object? sender, DragEventArgs e) => HandleDragOver(e);
    private void OnPsdDragLeave(object? sender, DragEventArgs e) => UpdatePsdUi();

    private void OnPsdDrop(object? sender, DragEventArgs e)
    {
        var folder = ExtractFolderPathFromDrop(e);
        if (!string.IsNullOrEmpty(folder))
        {
            PsdFolder = folder;
        }
        UpdatePsdUi();
        UpdateOverallSummary();
    }

    private void OnPhotoDragEnter(object? sender, DragEventArgs e) => HandleDragEnter(DropZonePhoto, e);
    private void OnPhotoDragOver(object? sender, DragEventArgs e) => HandleDragOver(e);
    private void OnPhotoDragLeave(object? sender, DragEventArgs e) => UpdatePhotoUi();

    private void OnPhotoDrop(object? sender, DragEventArgs e)
    {
        var folder = ExtractFolderPathFromDrop(e);
        if (!string.IsNullOrEmpty(folder))
        {
            PhotoFolder = folder;
        }
        UpdatePhotoUi();
        UpdateOverallSummary();
    }

    private void HandleDragEnter(Border zone, DragEventArgs e)
    {
        if (e.Data.Contains(DataFormats.Files))
        {
            zone.BorderBrush = _dragBorder;
            e.DragEffects = DragDropEffects.Copy;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private static void HandleDragOver(DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static string? ExtractFolderPathFromDrop(DragEventArgs e)
    {
        var files = e.Data.GetFiles()?.ToList();
        if (files == null || files.Count == 0) return null;

        var first = files[0].Path.LocalPath;
        if (string.IsNullOrEmpty(first)) return null;
        if (Directory.Exists(first)) return first;
        if (File.Exists(first)) return Path.GetDirectoryName(first);
        return null;
    }

    private void OnSubmitClick(object? sender, RoutedEventArgs e)
    {
        bool isRev = ChkRevision.IsChecked == true;

        if (isRev)
        {
            if (!Directory.Exists(PsdFolder)) return;
            RevisionFields = _revisionFieldBoxes
                .Where(b => b.IsChecked == true)
                .Select(b => (string)(b.Content ?? ""))
                .Where(h => !string.IsNullOrWhiteSpace(h))
                .ToList();
            if (RevisionFields.Count == 0) return;
            IsRevision = true;
            Confirmed = true;
            Close(true);
            return;
        }

        if (Directory.Exists(PsdFolder) && Directory.Exists(PhotoFolder))
        {
            Confirmed = true;
            Close(true);
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close(false);
    }
}
