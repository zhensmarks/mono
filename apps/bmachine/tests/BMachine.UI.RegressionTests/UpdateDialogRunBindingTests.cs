using System.ComponentModel;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using BMachine.UI.Views.Dialogs;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// The update dialog binds version strings through Run.Text. If a Run is left in
/// its default two-way mode, the formatted text is written back into the view model,
/// which raises PropertyChanged and starts the format/write-back loop that ended in
/// a stack overflow ("a new guard page for the stack cannot be created").
/// </summary>
public class UpdateDialogRunBindingTests
{
    private sealed class StubUpdateViewModel : INotifyPropertyChanged
    {
        private string _currentVersion = "15.30.1";
        private string _latestVersion = "15.30.2";

        public int CurrentVersionWrites { get; private set; }
        public int LatestVersionWrites { get; private set; }

        public string CurrentVersion
        {
            get => _currentVersion;
            set
            {
                CurrentVersionWrites++;
                if (_currentVersion == value) return;
                _currentVersion = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentVersion)));
            }
        }

        public string LatestVersion
        {
            get => _latestVersion;
            set
            {
                LatestVersionWrites++;
                if (_latestVersion == value) return;
                _latestVersion = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LatestVersion)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [AvaloniaFact]
    public void ShowingUpdateDialogNeverWritesFormattedVersionsBackToViewModel()
    {
        var viewModel = new StubUpdateViewModel();
        var window = new UpdateDialogWindow { DataContext = viewModel };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, viewModel.CurrentVersionWrites);
            Assert.Equal(0, viewModel.LatestVersionWrites);
            Assert.Equal("15.30.1", viewModel.CurrentVersion);
        }
        finally { window.Close(); }
    }
}
