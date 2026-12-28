using System.Runtime.InteropServices;
using RPClient.Core.Live;
using Windows.Media.Control;

namespace RPClient.Windows;

/// <summary>La canción que suena en cualquier programa compatible con los controles multimedia de Windows.</summary>
public sealed class MusicReader
{
    // Los reproductores informan de la posición a saltos; una diferencia menor es solo imprecisión.
    private static readonly TimeSpan Jitter = TimeSpan.FromSeconds(3);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    /// <param name="isHidden">Indica si no hay que mostrar nada del programa con este identificador.</param>
    /// <param name="findPlayer">Averigua la plataforma a partir del identificador del programa y el título de la canción.</param>
    public async Task<Song?> ReadAsync(Song? previous, Func<string, bool> isHidden, Func<string, string, MusicPlayer?> findPlayer)
    {
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            // Windows propone la sesión principal, pero puede estar en pausa mientras suena otra.
            var sessions = _manager.GetSessions().ToList();
            if (_manager.GetCurrentSession() is { } current) sessions.Insert(0, current);

            foreach (var session in sessions)
            {
                if (session.GetPlaybackInfo()?.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                    || isHidden(session.SourceAppUserModelId)) continue;
                var media = await session.TryGetMediaPropertiesAsync();
                if (string.IsNullOrWhiteSpace(media?.Title)) continue;

                var (start, end) = GetTimes(session.GetTimelineProperties());
                var title = media.Title.Trim();
                return Steady(new(title, media.Artist?.Trim() ?? "", media.AlbumTitle?.Trim() ?? "", start, end) { Player = findPlayer(session.SourceAppUserModelId, title) }, previous);
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            // El reproductor puede cerrarse a mitad de la consulta.
            _manager = null;
        }
        return null;
    }

    /// <summary>Conserva los tiempos anteriores si apenas cambian, para no enviar lo mismo a Discord una y otra vez.</summary>
    public static Song Steady(Song song, Song? previous) =>
        previous is not null && song with { Start = previous.Start, End = previous.End } == previous
        && song.Start is { } start && previous.Start is { } before && (start - before).Duration() < Jitter
        && song.End - start == previous.End - before
            ? previous : song;

    private static (DateTimeOffset?, DateTimeOffset?) GetTimes(GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline)
    {
        if (timeline is null || timeline.EndTime <= timeline.StartTime) return (null, null);
        var start = timeline.LastUpdatedTime - (timeline.Position - timeline.StartTime);
        return (start, start + (timeline.EndTime - timeline.StartTime));
    }
}
