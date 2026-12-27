using System.Collections.Specialized;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Models.MantraData;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class MantraDataLiveFilterTests
{
    [AvaloniaFact]
    public async Task RapidSearchInputCoalescesIntoOneGridResetAndAppliesLatestTerm()
    {
        var vm = new MantraDataViewModel(new FakeDatabase());
        vm.Columns.Add("Nama");
        var rows = Enumerable.Range(1, 5000)
            .Select(i => new TableDataRow { RowNumber = i, Values = new() { ["Nama"] = i == 4000 ? "Target Alpha" : $"Siswa {i}" } })
            .ToList();
        vm.Rows.ReplaceAll(rows);
        Assert.Equal(5000, vm.FilteredRows.Count);

        var resets = 0;
        vm.FilteredRows.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) resets++;
        };

        vm.SearchFilter = "T";
        vm.SearchFilter = "Ta";
        vm.SearchFilter = "Targ";
        vm.SearchFilter = "tArGeT aLpHa";

        Assert.Equal(5000, vm.FilteredRows.Count);
        Assert.Equal(0, resets);

        await WaitForAsync(() => vm.FilteredRows.Count == 1);

        Assert.Equal("Target Alpha", Assert.Single(vm.FilteredRows)["Nama"]);
        Assert.Equal(1, resets);

        vm.SearchFilter = string.Empty;
        Assert.Equal(5000, vm.FilteredRows.Count);
    }

    [AvaloniaFact]
    public async Task CommittedBoundCellEditReevaluatesActiveFilterAfterDebounce()
    {
        var vm = new MantraDataViewModel(new FakeDatabase());
        vm.Columns.Add("Nama");
        var target = new TableDataRow { RowNumber = 1, Values = new() { ["Nama"] = "Target Alpha" } };
        var other = new TableDataRow { RowNumber = 2, Values = new() { ["Nama"] = "Siswa Lain" } };
        vm.Rows.ReplaceAll(new[] { target, other });
        vm.SearchFilter = "target";
        await WaitForAsync(() => vm.FilteredRows.Count == 1);

        var changesBefore = vm.FilteredRows.Count;
        target["Nama"] = "Renamed Alpha";
        Assert.Equal(changesBefore, vm.FilteredRows.Count);

        vm.ScheduleFilterRefresh();
        await WaitForAsync(() => vm.FilteredRows.Count == 0);

        Assert.Empty(vm.FilteredRows);
    }

    [Fact]
    public void TableRowIgnoresNoOpTwoWayWriteAndRaisesOncePerRealCellChange()
    {
        var row = new TableDataRow { Values = new() { ["Nama"] = "A" } };
        var notifications = new List<string?>();
        row.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        row["Nama"] = "A";
        Assert.Empty(notifications);

        row["Nama"] = "B";
        Assert.Equal(new[] { "Item[]", nameof(TableDataRow.Values) }, notifications);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition() && Environment.TickCount64 < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(condition(), "Timed out waiting for the live filter refresh.");
    }
}
