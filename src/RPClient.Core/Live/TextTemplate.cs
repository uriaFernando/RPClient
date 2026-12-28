using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RPClient.Core.Live;

/// <param name="Text">Lo que se escribe en el campo.</param>
public sealed record TokenInfo(string Text, string Label);

/// <summary>Textos con datos en vivo, como <c>Escuchando {cancion}</c>.</summary>
public static partial class TextTemplate
{
    private const string Countdown = "days_until";
    private const string SongLink = "song_link";
    private const string Artist = "artist";
    // «03/04» no significa lo mismo en todas partes, así que las barras solo valen con el nombre en español.
    private const string SpanishDate = "d/M/yyyy";
    private const string AnyDate = "yyyy-M-d";
    private static readonly char[] Separators = [' ', '-', '–', '—', '·', '|', ',', ':', '/'];

    // Los nombres en español valen en cualquier idioma: están en los perfiles ya guardados.
    private static readonly Dictionary<string, string> SpanishNames = new()
    {
        ["cancion"] = "song",
        ["artista"] = Artist,
        ["reproductor"] = "player",
        ["enlace_cancion"] = SongLink,
        ["hora"] = "time",
        ["fecha"] = "date",
        ["dias_hasta"] = Countdown,
    };

    private static readonly Dictionary<string, (LiveNeeds Needs, Func<LiveData, string?> Read)> Values = new()
    {
        ["song"] = (LiveNeeds.Song, d => d.Song?.Title),
        [Artist] = (LiveNeeds.Song, d => d.Song?.Artist),
        ["album"] = (LiveNeeds.Song, d => d.Song?.Album),
        ["player"] = (LiveNeeds.Song | LiveNeeds.Player, d => d.Song?.Player?.Name),
        [SongLink] = (LiveNeeds.Song | LiveNeeds.Player | LiveNeeds.Link, d => d.SongUrl),
        ["app"] = (LiveNeeds.App, d => d.App),
        ["time"] = (LiveNeeds.None, d => d.Now.ToString("H:mm", CultureInfo.InvariantCulture)),
        ["date"] = (LiveNeeds.None, d => d.Now.ToString(Language.IsSpanish ? "d 'de' MMMM" : "MMMM d", Language.Current)),
        ["cpu"] = (LiveNeeds.Usage, d => d.Cpu is { } value ? $"{value} %" : null),
        ["ram"] = (LiveNeeds.Usage, d => d.Memory is { } value ? $"{value} %" : null),
    };

    /// <summary>Un dato tal como se escribe en el idioma de la aplicación: «{song}» o «{cancion}».</summary>
    public static string Token(string name) =>
        $"{{{(Language.IsSpanish ? SpanishNames.FirstOrDefault(n => n.Value == name).Key ?? name : name)}}}";

    /// <summary>Una cuenta atrás hasta fin de año, para cambiarle la fecha.</summary>
    public static string GetCountdown(DateTimeOffset now) =>
        Token(Countdown)[..^1] + (Language.IsSpanish ? $":31/12/{now.Year}}}" : $":{now.Year}-12-31}}");

    /// <summary>Los datos que se ofrecen, en el orden del menú.</summary>
    public static IReadOnlyList<TokenInfo> GetTokens(DateTimeOffset now) =>
    [
        new(Token("song"), Texts.TokenSong),
        new(Token(Artist), Texts.TokenArtist),
        new(Token("album"), Texts.TokenAlbum),
        new(Token("player"), Texts.TokenPlayer),
        new(Token("app"), Texts.TokenApp),
        new(Token("time"), Texts.TokenTime),
        new(Token("date"), Texts.TokenDate),
        new(GetCountdown(now), Texts.TokenCountdown),
        new(Token("cpu"), Texts.TokenCpu),
        new(Token("ram"), Texts.TokenRam),
    ];

    /// <summary>Los que se ofrecen en un enlace. El primero es una dirección completa; los demás, partes de una.</summary>
    public static IReadOnlyList<TokenInfo> LinkTokens =>
    [
        new(Token(SongLink), Texts.TokenSongLink),
        new(Token("song"), Texts.TokenSong),
        new(Token(Artist), Texts.TokenArtist),
        new(Token("album"), Texts.TokenAlbum),
    ];

    public static bool IsWholeUrl(string token) => Tokens().Match(token) is { Success: true } match && match.Value == token.Trim() && NameOf(match) == SongLink;

    /// <summary>Indica si se ha añadido algo a un dato que ya es una dirección completa.</summary>
    public static bool HasBadUrl(string text) => Tokens().Matches(text) is var tokens && tokens.Any(m => NameOf(m) == SongLink) && tokens[0].Value != text.Trim();

    /// <summary>Una dirección como la que saldría, para comprobar que está bien escrita.</summary>
    public static string GetSampleUrl(string text) => Tokens().Replace(text, m => m switch
    {
        _ when !IsKnown(m) => m.Value,
        _ when NameOf(m) == SongLink => "https://example.com",
        _ => "x",
    });

    /// <summary>Sustituye los datos de un enlace. Si falta alguno o no cabe, devuelve un texto vacío: un enlace a medias no serviría.</summary>
    public static string RenderUrl(string text, LiveData data, int maxLength)
    {
        if (!HasTokens(text)) return text;
        var complete = true;
        var url = Tokens().Replace(text.Trim(), match =>
        {
            if (!IsKnown(match)) return match.Value;
            var value = ReadValue(match, data)?.Trim();
            if (string.IsNullOrEmpty(value)) complete = false;
            return NameOf(match) == SongLink ? value ?? "" : Uri.EscapeDataString(value ?? "");
        });
        return complete && url.Length <= maxLength ? url : "";
    }

    public static bool HasTokens(string text) => Tokens().Matches(text).Any(IsKnown);

    public static LiveNeeds GetNeeds(string text) => Tokens().Matches(text)
        .Aggregate(LiveNeeds.None, (needs, m) => Values.TryGetValue(NameOf(m), out var value) ? needs | value.Needs : needs);

    /// <summary>El primer dato que no existe, tal como está escrito, o null.</summary>
    public static string? FindUnknown(string text) => Tokens().Matches(text).FirstOrDefault(m => !IsKnown(m))?.Value;

    /// <summary>Indica si alguna cuenta atrás tiene una fecha que no se entiende.</summary>
    public static bool HasBadDate(string text) => Tokens().Matches(text).Any(m => NameOf(m) == Countdown && ParseDate(m) is null);

    /// <summary>
    /// Sustituye los datos por sus valores. Si ninguno tiene valor, devuelve un texto vacío:
    /// es mejor no mostrar la línea que dejar «Escuchando» a secas.
    /// </summary>
    public static string Render(string text, LiveData data, int maxLength)
    {
        var values = Tokens().Matches(text).Where(IsKnown).Select(m => ReadValue(m, data)?.Trim() ?? "").ToList();
        if (values.Count == 0) return text;
        if (values.TrueForAll(v => v.Length == 0)) return "";
        var next = 0;
        var result = Tokens().Replace(text, m => IsKnown(m) ? values[next++] : m.Value);
        // Un dato que falta puede dejar un separador suelto: «Canción - ».
        if (values.Contains("")) result = result.Trim(Separators);
        return Shorten(result.Trim(), maxLength);
    }

    private static string? ReadValue(Match match, LiveData data)
    {
        if (NameOf(match) != Countdown) return Values[NameOf(match)].Read(data);
        if (ParseDate(match) is not { } date) return null;
        return Math.Max(0, date.DayNumber - DateOnly.FromDateTime(data.Now.DateTime).DayNumber).ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsKnown(Match match) => NameOf(match) is var name && (name == Countdown || Values.ContainsKey(name));

    private static DateOnly? ParseDate(Match match)
    {
        string[] formats = Simplify(match) == Countdown ? [AnyDate] : [SpanishDate, AnyDate];
        return DateOnly.TryParseExact(match.Groups[2].Value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>El nombre en inglés, se haya escrito en el idioma que se haya escrito.</summary>
    private static string NameOf(Match match) => Simplify(match) is var name && SpanishNames.TryGetValue(name, out var english) ? english : name;

    /// <summary>Sin acentos ni mayúsculas, para que «{Canción}» también valga.</summary>
    private static string Simplify(Match match) => string.Concat(match.Groups[1].Value.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

    private static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength) return text;
        var end = maxLength - 1;
        // No se parte un emoji por la mitad.
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end].TrimEnd() + "…";
    }

    [GeneratedRegex(@"\{([\p{L}\p{M}_]+)(?::([^{}]*))?\}")]
    private static partial Regex Tokens();
}
