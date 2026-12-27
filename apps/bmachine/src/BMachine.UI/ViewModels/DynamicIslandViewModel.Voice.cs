using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using BMachine.UI.Services;

namespace BMachine.UI.ViewModels;

/// <summary>Tombol Voice Type di halaman Catatan: install sekali, rekam, transkripsi lokal.</summary>
public partial class DynamicIslandViewModel
{
    [ObservableProperty] private string _voiceStatus = "";
    [ObservableProperty] private bool _isVoiceReady;
    [ObservableProperty] private bool _isVoiceRecording;
    [ObservableProperty] private bool _isVoiceBusy;

    public bool IsVoiceSupported => OperatingSystem.IsWindows();
    public string VoiceActionLabel => IsVoiceBusy
        ? LocText("islandui.voice.busy", "…")
        : IsVoiceRecording
            ? LocText("islandui.voice.stop", "Stop")
            : IsVoiceReady
                ? LocText("islandui.voice.record", "Voice")
                : LocText("islandui.voice.install", "Install Voice");

    partial void OnIsVoiceReadyChanged(bool value) => OnPropertyChanged(nameof(VoiceActionLabel));
    partial void OnIsVoiceRecordingChanged(bool value) => OnPropertyChanged(nameof(VoiceActionLabel));
    partial void OnIsVoiceBusyChanged(bool value) => OnPropertyChanged(nameof(VoiceActionLabel));

    private static string LocText(string key, string fallback) =>
        LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;

    public void RefreshVoiceState()
    {
        if (!IsVoiceSupported) return;
        var ready = VoiceTypeService.IsReady;
        if (IsVoiceReady != ready) IsVoiceReady = ready;
        if (IsVoiceRecording != VoiceTypeService.IsRecording) IsVoiceRecording = VoiceTypeService.IsRecording;
    }

    public async Task VoiceActionAsync()
    {
        if (!IsVoiceSupported || IsVoiceBusy) return;
        if (!IsVoiceReady)
        {
            IsVoiceBusy = true;
            VoiceStatus = LocText("islandui.voice.installing", "Menginstal…");
            try
            {
                await VoiceTypeService.InstallAsync(new Progress<int>(p =>
                    Dispatcher.UIThread.Post(() => VoiceStatus = $"{LocText("islandui.voice.installing", "Menginstal")} {p}%")));
                IsVoiceReady = VoiceTypeService.IsReady;
                VoiceStatus = IsVoiceReady ? LocText("islandui.voice.ready", "Voice siap") : LocText("islandui.voice.failed", "Gagal install");
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException or PlatformNotSupportedException)
            {
                IsVoiceReady = false;
                VoiceStatus = LocText("islandui.voice.failed", "Gagal install");
            }
            finally { IsVoiceBusy = false; }
            OnPropertyChanged(nameof(VoiceActionLabel));
            return;
        }

        if (!IsVoiceRecording)
        {
            if (!VoiceTypeService.StartRecording())
            {
                IsVoiceRecording = false;
                VoiceStatus = LocText("islandui.voice.micUnavailable", "Mic tidak tersedia");
                return;
            }
            IsVoiceRecording = true;
            VoiceStatus = LocText("islandui.voice.recording", "Merekam…");
            return;
        }

        IsVoiceRecording = false;
        IsVoiceBusy = true;
        VoiceStatus = LocText("islandui.voice.processing", "Memproses…");
        var wav = VoiceTypeService.StopRecording();
        try
        {
            if (wav is null)
            {
                VoiceStatus = LocText("islandui.voice.empty", "Tidak ada rekaman");
                return;
            }
            var text = await VoiceTypeService.TranscribeFileAsync(wav);
            try { System.IO.File.Delete(wav); } catch { }
            if (string.IsNullOrWhiteSpace(text))
            {
                VoiceStatus = LocText("islandui.voice.empty", "Tidak ada suara");
                return;
            }
            ConversationDraft = string.IsNullOrWhiteSpace(ConversationDraft) ? text : ConversationDraft.TrimEnd() + " " + text;
            VoiceStatus = "";
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or TimeoutException or System.IO.IOException)
        {
            VoiceStatus = LocText("islandui.voice.failed", "Transkripsi gagal");
            if (wav is not null) { try { System.IO.File.Delete(wav); } catch { } }
        }
        finally { IsVoiceBusy = false; }
    }
}
