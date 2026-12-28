using System.Runtime.InteropServices;
using RPClient.Core.Live;

namespace RPClient.Windows;

/// <summary>La canción que suena en cualquier programa compatible con los controles multimedia de Windows.</summary>
public static class MusicReader
{
    // Los reproductores informan de la posición a saltos; una diferencia menor es solo imprecisión.
    private static readonly TimeSpan Jitter = TimeSpan.FromSeconds(3);

    /// <summary>Espera a que Windows responda, así que hay que llamarlo desde un hilo de fondo.</summary>
    /// <param name="isHidden">Indica si no hay que mostrar nada del programa con este identificador.</param>
    /// <param name="findPlayer">Averigua la plataforma a partir del identificador del programa, el título de la canción y el artista.</param>
    public static Song? Read(Song? previous, Func<string, bool> isHidden, Func<string, string, string, DetectedPlayer> findPlayer, VideoFilter videos = VideoFilter.All)
    {
        Song? unsure = null;
        IReadOnlyList<MediaSession> sessions = [];
        try
        {
            // Windows propone la sesión principal, pero puede estar en pausa mientras suena otra.
            sessions = MediaSession.GetAll();
            foreach (var session in sessions)
            {
                if (isHidden(session.AppId) || !session.IsPlaying) continue;
                var (title, artist, album) = session.GetMedia();
                if (title.Length == 0) continue;

                var (start, end) = session.GetTimes();
                var detected = findPlayer(session.AppId, title, artist);
                var song = new Song(title, artist, album, start, end)
                {
                    Player = detected.Player,
                    IsUnsure = videos != VideoFilter.All && PlayerDetector.MayBeVideo(session.AppId, detected, album, session.IsVideo),
                };
                if (!song.IsUnsure) return Steady(song, previous);
                // Si a la vez suena algo que seguro que es música, tiene preferencia.
                if (videos == VideoFilter.Songs) unsure ??= Steady(song, previous);
            }
        }
        catch (COMException)
        {
            // El reproductor puede cerrarse a mitad de la consulta.
        }
        finally
        {
            foreach (var session in sessions) session.Dispose();
        }
        return unsure;
    }

    /// <summary>Conserva los tiempos anteriores si apenas cambian, para no enviar lo mismo a Discord una y otra vez.</summary>
    public static Song Steady(Song song, Song? previous) =>
        previous is not null && song with { Start = previous.Start, End = previous.End } == previous
        && song.Start is { } start && previous.Start is { } before && (start - before).Duration() < Jitter
        && song.End - start == previous.End - before
            ? previous : song;
}
