using Avalonia.Threading;
namespace BMachine.UI.Controls;
internal static class SakugaScheduler
{
    private static readonly HashSet<Action> Active = new();
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    static SakugaScheduler() { Timer.Tick += (_, _) => { foreach(var tick in Active.ToArray()) tick(); if(Active.Count==0) Timer.Stop(); }; }
    internal static void Add(Action action) { Active.Add(action); Timer.Start(); }
    internal static void Remove(Action action) { Active.Remove(action); if(Active.Count==0) Timer.Stop(); }
}
