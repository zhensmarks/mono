using Avalonia;
namespace BMachine.UI.Controls;
public sealed class SakugaFxState
{
    public readonly record struct Reaction(Point Position, double Started, string Word);
    private readonly List<Reaction> _active = new(2);
    private double _last = double.NegativeInfinity;
    public int Count => _active.Count;
    public IReadOnlyList<Reaction> Active => _active;
    public bool TryAdd(Point point, string mode, bool reduced, bool important, double time)
        => TryAddWord(point, mode, reduced, important, time, "don");
    public bool TryAddWord(Point point, string mode, bool reduced, bool important, double time, string word)
    {
        if (reduced || mode == "Off" || (mode != "Full" && !important) || _active.Count >= 2 || time - _last < 100) return false;
        _last = time; _active.Add(new Reaction(point, time, word)); return true;
    }
    public void Advance(double time) => _active.RemoveAll(r => time - r.Started >= 450);
    public void Clear() => _active.Clear();
}
