using Avalonia.Threading;
namespace BMachine.UI.Controls;
internal static class SakugaScheduler
{
    private static readonly HashSet<Action> Active = new();
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private static readonly List<Action> Snapshot = new();
    static SakugaScheduler()
    {
        Timer.Tick += (_, _) =>
        {
            Snapshot.Clear(); Snapshot.AddRange(Active);
            foreach (var tick in Snapshot) if (Active.Contains(tick)) tick();
            Snapshot.Clear(); // Do not retain detached controls between frames.
            if (Active.Count == 0) Timer.Stop();
        };
    }
    internal static void Add(Action action) { Active.Add(action); Timer.Start(); }
    internal static void Remove(Action action) { Active.Remove(action); if(Active.Count==0) Timer.Stop(); }
}
