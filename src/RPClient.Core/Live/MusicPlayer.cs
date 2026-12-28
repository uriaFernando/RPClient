using System.Collections.Concurrent;

namespace RPClient.Core.Live;

/// <summary>Una plataforma de música conocida, con su logo público y la dirección de su buscador.</summary>
public sealed class MusicPlayer
{
    private readonly string _searchUrl;
    // Cómo aparece en el identificador de su aplicación, solo con letras y cifras.
    private readonly string[] _apps;

    private MusicPlayer(string name, string logo, string searchUrl, params string[] apps) =>
        (Name, Logo, _searchUrl, _apps) = (name, logo, searchUrl, apps);

    public string Name { get; }
    public string Logo { get; }

    public static MusicPlayer Spotify { get; } = new("Spotify",
        "https://open.spotifycdn.com/cdn/images/icons/Spotify_256.17e41e58.png", "https://open.spotify.com/search/", "spotify");
    // El código es el de su aplicación instalada desde Chrome o un navegador derivado.
    public static MusicPlayer YouTubeMusic { get; } = new("YouTube Music",
        "https://music.youtube.com/img/favicon_144.png", "https://music.youtube.com/search?q=", "youtubemusic", "musicyoutube", "cinhimbnkkaeohfgghhklpknlkffjgod");
    public static MusicPlayer YouTube { get; } = new("YouTube",
        "https://www.gstatic.com/youtube/img/branding/favicon/favicon_144x144.png", "https://www.youtube.com/results?search_query=", "youtube", "agimnkijcaahngcdmfeangaknmldooml");

    /// <summary>YouTube va detrás de YouTube Music porque su nombre también aparece en el de esta.</summary>
    public static IReadOnlyList<MusicPlayer> All { get; } =
    [
        Spotify,
        YouTubeMusic,
        YouTube,
        new("Apple Music", "https://music.apple.com/assets/favicon/favicon-180.png", "https://music.apple.com/search?term=", "applemusic"),
        new("Deezer", GetIcon("www.deezer.com"), "https://www.deezer.com/search/", "deezer"),
        new("SoundCloud", GetIcon("soundcloud.com"), "https://soundcloud.com/search?q=", "soundcloud"),
        new("Amazon Music", GetIcon("music.amazon.com"), "https://music.amazon.com/search/", "amazonmusic"),
    ];

    public static MusicPlayer? Find(string name) => All.FirstOrDefault(p => p.Name == name);

    public string GetSearchUrl(string text) => _searchUrl + Uri.EscapeDataString(text);

    /// <param name="appId">El identificador que da Windows, como «Spotify.exe».</param>
    public static MusicPlayer? FromApp(string appId)
    {
        var id = Compact(appId);
        return All.FirstOrDefault(p => p._apps.Any(id.Contains));
    }

    /// <summary>La plataforma de una pestaña en la que suena la canción, por el título de la ventana: «Canción - YouTube - Opera».</summary>
    public static MusicPlayer? FromWindow(string window, string song)
    {
        var start = window.IndexOf(song, StringComparison.CurrentCultureIgnoreCase);
        if (song.Length == 0 || start < 0) return null;
        var rest = window[Math.Min(window.Length, start + song.Length)..];
        // La web de Spotify no pone su nombre mientras suena algo: «Canción • Artista».
        return All.FirstOrDefault(p => rest.Contains(p.Name, StringComparison.OrdinalIgnoreCase)) ?? (rest.StartsWith(" • ", StringComparison.Ordinal) ? Spotify : null);
    }

    internal static string Compact(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static string GetIcon(string site) =>
        $"https://t3.gstatic.com/faviconV2?client=SOCIAL&type=FAVICON&fallback_opts=TYPE,SIZE,URL&url=https://{site}&size=128";
}

/// <param name="IsSure">Se ha reconocido; si no, solo se supone.</param>
public readonly record struct DetectedPlayer(MusicPlayer? Player, bool IsSure);

/// <summary>Averigua en qué plataforma suena la música. En un navegador hay que deducirlo del título de sus ventanas.</summary>
public sealed class PlayerDetector
{
    // El último es el identificador de Firefox, que no incluye su nombre.
    private static readonly string[] Browsers = ["chrom", "edge", "opera", "brave", "vivaldi", "fox", "browser", "308046b0af4a39cb"];
    // Aplicaciones de vídeo. Muchas son páginas web por dentro, así que también le dicen a Windows que es música.
    private static readonly string[] VideoApps =
        ["netflix", "primevideo", "amazonvideo", "disney", "hbomax", "crunchyroll", "twitch", "hulu", "paramount", "skyshowtime", "appletv"];
    private readonly ConcurrentDictionary<string, (string Song, MusicPlayer Player)> _seen = [];

    /// <param name="getWindows">Títulos de las ventanas abiertas; solo se piden si hacen falta.</param>
    /// <param name="assumed">La que se supone si suena en un navegador y no se puede saber.</param>
    public DetectedPlayer Detect(string appId, string song, string artist, Func<IReadOnlyList<string>> getWindows, MusicPlayer? assumed)
    {
        if (MusicPlayer.FromApp(appId) is { } known) return new(known, true);
        if (!IsBrowser(appId)) return default;

        var windows = getWindows();
        var found = windows.Select(w => MusicPlayer.FromWindow(w, song)).FirstOrDefault(p => p is not null);
        // Las plataformas de música siempre indican el artista; Netflix y otras páginas, no.
        if (found is null && artist.Length == 0) return default;
        found ??= (windows.Any(w => w.StartsWith(MusicPlayer.YouTubeMusic.Name, StringComparison.OrdinalIgnoreCase)) ? MusicPlayer.YouTubeMusic : null);
        if (found is not null)
        {
            _seen[appId] = (song, found);
            return new(found, true);
        }

        // Solo se ve el título de la pestaña activa; al cambiar de pestaña, vale lo que se vio antes.
        if (!_seen.TryGetValue(appId, out var last)) return new(assumed, false);
        return last.Song == song ? new(last.Player, true) : new(assumed ?? last.Player, false);
    }

    /// <summary>Indica si lo que suena puede no ser música. Los navegadores le dicen a Windows que todo lo es.</summary>
    /// <param name="isVideo">El programa ha dicho que es un vídeo.</param>
    public static bool MayBeVideo(string appId, DetectedPlayer detected, string album, bool isVideo)
    {
        // Una plataforma que solo se supone no demuestra nada: podría ser cualquier otra página.
        if (detected is { Player: { } player, IsSure: true }) return player == MusicPlayer.YouTube;
        // Solo las páginas de música indican el álbum.
        return isVideo || HasAny(appId, VideoApps) || IsBrowser(appId) && album.Length == 0;
    }

    private static bool IsBrowser(string appId) => HasAny(appId, Browsers);

    private static bool HasAny(string appId, string[] names)
    {
        var id = MusicPlayer.Compact(appId);
        return names.Any(id.Contains);
    }
}
