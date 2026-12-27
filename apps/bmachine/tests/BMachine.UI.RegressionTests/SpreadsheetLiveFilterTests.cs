using System.Collections.Specialized;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class SpreadsheetLiveFilterTests
{
    private static readonly string[] Headers = { "NO FAKTUR", "ORDER TIME", "CUSTOMER NAME" };

    private static SpreadsheetViewModel BuildViewModel(int rowCount)
    {
        var vm = new SpreadsheetViewModel(new FakeDatabase());
        for (var column = 0; column < Headers.Length; column++)
        {
            vm.Columns.Add(new SpreadsheetColumnViewModel
            {
                Header = Headers[column],
                Index = column,
                ColumnLetter = ((char)('A' + column)).ToString()
            });
        }

        for (var i = 1; i <= rowCount; i++)
        {
            var row = new SpreadsheetRowViewModel(i, vm, i);
            var values = new[] { $"INV-{i:D5}", "2026-12-27 10:00", $"Customer {i}" };
            for (var column = 0; column < values.Length; column++)
            {
                row.Cells.Add(new SpreadsheetCellViewModel
                {
                    Value = values[column],
                    OriginalValue = values[column],
                    ColumnIndex = column
                });
            }
            vm.Rows.Add(row);
        }
        return vm;
    }

    [AvaloniaFact]
    public async Task RapidSearchInputCoalescesIntoOneResetAndAppliesLatestTerm()
    {
        var vm = BuildViewModel(5000);
        var initialCollection = vm.FilteredRows;
        Assert.IsType<RangeObservableCollection<SpreadsheetRowViewModel>>(initialCollection);

        var resets = 0;
        var propertyChanges = 0;
        vm.FilteredRows.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset) resets++;
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SpreadsheetViewModel.FilteredRows)) propertyChanges++;
        };

        vm.SearchText = "i";
        vm.SearchText = "inv";
        vm.SearchText = "inv-0";
        vm.SearchText = "inv-04000";

        Assert.Empty(vm.FilteredRows);
        Assert.Equal(0, resets);
        Assert.Equal(0, propertyChanges);

        await WaitForAsync(() => vm.FilteredRows.Count == 1);

        Assert.Equal("INV-04000", Assert.Single(vm.FilteredRows).Cells[0].Value);
        Assert.Same(initialCollection, vm.FilteredRows);
        Assert.Equal(1, resets);
        Assert.Equal(1, propertyChanges);

        vm.SearchText = string.Empty;
        Assert.Equal(5000, vm.FilteredRows.Count);
        Assert.Equal(2, resets);
        Assert.Equal(2, propertyChanges);
    }

    [AvaloniaFact]
    public async Task ColumnAndAndSearchSemanticsRemainIntactWithDateFilter()
    {
        var vm = BuildViewModel(3);
        vm.Rows[0].Cells[2].Value = "Andi";
        vm.Rows[1].Cells[2].Value = "Budi";
        vm.Rows[2].Cells[2].Value = "Andi";
        vm.Rows[2].Cells[1].Value = "2026-12-26 10:00";

        vm.SearchText = "customer:andi AND 27";
        await WaitForAsync(() => vm.FilteredRows.Count == 1);
        Assert.Equal("INV-00001", Assert.Single(vm.FilteredRows).Cells[0].Value);

        vm.SearchText = string.Empty;
        Assert.Equal(3, vm.FilteredRows.Count);

        vm.SelectedDateFilter = new DateTime(2026, 12, 27);
        Assert.Equal(new[] { "INV-00001", "INV-00002" },
            vm.FilteredRows.Select(row => row.Cells[0].Value).ToArray());

        vm.SelectedDateFilter = null;
        vm.SearchText = "customer:andi AND 27";
        await WaitForAsync(() => vm.FilteredRows.Count == 1);
        Assert.Equal("INV-00001", Assert.Single(vm.FilteredRows).Cells[0].Value);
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
        Assert.True(condition(), "Timed out waiting for the spreadsheet live filter refresh.");
    }
}
