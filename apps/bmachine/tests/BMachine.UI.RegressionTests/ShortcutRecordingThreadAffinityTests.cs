using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using BMachine.UI.Messages;
using BMachine.UI.Models;
using BMachine.UI.ViewModels;
using BMachine.UI.Views;
using CommunityToolkit.Mvvm.Messaging;
using Xunit;

namespace BMachine.UI.RegressionTests;

public class ShortcutRecordingThreadAffinityTests
{
    // Waiting on Task directly can inline Task.Run on the headless UI thread.
    private static void RunHookWorker(Action action)
    {
        using var finished = new ManualResetEventSlim();
        var task = Task.Run(() => { try { action(); } finally { finished.Set(); } });
        Assert.True(finished.Wait(TimeSpan.FromSeconds(10)), "Hook worker timed out");
        task.GetAwaiter().GetResult();
    }

    [AvaloniaTheory]
    [InlineData(TriggerType.Keyboard, true)]
    [InlineData(TriggerType.Keyboard, false)]
    [InlineData(TriggerType.Mouse, true)]
    [InlineData(TriggerType.Mouse, false)]
    public void WorkerRecordedMessageSavesShortcutOnUiThread(TriggerType type, bool attached)
    {
        var db = new FakeDatabase();
        var vm = new SettingsViewModel();
        typeof(SettingsViewModel).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, db);
        WeakReferenceMessenger.Default.Register<TriggerRecordedMessage>(vm,
            static (recipient, message) => ((SettingsViewModel)recipient).OnShortcutRecorded(message));
        var recipient = new object();
        TriggerConfig? updated = null;
        var updateOnUiThread = false;
        WeakReferenceMessenger.Default.Register<UpdateTriggerConfigMessage>(recipient, (_, message) =>
        {
            updated = message.Value;
            updateOnUiThread = Dispatcher.UIThread.CheckAccess();
        });
        var view = new SettingsView { DataContext = vm };
        foreach (var text in view.GetLogicalDescendants().OfType<TextBlock>()) text.FontFamily = FontFamily.Default;
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        var propertyChanges = new List<bool>();
        PropertyChangedEventHandler changes = (_, args) =>
        {
            if (args.PropertyName is nameof(SettingsViewModel.CurrentShortcut) or nameof(SettingsViewModel.IsRecordingShortcut))
                propertyChanges.Add(Dispatcher.UIThread.CheckAccess());
        };
        try
        {
            window.Show(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            if (!attached)
            {
                window.Content = null;
                window.UpdateLayout(); Dispatcher.UIThread.RunJobs();
            }
            vm.StartRecordingShortcutCommand.Execute(null);
            vm.PropertyChanged += changes;
            var config = new TriggerConfig { Type = type, Key = 82, MouseButton = 4, Modifiers = 3 };
            // Block only until the hook worker has posted; UI work is pumped below.
            RunHookWorker(() =>
            {
                Assert.False(Dispatcher.UIThread.CheckAccess());
                WeakReferenceMessenger.Default.Send(new TriggerRecordedMessage(config));
            });
            Dispatcher.UIThread.RunJobs();
            Assert.Same(config, vm.CurrentShortcut);
            Assert.False(vm.IsRecordingShortcut);
            Assert.Same(config, updated);
            Assert.True(updateOnUiThread);
            Assert.Equal(2, propertyChanges.Count);
            Assert.All(propertyChanges, Assert.True);
            var savedJson = db.GetAsync<string>("ShortcutConfig").GetAwaiter().GetResult();
            Assert.False(string.IsNullOrWhiteSpace(savedJson));
            var saved = JsonSerializer.Deserialize<TriggerConfig>(savedJson!)!;
            Assert.Equal(type, saved.Type);
            Assert.Equal(config.Key, saved.Key);
            Assert.Equal(config.MouseButton, saved.MouseButton);
            Assert.Equal(config.Modifiers, saved.Modifiers);
        }
        finally
        {
            vm.PropertyChanged -= changes;
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
            window.Close(); Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void WorkerPropertyChangedHandlerPostsBeforeReadingViewDataContext()
    {
        var vm = new SettingsViewModel();
        var view = new SettingsView { DataContext = vm };
        var handler = typeof(SettingsView).GetMethod("OnSettingsVmPropertyChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        RunHookWorker(() =>
        {
            Assert.False(Dispatcher.UIThread.CheckAccess());
            handler.Invoke(view, new object[] { vm, new PropertyChangedEventArgs(nameof(SettingsViewModel.CurrentShortcut)) });
        });
        view.DataContext = null; // A queued callback must also tolerate detachment/context replacement.
        Dispatcher.UIThread.RunJobs();
        Assert.Null(view.DataContext);
    }
}
