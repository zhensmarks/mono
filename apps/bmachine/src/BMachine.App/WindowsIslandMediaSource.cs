#if ISLAND_WINDOWS_MEDIA
using System;
using System.Threading.Tasks;
using BMachine.UI.Services;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace BMachine.App;

// Windows owns playback. The island only reads and controls the current session.
internal sealed class WindowsIslandMediaSource : IIslandMediaSource
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _current;
    private bool _watching;
    private string? _artKey;
    private byte[]? _art;
    public event EventHandler? Changed;

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs e)
        => Changed?.Invoke(this, EventArgs.Empty);
    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs e)
        => Changed?.Invoke(this, EventArgs.Empty);
    private void OnMetadataChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs e)
        => Changed?.Invoke(this, EventArgs.Empty);

    public async Task<IslandTrack?> ReadAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        if (!_watching)
        {
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _watching = true;
        }
        var next = _manager.GetCurrentSession();
        if (!Equals(next, _current))
        {
            if (_current is { } old)
            {
                old.PlaybackInfoChanged -= OnPlaybackChanged;
                old.MediaPropertiesChanged -= OnMetadataChanged;
            }
            _current = next;
            if (_current is { } live)
            {
                live.PlaybackInfoChanged += OnPlaybackChanged;
                live.MediaPropertiesChanged += OnMetadataChanged;
            }
        }
        if (_current is not { } s) { _art = null; _artKey = null; return null; }
        var song = await s.TryGetMediaPropertiesAsync();
        if (string.IsNullOrWhiteSpace(song.Title)) return null;
        var info = s.GetPlaybackInfo();
        var timeline = s.GetTimelineProperties();
        var playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var elapsed = timeline.Position - timeline.StartTime;
        var duration = timeline.EndTime - timeline.StartTime;
        if (playing && duration > TimeSpan.Zero)
        {
            var delta = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
            if (delta > TimeSpan.Zero && delta < TimeSpan.FromDays(1)) elapsed += delta * (info.PlaybackRate ?? 1);
        }
        if (duration > TimeSpan.Zero) elapsed = TimeSpan.FromTicks(Math.Clamp(elapsed.Ticks, 0, duration.Ticks));
        var c = info.Controls;
        var id = $"{s.SourceAppUserModelId}\n{song.Artist}\n{song.Title}";
        var artworkKey = id + "\n" + song.AlbumTitle;
        if (_artKey != artworkKey)
        {
            _artKey = artworkKey;
            _art = await ReadArtworkAsync(song.Thumbnail);
        }
        return new IslandTrack(id, song.Title, song.Artist,
            elapsed, duration, playing, c.IsPreviousEnabled, c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled,
            c.IsNextEnabled, c.IsPlaybackPositionEnabled && duration > TimeSpan.Zero) { Artwork = _art, Album = song.AlbumTitle };
    }

    // Read only the thumbnail supplied by the already active Windows session; no network lookup.
    private static async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > 2_000_000) return null;
            using var reader = new DataReader(stream);
            var length = (uint)stream.Size;
            if (await reader.LoadAsync(length) != length) return null;
            var bytes = new byte[length];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch { return null; }
    }

    public async Task<bool> ControlAsync(IslandMediaAction action)
    {
        if (_current is not { } s || !Equals(_manager?.GetCurrentSession(), s)) return false;
        var info = s.GetPlaybackInfo();
        switch (action)
        {
            case IslandMediaAction.Previous:
                return info.Controls.IsPreviousEnabled && await s.TrySkipPreviousAsync();
            case IslandMediaAction.Next:
                return info.Controls.IsNextEnabled && await s.TrySkipNextAsync();
            case IslandMediaAction.Toggle:
                var playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (info.Controls.IsPlayPauseToggleEnabled && await s.TryTogglePlayPauseAsync()) return true;
                if (playing)
                    return info.Controls.IsPauseEnabled && await s.TryPauseAsync();
                return info.Controls.IsPlayEnabled && await s.TryPlayAsync();
            default:
                return false;
        }
    }

    public async Task<bool> SeekAsync(TimeSpan position)
    {
        if (_current is not { } s || !Equals(_manager?.GetCurrentSession(), s) || !s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled) return false;
        var t = s.GetTimelineProperties();
        if (t.EndTime <= t.StartTime) return false;
        return await s.TryChangePlaybackPositionAsync(t.StartTime.Ticks + Math.Clamp(position.Ticks, 0, (t.EndTime - t.StartTime).Ticks));
    }
}
#endif
