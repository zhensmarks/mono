using System.Diagnostics;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace BMachine.UI.Controls;
/// <summary>One shared on-demand scheduler; hit-test transparent hosts detach at rest.</summary>
public sealed class SakugaFxHost : Control
{
    private static readonly HashSet<SakugaFxHost> Scheduled = new();
    // All transient/toggle activity shares SakugaScheduler; never an idle timer.
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly Dictionary<string, Geometry> Words = new();
    private static readonly HashSet<string> SupportedWords = new(StringComparer.Ordinal) { "don","gogo","kachi","pon","shu","zuza","dogon","bashi","supa","bachi","shubaba","kira","shupa","patapata","pachin","basha","hyun","kacha","kasha","basa","shun","kyu","katakata","doon","ka","zudon","gigigi","zubaan","shakin","kiraan","hyururu","bon","shururu","fuwa","gachan","byun","buon","dododo","shun" };
    public string? LastWord { get; private set; }
    private readonly SakugaFxState _state = new();
    public bool IsScheduled => Scheduled.Contains(this);

    public SakugaFxHost() { IsHitTestVisible = false; }
    private bool Enabled => Application.Current?.Resources["SakugaEnabled"] is true;
    private bool Reduced => BMachine.UI.Services.SakugaMotionPolicy.IsReduced(Application.Current?.Resources["SakugaReducedMotion"] is true);
    public bool Trigger(Point position, bool important) => TriggerWord(position, important, "don");
    private double _dialogExitStart = double.NegativeInfinity;
    public bool TriggerWord(Point position, bool important, string word) => TriggerWord(position, important, word, false);
    internal bool TriggerWord(Point position, bool important, string word, bool dialogExit)
    {
        if (!Enabled || !IsVisible || VisualRoot is null) return false;
        word = SupportedWords.Contains(word) ? word : "don";
        string mode = Application.Current?.Resources["SakugaMotion"] as string ?? "Lite";
        if (!_state.TryAddWord(position, mode, Reduced, important, Clock.Elapsed.TotalMilliseconds, word)) return false;
        LastWord = word;
        if (dialogExit) _dialogExitStart = _state.Active[^1].Started;
        Scheduled.Add(this); SakugaScheduler.Add(TickForTest); InvalidateVisual(); return true;
    }
    public void TickForTest()
    {
        if (!Enabled || !IsVisible || VisualRoot is null || Reduced || Application.Current?.Resources["SakugaMotion"] is "Off" || TopLevel.GetTopLevel(this) is Window { WindowState: WindowState.Minimized }) _state.Clear();
        else _state.Advance(Clock.Elapsed.TotalMilliseconds);
        if (_state.Count == 0) { Scheduled.Remove(this); SakugaScheduler.Remove(TickForTest); }
        InvalidateVisual();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    { _state.Clear(); Scheduled.Remove(this); SakugaScheduler.Remove(TickForTest); base.OnDetachedFromVisualTree(e); }
    internal static Geometry Word(string word)
    {
        if (Words.TryGetValue(word, out var geometry)) return geometry;
        var resource = word;
        using var stream = AssetLoader.Open(new Uri($"avares://BMachine.UI/Assets/Sakuga/sfx/web/{resource}.svg"));
        var doc = XDocument.Load(stream);
        geometry = Geometry.Parse(string.Join(" ", doc.Descendants().Where(x => x.Name.LocalName == "path").Select(x => (string?)x.Attribute("d"))));
        Words[word] = geometry; return geometry;
    }
    public override void Render(DrawingContext context)
    {
        var ink = this.FindResource("TextPrimaryBrush") as IBrush ?? Brushes.Black;
        var paper = this.FindResource("SakugaPaperBrush") as IBrush ?? Brushes.White;
        var shade = this.FindResource("SakugaShadowBrush") as IBrush ?? Brushes.Gray;
        var accent = this.FindResource("AccentColorBrush") as IBrush ?? ink;
        foreach (var hit in _state.Active)
        {
            double age = Math.Clamp((Clock.Elapsed.TotalMilliseconds - hit.Started) / 450, 0, 1);
            var center = new Point(Math.Clamp(hit.Position.X, 45, Math.Max(45, Bounds.Width - 45)), Math.Clamp(hit.Position.Y, 45, Math.Max(45, Bounds.Height - 45)));
            if (hit.Started == _dialogExitStart) SakugaSurfaceArt.DrawExitBlade(context, center, age, ink, paper, shade);
            else SakugaProceduralFx.Draw(context, center, age, hit.Word, ink, paper, shade, accent);
            SakugaDebrisFx.Draw(context, center, age, hit.Word, ink, paper, shade, accent);
            var word = Word(hit.Word);
            double scale = Math.Min(75 / Math.Max(1, word.Bounds.Width), 45 / Math.Max(1, word.Bounds.Height)) * (1 - age * age);
            using var matrix = context.PushTransform(Matrix.CreateTranslation(-word.Bounds.X, -word.Bounds.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(Math.Clamp(hit.Position.X - 36, 0, Math.Max(0, Bounds.Width - 75)), Math.Clamp(hit.Position.Y - 55, 0, Math.Max(0, Bounds.Height - 45))));
            context.DrawGeometry(ink, null, word);
        }
    }
    public static SakugaFxHost? For(Control target) => TopLevel.GetTopLevel(target) is { } top ? AdornerLayer.GetAdornerLayer(top)?.Children.OfType<SakugaFxHost>().FirstOrDefault() : null;
}
