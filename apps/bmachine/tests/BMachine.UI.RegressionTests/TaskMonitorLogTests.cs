using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Panel LOG = Task Monitor. Kontraknya mengikuti TaskManager master_creator:
/// kartu tugas aktif (judul + Cancel + progress + status), tugas final pindah ke
/// History, history bisa dilipat dan dihapus.
/// </summary>
public class TaskMonitorLogTests
{
    private static FileTaskItem CopyTask(string name, string status) =>
        new() { Type = FileTaskType.Copy, Name = name, Status = status };

    [AvaloniaFact]
    public void FileTaskBecomesCardAndArchivesWhenCompleted()
    {
        var fm = new FileOperationManager();
        var vm = new TaskMonitorViewModel(fm);
        Assert.True(vm.HasNoActiveTasks);
        Assert.False(vm.HasHistory);

        var ft = CopyTask("Salin 3 item", "Running...");
        ft.Progress = 40;
        fm.ActiveTasks.Insert(0, ft);
        Dispatcher.UIThread.RunJobs();

        var card = Assert.Single(vm.ActiveTasks);
        Assert.Equal("Salin 3 item", card.Title);
        Assert.Equal("COPY", card.KindLabel);
        Assert.Equal(40, card.Progress);
        Assert.True(card.CanCancel);
        Assert.True(vm.HasActiveTasks);

        ft.IsCompleted = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(vm.ActiveTasks);
        var done = Assert.Single(vm.History);
        Assert.True(done.IsCompleted);
        Assert.Equal(100, done.Progress);
        Assert.False(done.CanCancel);
        Assert.Equal("History (1)", vm.HistoryHeader);
        Assert.True(vm.HasHistory);
    }

    [AvaloniaFact]
    public void ProcessTaskTracksProgressStatusAndBecomesHistory()
    {
        var vm = new TaskMonitorViewModel(new FileOperationManager());

        vm.SetProcessRunning(true, "redaksi_master.py");
        Dispatcher.UIThread.RunJobs();
        var card = Assert.Single(vm.ActiveTasks);
        Assert.Equal("PROSES", card.KindLabel);
        Assert.Equal("redaksi_master.py", card.Title);
        Assert.True(card.IsIndeterminate);

        vm.UpdateProcessProgress(2, 8, true);
        Dispatcher.UIThread.RunJobs();
        Assert.False(card.IsIndeterminate);
        Assert.Equal(25, card.Progress, 3);

        vm.SetProcessStatus("[INFO] OCR halaman 2");
        Assert.Equal("[INFO] OCR halaman 2", card.Status);

        vm.SetProcessRunning(false, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.ActiveTasks);
        var done = Assert.Single(vm.History);
        Assert.True(done.IsCompleted);
        Assert.False(done.IsFailed);
        Assert.Equal(100, done.Progress);
    }

    [AvaloniaFact]
    public void CancelOnProcessCardRequestsStopAndMarksCancelled()
    {
        var vm = new TaskMonitorViewModel(new FileOperationManager());
        var requested = 0;
        vm.CancelProcessRequested += () => requested++;

        vm.SetProcessRunning(true, "buat_master.py");
        Dispatcher.UIThread.RunJobs();
        var card = vm.ActiveTasks[0];
        card.CancelCommand.Execute(null);

        Assert.Equal(1, requested);
        Assert.Equal("Membatalkan…", card.Status);
        Assert.False(card.CanCancel);

        vm.SetProcessRunning(false, null);
        Dispatcher.UIThread.RunJobs();
        var done = Assert.Single(vm.History);
        Assert.True(done.IsCancelled);
        Assert.False(done.IsCompleted);
        Assert.Equal("Dibatalkan", done.Status);
    }

    [AvaloniaFact]
    public void CancelOnFileCardCancelsUnderlyingFileTask()
    {
        var fm = new FileOperationManager();
        var vm = new TaskMonitorViewModel(fm);
        var ft = CopyTask("Salin folder A", "Running...");
        fm.ActiveTasks.Insert(0, ft);
        Dispatcher.UIThread.RunJobs();

        vm.ActiveTasks[0].CancelCommand.Execute(null);
        Assert.True(ft.IsCancelled);
        Assert.Empty(vm.ActiveTasks);
        Assert.Equal("Dibatalkan", Assert.Single(vm.History).Status);
    }

    [AvaloniaFact]
    public void FailedProcessIsMarkedFailedInHistory()
    {
        var vm = new TaskMonitorViewModel(new FileOperationManager());
        vm.SetProcessRunning(true, "master.py");
        Dispatcher.UIThread.RunJobs();
        vm.SetProcessStatus("[ERROR] File master tidak ditemukan");
        vm.SetProcessRunning(false, null);
        Dispatcher.UIThread.RunJobs();

        var done = Assert.Single(vm.History);
        Assert.True(done.IsFailed);
        Assert.Contains("[ERROR]", done.Status);
    }

    [AvaloniaFact]
    public void ClearHistoryEmptiesHistoryAndCollapsesIt()
    {
        var vm = new TaskMonitorViewModel(new FileOperationManager());
        vm.SetProcessRunning(true, "a.py");
        Dispatcher.UIThread.RunJobs();
        vm.SetProcessRunning(false, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.HasHistory);

        vm.ToggleHistoryCommand.Execute(null);
        Assert.True(vm.IsHistoryExpanded);

        vm.ClearHistoryCommand.Execute(null);
        Assert.False(vm.IsHistoryExpanded);
        Assert.Empty(vm.History);
        Assert.False(vm.HasHistory);
        Assert.Equal("History (0)", vm.HistoryHeader);
    }

    [AvaloniaFact]
    public void LogTabRendersTaskCardsAndHistoryToggle()
    {
        var fm = new FileOperationManager();
        var dash = (DashboardViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(DashboardViewModel));
        dash.LogItems = new();
        dash.BatchVM = new BatchViewModel(null, null);
        dash.BatchVM.SelectedActivityMode = 0; // LOG / console visible
        dash.IsExplorerPanelSelected = false;
        dash.TaskMonitor = new TaskMonitorViewModel(fm);
        dash.TaskMonitor.SetProcessRunning(true, "redaksi_master.py");

        var view = new LogPanelSidebar { DataContext = dash };
        var window = new Window { Width = 320, Height = 600, Content = view };
        try
        {
            foreach (var t in view.GetLogicalDescendants().OfType<TextBlock>()) t.FontFamily = Avalonia.Media.FontFamily.Default;
            window.Show();
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();

            var texts = view.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToArray();
            Assert.Contains("redaksi_master.py", texts);
            Assert.Contains("PROSES", texts);
            Assert.DoesNotContain("Tidak ada tugas berjalan", texts);
            Assert.Contains(view.GetLogicalDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, "Cancel"));

            dash.TaskMonitor.SetProcessRunning(false, null);
            window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            texts = view.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToArray();
            Assert.Contains("Tidak ada tugas berjalan", texts);
            Assert.Contains("History (1)", texts);
            Assert.Contains(view.GetLogicalDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, "Hapus riwayat"));
        }
        finally { window.Close(); }
    }
}
