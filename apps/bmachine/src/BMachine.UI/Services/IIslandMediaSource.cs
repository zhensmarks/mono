using System;
using System.Threading.Tasks;

namespace BMachine.UI.Services;

public enum IslandMediaAction { Previous, Toggle, Next }

public sealed record IslandTrack(string Id, string Title, string Artist, TimeSpan Position, TimeSpan Duration,
    bool Playing, bool Previous, bool Toggle, bool Next, bool CanSeek)
{
    public byte[]? Artwork { get; init; }
    public string? Album { get; init; }
    /// <summary>Kecepatan putar media (1.0 = normal, 1.25 = sped-up); dipakai proyeksi jam lirik.</summary>
    public double PlaybackRate { get; init; } = 1.0;
}

public interface IIslandMediaSource
{
    event EventHandler? Changed;
    Task<IslandTrack?> ReadAsync();
    Task<bool> ControlAsync(IslandMediaAction action);
    Task<bool> SeekAsync(TimeSpan position);
}
