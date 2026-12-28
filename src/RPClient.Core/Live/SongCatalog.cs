using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RPClient.Core.Live;

/// <summary>
/// Completa la canción que suena con lo que no da el reproductor: una carátula que Discord admita, que tiene que ser
/// pública, y su dirección en la plataforma. Los servicios que consulta no piden cuenta.
/// </summary>
public sealed partial class SongCatalog : ILiveSource
{
    private sealed record Results(Track[]? Data);
    private sealed record Track(string? Title, int Duration, Artist? Artist, Album? Album);
    private sealed record Artist(string? Name);
    private sealed record Album(string? Title, string? Cover_big);
    private sealed record SpotifyMatch(string[]? Spotify_track_ids);

    /// <param name="Url">Null si no se encontró.</param>
    /// <param name="Seconds">Lo que duran las versiones de la canción que hay en el catálogo.</param>
    private sealed record Found(string? Url, params int[] Seconds);

    // Discord admite enlaces de hasta 256 caracteres en los textos y las imágenes.
    private const int MaxUrl = 256;
    private static readonly TimeSpan MaxSearch = TimeSpan.FromSeconds(4);

    private readonly ILiveSource _inner;
    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly Cache _covers, _spotify;
    private Song? _shown;
    private long _shownAt;

    public SongCatalog(ILiveSource inner, HttpClient http, TimeProvider? time = null)
    {
        (_inner, _http, _time) = (inner, http, time ?? TimeProvider.System);
        _covers = new(FindCoverAsync, _time);
        _spotify = new(FindInSpotifyAsync, _time);
    }

    public IReadOnlyCollection<string> Hidden { get => _inner.Hidden; set => _inner.Hidden = value; }
    public MusicPlayer? WebPlayer { get => _inner.WebPlayer; set => _inner.WebPlayer = value; }
    public VideoFilter Videos { get => _inner.Videos; set => (_inner.Videos, _shown) = (value, null); }

    public LiveData Read(LiveNeeds needs)
    {
        var data = _inner.Read(needs);
        _shown = Confirm(data.Song);
        if (_shown is not { } song) return data with { Song = null };
        return data with
        {
            Song = song,
            Cover = needs.HasFlag(LiveNeeds.Cover) && _covers.TryGet(song, out var cover) ? cover?.Url : null,
            SongUrl = needs.HasFlag(LiveNeeds.Link) ? GetUrl(song) : null,
        };
    }

    /// <summary>Descarta los vídeos que no son una canción del catálogo.</summary>
    private Song? Confirm(Song? song)
    {
        if (song is null) return null;
        if (song.IsUnsure && !MusicChannel().IsMatch(song.Artist))
        {
            // Mientras se busca se conserva la anterior un instante, para que la presencia no parpadee entre canciones.
            if (!_covers.TryGet(song, out var found)) return _shown is not null && _time.GetElapsedTime(_shownAt) < MaxSearch ? _shown : null;
            if (found is null || !found.Seconds.Any(s => HasLength(song, s))) return null;
        }
        _shownAt = _time.GetTimestamp();
        return song;
    }

    /// <summary>Un vídeo musical puede durar algo más o menos que la canción; una reacción o un análisis, mucho más.</summary>
    private static bool HasLength(Song song, int seconds) =>
        song.End - song.Start is not { } length || length.TotalSeconds >= seconds * 0.5 && length.TotalSeconds <= seconds * 1.5 + 30;

    private string? GetUrl(Song song)
    {
        if (song.Player is not { } player) return null;
        if (player == MusicPlayer.Spotify)
        {
            if (!_spotify.TryGet(song, out var exact)) return null;
            if (exact?.Url is not null) return exact.Url;
        }
        // Las demás no ofrecen el enlace exacto sin una cuenta de desarrollador; su buscador sí la encuentra.
        var artist = TopicSuffix().Replace(song.Artist, "");
        return new[] { $"{artist} {song.Title}".Trim(), song.Title }.Select(player.GetSearchUrl).FirstOrDefault(url => url.Length <= MaxUrl);
    }

    private async Task<Found?> FindInSpotifyAsync(Song song)
    {
        var url = "https://labs.api.listenbrainz.org/spotify-id-from-metadata/json"
            + $"?artist_name={Uri.EscapeDataString(song.Artist)}&track_name={Uri.EscapeDataString(song.Title)}&release_name={Uri.EscapeDataString(song.Album)}";
        if (await GetAsync<SpotifyMatch[]>(url).ConfigureAwait(false) is not { } matches) return null;
        var id = matches.SelectMany(m => m.Spotify_track_ids ?? []).FirstOrDefault(i => i.Length > 0 && i.All(char.IsAsciiLetterOrDigit));
        return new(id is null ? null : $"https://open.spotify.com/track/{id}");
    }

    private async Task<Found?> FindCoverAsync(Song song)
    {
        var title = Simplify(song.Title);
        var artist = Simplify(TopicSuffix().Replace(song.Artist, ""));
        // Con varios artistas, el catálogo a veces solo reconoce el primero.
        var first = Simplify(ArtistSeparators().Split(song.Artist)[0]);
        foreach (var query in new[] { $"{artist} {title}", $"{first} {title}", title }.Distinct())
        {
            if (await SearchAsync(query.Trim()).ConfigureAwait(false) is not { } tracks) return null;
            var matches = tracks.Where(t => Matches(t, song)).ToList();
            var match = matches
                .OrderByDescending(t => Normalize(Simplify(t.Title!)) == Normalize(title))
                .ThenByDescending(t => song.Album.Length > 0 && Normalize(t.Album!.Title) == Normalize(song.Album))
                .ThenBy(t => song.End - song.Start is { } length && Math.Abs(t.Duration - length.TotalSeconds) > 5).FirstOrDefault();
            if (match is not null) return new(match.Album!.Cover_big, [.. matches.Select(t => t.Duration)]);
        }
        return new(null);
    }

    private async Task<Track[]?> SearchAsync(string query) =>
        (await GetAsync<Results>($"https://api.deezer.com/search?limit=15&q={Uri.EscapeDataString(query)}").ConfigureAwait(false))?.Data;

    private async Task<T?> GetAsync<T>(string url) where T : class
    {
        try
        {
            using var stream = await _http.GetStreamAsync(url).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonSerializerOptions.Web).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Es mejor no mostrar ninguna carátula que la de otra canción.</summary>
    private static bool Matches(Track track, Song song)
    {
        if (track.Album?.Cover_big is not { } cover || !cover.StartsWith("https://", StringComparison.Ordinal) || cover.Contains("/cover//")) return false;
        var (title, artist) = (Normalize(Simplify(track.Title ?? "")), Normalize(track.Artist?.Name));
        var (songTitle, songArtist) = (Normalize(Simplify(song.Title)), Normalize(song.Artist));
        // En los vídeos, el artista suele estar en el título: «Queen – Bohemian Rhapsody (Official Video)».
        return title.Length > 0 && artist.Length > 0 && (Contains(songTitle, title) || Contains(title, songTitle))
            && (Contains($"{songArtist} {songTitle}", artist) || Contains(artist, songArtist));
    }

    private static bool Contains(string text, string words) => words.Length > 0 && $" {text} ".Contains($" {words} ", StringComparison.Ordinal);

    /// <summary>Quita lo que va entre paréntesis, como «(Official Video)» o «(feat. …)».</summary>
    private static string Simplify(string text) => Brackets().Replace(text, " ").Trim() is { Length: > 0 } simple ? simple : text.Trim();

    /// <summary>Solo letras y cifras, sin acentos ni mayúsculas.</summary>
    private static string Normalize(string? text)
    {
        var letters = (text ?? "").Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return string.Join(' ', string.Concat(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex(@"\([^()]*\)|\[[^\[\]]*\]")]
    private static partial Regex Brackets();

    /// <summary>YouTube llama «Artista - Topic» a los canales que crea automáticamente.</summary>
    [GeneratedRegex(@"\s+-\s+Topic$", RegexOptions.IgnoreCase)]
    private static partial Regex TopicSuffix();

    /// <summary>Los canales de YouTube que solo publican música.</summary>
    [GeneratedRegex(@"\s-\s+Topic$|VEVO$", RegexOptions.IgnoreCase)]
    private static partial Regex MusicChannel();

    [GeneratedRegex(@"\s*(?:,|&|;|\bfeat\b\.?|\bft\b\.?|\s-\s)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ArtistSeparators();

    /// <summary>Busca cada canción una sola vez, sin bloquear a quien pregunta.</summary>
    private sealed class Cache(Func<Song, Task<Found?>> find, TimeProvider time)
    {
        private const int MaxRemembered = 200;
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);
        private readonly Dictionary<(string, string, string), (long At, Task<Found?> Search)> _searches = [];

        /// <returns>False mientras se busca. Si la consulta falla, por ejemplo sin conexión, cuenta como no encontrada y se repite más tarde.</returns>
        public bool TryGet(Song song, out Found? found)
        {
            found = null;
            var key = (song.Title, song.Artist, song.Album);
            if (_searches.TryGetValue(key, out var entry))
            {
                if (!entry.Search.IsCompleted) return false;
                found = entry.Search.Result;
                if (found is not null || time.GetElapsedTime(entry.At) < RetryDelay) return true;
            }
            if (_searches.Count >= MaxRemembered) _searches.Clear();
            _searches[key] = (time.GetTimestamp(), Task.Run(() => find(song)));
            return false;
        }
    }
}
