using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;
using QRCoder;

namespace BMachine.UI.ViewModels;

public sealed record IslandPhoneFile(string Name, string Detail, bool FromPhone);

/// <summary>Halaman khusus Transfer HP: QR pairing, rak file PC, file masuk dari HP.</summary>
public partial class DynamicIslandViewModel
{
    [ObservableProperty] private bool _isPhoneTransferActive;
    [ObservableProperty] private string _phoneTransferUrl = "";
    [ObservableProperty] private string _phoneTransferHint = "";
    [ObservableProperty] private string _phoneShelfSummary = "";
    [ObservableProperty] private string _phoneInboxSummary = "";
    [ObservableProperty] private Bitmap? _phoneQrBitmap;
    private string? _lastPhoneUrl;

    public ObservableCollection<IslandPhoneFile> PhoneFiles { get; } = [];
    public bool HasPhoneFiles => PhoneFiles.Count > 0;
    public string PhoneFilesSummary => LocalizationRuntime.Current?.Format("islandui.transfer.filesCount", PhoneFiles.Count)
        ?? $"{PhoneFiles.Count} file";

    public bool HasPhoneQr => PhoneQrBitmap is not null;
    public bool IsPhoneTransferSupported => OperatingSystem.IsWindows();
    public string PhoneTransferToggleLabel => IsPhoneTransferActive
        ? LocText("islandui.transfer.disable", "Matikan")
        : LocText("islandui.transfer.enable", "Aktifkan");

    partial void OnIsPhoneTransferActiveChanged(bool value) => OnPropertyChanged(nameof(PhoneTransferToggleLabel));
    partial void OnPhoneQrBitmapChanged(Bitmap? oldValue, Bitmap? newValue) => OnPropertyChanged(nameof(HasPhoneQr));

    public void RefreshPhoneTransfer()
    {
        if (!IsPhoneTransferSupported)
        {
            IsPhoneTransferActive = false;
            return;
        }
        var service = PhoneTransferService.Current;
        IsPhoneTransferActive = service.IsRunning;
        var url = service.CurrentUrl;
        if (!string.Equals(url, _lastPhoneUrl, StringComparison.Ordinal))
        {
            _lastPhoneUrl = url;
            PhoneTransferUrl = url;
            var previous = PhoneQrBitmap;
            PhoneQrBitmap = string.IsNullOrWhiteSpace(url) ? null : BuildQr(url);
            previous?.Dispose();
        }
        PhoneTransferHint = IsPhoneTransferActive
            ? LocText("islandui.transfer.scanHint", "Scan QR dari kamera HP")
            : LocText("islandui.transfer.offHint", "Aktifkan untuk kirim file lewat Wi-Fi");
        PhoneFiles.Clear();
        if (IsPhoneTransferActive)
        {
            var shelf = service.ListShelf();
            var inbox = service.ListInbox();
            PhoneShelfSummary = LocalizationRuntime.Current?.Format("islandui.transfer.shelfSummary", shelf.Count)
                ?? $"{shelf.Count} file siap diunduh";
            PhoneInboxSummary = LocalizationRuntime.Current?.Format("islandui.transfer.inboxSummary", inbox.Count)
                ?? $"{inbox.Count} file masuk";
            foreach (var file in shelf.Take(40))
                PhoneFiles.Add(new IslandPhoneFile(file.Name,
                    $"{FormatSize(file.Size)} · {LocText("islandui.transfer.fileShared", "Siap diunduh")}", false));
            foreach (var file in inbox.Take(40))
                PhoneFiles.Add(new IslandPhoneFile(file.Name,
                    $"{FormatSize(file.Size)} · {LocText("islandui.transfer.fileFromPhone", "Dari HP")}", true));
        }
        else
        {
            PhoneShelfSummary = "";
            PhoneInboxSummary = "";
        }
        OnPropertyChanged(nameof(HasPhoneFiles));
        OnPropertyChanged(nameof(PhoneFilesSummary));
    }

    public void TogglePhoneTransfer()
    {
        if (!IsPhoneTransferSupported) return;
        var service = PhoneTransferService.Current;
        if (service.IsRunning) service.Stop();
        else service.Start();
        RefreshPhoneTransfer();
    }

    public void ResetPhonePairing()
    {
        if (!IsPhoneTransferSupported) return;
        PhoneTransferService.Current.ResetPairing();
        _lastPhoneUrl = null;
        RefreshPhoneTransfer();
    }

    private static Bitmap? BuildQr(string text)
    {
        try
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
            var png = new PngByteQRCode(data).GetGraphic(3,
                new byte[] { 0, 0, 0, 255 }, new byte[] { 255, 255, 255, 255 }, false);
            using var stream = new MemoryStream(png, writable: false);
            return new Bitmap(stream);
        }
        catch { return null; }
    }
}
