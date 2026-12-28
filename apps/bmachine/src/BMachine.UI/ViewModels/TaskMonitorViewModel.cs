using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia.Threading;
using BMachine.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BMachine.UI.ViewModels;

/// <summary>
/// Satu kartu tugas di panel LOG (Task Monitor).
/// Bentuknya mengikuti TaskItemWidget milik master_creator: judul, tombol Cancel,
/// progress bar, dan satu baris status. Tugas yang sudah final pindah ke History.
/// </summary>
public partial class MonitorTask : ObservableObject
{
    private static string L(string key, string fallback) => LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    private static string Format(string key, string fallback, params object?[] args) => LocalizationRuntime.Current?.Format(key, args) ?? string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);

    public string Id { get; } = Guid.NewGuid().ToString();

    /// <summary>Judul kartu (nama file / nama proses).</summary>
    public string Title { get; init; } = "";

    /// <summary>Badge pendek: COPY / MOVE / DELETE / PROSES.</summary>
    public string KindLabel { get; init; } = "";

    /// <summary>Tugas file milik FileOperationManager (kalau kartu ini berasal dari sana).</summary>
    public FileTaskItem? FileTask { get; init; }

    /// <summary>Aksi pembatalan kartu (diisi oleh TaskMonitorViewModel).</summary>
    public Action? CancelAction { get; set; }

    public DateTime StartedAt { get; } = DateTime.Now;

    [ObservableProperty] private string _status = L("explorermsg.taskWaiting", "Waiting…");
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _isIndeterminate;
    [ObservableProperty] private bool _isRunning = true;
    [ObservableProperty] private bool _canCancel = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFinal))]
    [NotifyPropertyChangedFor(nameof(IsCompletedLike))]
    private bool _isCompleted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFinal))]
    private bool _isFailed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFinal))]
    [NotifyPropertyChangedFor(nameof(IsCancelledLike))]
    private bool _isCancelled;

    public bool IsFinal => IsCompleted || IsFailed || IsCancelled;

    /// <summary>Tombol Cancel di kartu — delegasi ke pemilik daftar tugas.</summary>
    [RelayCommand]
    private void Cancel() => CancelAction?.Invoke();
    public bool IsCompletedLike => IsCompleted;
    public bool IsCancelledLike => IsCancelled;
}

/// <summary>
/// Sumber data panel LOG mode Task Monitor: gabungan tugas file
/// (<see cref="FileOperationManager"/>, yang di bmachine-rs jadi FileTask) dan
/// satu proses yang sedang jalan (script/master). Tugas final pindah ke History
/// — sama seperti TaskManager di master_creator.
/// </summary>
public partial class TaskMonitorViewModel : ObservableObject
{
    private static string L(string key, string fallback) => LocalizationRuntime.Current?.GetString(key, fallback) ?? fallback;
    private static string Format(string key, string fallback, params object?[] args) => LocalizationRuntime.Current?.Format(key, args) ?? string.Format(LocalizationRuntime.Current?.CurrentLanguage ?? System.Globalization.CultureInfo.GetCultureInfo("en-US"), fallback, args);

    private const int MaxHistory = 50;

    private readonly FileOperationManager _fileManager;
    private readonly Dictionary<FileTaskItem, MonitorTask> _wrapped = new();
    private MonitorTask? _processTask;
    private bool _processCancelRequested;

    /// <summary>Diminta user untuk membatalkan proses yang sedang jalan.</summary>
    public event Action? CancelProcessRequested;

    public ObservableCollection<MonitorTask> ActiveTasks { get; } = new();
    public ObservableCollection<MonitorTask> History { get; } = new();

    [ObservableProperty] private bool _isHistoryExpanded;

    public bool HasActiveTasks => ActiveTasks.Count > 0;
    public bool HasNoActiveTasks => ActiveTasks.Count == 0;
    public bool HasHistory => History.Count > 0;
    public bool IsCompletelyEmpty => ActiveTasks.Count == 0 && History.Count == 0;
    public bool HasHistoryWithoutActive => ActiveTasks.Count == 0 && History.Count > 0;
    public string HistoryHeader => Format("platformui.taskHistoryHeader", "History ({0})", History.Count);

    public TaskMonitorViewModel(FileOperationManager fileManager)
    {
        _fileManager = fileManager ?? throw new ArgumentNullException(nameof(fileManager));
        _fileManager.ActiveTasks.CollectionChanged += OnFileTasksChanged;
        SyncFileTasks();
    }

    // ───────────────────────── tugas file ─────────────────────────

    private void OnFileTasksChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncFileTasks();

    private void SyncFileTasks()
    {
        foreach (var ft in _fileManager.ActiveTasks)
        {
            if (_wrapped.ContainsKey(ft)) continue;
            var card = new MonitorTask
            {
                Title = string.IsNullOrWhiteSpace(ft.Name) ? ft.TypeLabel : ft.Name,
                KindLabel = ft.TypeLabel,
                FileTask = ft,
            };
            card.CancelAction = () => CancelTask(card);
            MirrorFileTask(card, ft);
            ft.PropertyChanged += FileTask_PropertyChanged;
            _wrapped[ft] = card;
            ActiveTasks.Insert(0, card);
        }

        foreach (var kv in _wrapped.ToList())
        {
            if (_fileManager.ActiveTasks.Contains(kv.Key)) continue;
            kv.Key.PropertyChanged -= FileTask_PropertyChanged;
            ActiveTasks.Remove(kv.Value);
            _wrapped.Remove(kv.Key);
        }

        NotifyCounts();
    }

    private void FileTask_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not FileTaskItem ft || !_wrapped.TryGetValue(ft, out var card)) return;
        void Apply()
        {
            MirrorFileTask(card, ft);
            if (card.IsFinal) Archive(card);
            NotifyCounts();
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    private static void MirrorFileTask(MonitorTask card, FileTaskItem ft)
    {
        card.Progress = ft.Progress;
        card.IsIndeterminate = false;
        card.IsCompleted = ft.IsCompleted;
        card.IsFailed = ft.IsFailed;
        card.IsCancelled = ft.IsCancelled;
        card.IsRunning = ft.IsRunning;
        card.CanCancel = ft.IsRunning && !ft.IsCancelled;
        card.Status = FileStatusText(ft);
    }

    private static string FileStatusText(FileTaskItem ft)
    {
        if (ft.IsCompleted) return L("explorermsg.taskCompleted", "Completed");
        if (ft.IsCancelled) return L("explorermsg.taskCancelled", "Cancelled");
        if (ft.IsFailed)
            return string.IsNullOrWhiteSpace(ft.ErrorMessage) ? L("explorermsg.taskFailed", "Failed") : Format("explorermsg.taskFailedWithReason", "Failed: {0}", ft.ErrorMessage);
        if (ft.Status.StartsWith("Cancelling", StringComparison.OrdinalIgnoreCase)) return L("explorermsg.taskCancelling", "Cancelling…");

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ft.Status))
        {
            var status = ft.Status switch
            {
                "Pending" => L("explorermsg.taskPending", "Queued"),
                "Running..." => L("explorermsg.taskRunning", "Running…"),
                "Merging..." => L("explorermsg.taskMerging", "Combining files…"),
                _ => ft.Status
            };
            parts.Add(status);
        }
        if (!string.IsNullOrWhiteSpace(ft.SizeInfo)) parts.Add(ft.SizeInfo);
        if (ft.Speed > 0) parts.Add($"{ft.Speed:0.0} MB/s");
        if (!string.IsNullOrWhiteSpace(ft.Eta) && ft.Eta != "Calculating..." && ft.Eta != "00:00:00")
            parts.Add($"ETA {ft.Eta}");
        return parts.Count > 0 ? string.Join(" · ", parts) : L("explorermsg.taskRunning", "Running…");
    }

    // ───────────────────────── proses / script ─────────────────────────

    /// <summary>Dipanggil saat status proses berubah (ProcessStatusMessage).</summary>
    public void SetProcessRunning(bool running, string? name)
    {
        void Apply()
        {
            if (running)
            {
                if (_processTask != null) return;
                _processCancelRequested = false;
                var proc = new MonitorTask
                {
                    Title = string.IsNullOrWhiteSpace(name) ? L("explorermsg.runningProcess", "Running process") : name!.Trim(),
                    KindLabel = L("miscmsg.task.processKind", "PROCESS"),
                    IsIndeterminate = true,
                    Status = L("explorermsg.taskStarting", "Starting…"),
                };
                proc.CancelAction = () => CancelTask(proc);
                _processTask = proc;
                ActiveTasks.Insert(0, _processTask);
                NotifyCounts();
                return;
            }

            if (_processTask == null) return;
            var t = _processTask;
            _processTask = null;
            t.IsRunning = false;
            t.CanCancel = false;
            t.IsIndeterminate = false;

            if (_processCancelRequested)
            {
                t.IsCancelled = true;
                t.Status = L("explorermsg.taskCancelled", "Cancelled");
            }
            else if (LooksFailed(t.Status))
            {
                t.IsFailed = true;
            }
            else
            {
                t.IsCompleted = true;
                t.Progress = 100;
                if (string.IsNullOrWhiteSpace(t.Status) || t.Status == "Mulai…") t.Status = L("explorermsg.taskCompleted", "Completed");
            }
            _processCancelRequested = false;
            Archive(t);
            NotifyCounts();
        }

        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    public void UpdateProcessProgress(double value, double max, bool determinate)
    {
        void Apply()
        {
            if (_processTask == null) return;
            if (determinate && max > 0)
            {
                _processTask.IsIndeterminate = false;
                _processTask.Progress = Math.Clamp(value / max * 100.0, 0, 100);
            }
            else
            {
                _processTask.IsIndeterminate = true;
            }
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    /// <summary>Status proses = baris log terakhir (ala detail task master_creator).</summary>
    public void SetProcessStatus(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || _processTask == null) return;
        var text = line.Trim();
        if (text.Length > 160) text = text.Substring(0, 157) + "…";
        _processTask.Status = text;
    }

    private static bool LooksFailed(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return false;
        return status.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)
            || status.Contains("error", StringComparison.OrdinalIgnoreCase)
            || status.Contains("gagal", StringComparison.OrdinalIgnoreCase)
            || status.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || status.Contains("traceback", StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────── history & aksi ─────────────────────────

    private void Archive(MonitorTask card)
    {
        card.IsRunning = false;
        card.CanCancel = false;
        if (card.IsCompleted) card.Progress = 100;
        if (!ActiveTasks.Remove(card)) return;
        if (card.FileTask != null)
        {
            card.FileTask.PropertyChanged -= FileTask_PropertyChanged;
            _wrapped.Remove(card.FileTask);
        }
        History.Insert(0, card);
        while (History.Count > MaxHistory) History.RemoveAt(History.Count - 1);
        NotifyCounts();
    }

    [RelayCommand]
    private void ToggleHistory() => IsHistoryExpanded = !IsHistoryExpanded;

    [RelayCommand]
    private void ClearHistory()
    {
        History.Clear();
        IsHistoryExpanded = false;
        NotifyCounts();
    }

    [RelayCommand]
    private void CancelTask(MonitorTask? task)
    {
        if (task == null || task.IsFinal || !task.IsRunning || !task.CanCancel) return;
        task.Status = L("explorermsg.taskCancelling", "Cancelling…");
        task.CanCancel = false;
        if (task.FileTask != null)
        {
            _fileManager.CancelTask(task.FileTask);
            return;
        }
        if (ReferenceEquals(task, _processTask))
        {
            _processCancelRequested = true;
            CancelProcessRequested?.Invoke();
        }
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasActiveTasks));
        OnPropertyChanged(nameof(HasNoActiveTasks));
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(IsCompletelyEmpty));
        OnPropertyChanged(nameof(HasHistoryWithoutActive));
        OnPropertyChanged(nameof(HistoryHeader));
    }
}
