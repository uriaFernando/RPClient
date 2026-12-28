using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RPClient.Core.Live;

/// <param name="Text">Lo que se escribe en el campo.</param>
public sealed record TokenInfo(string Text, string Label);

/// <summary>Textos con datos en vivo, como <c>Escuchando {cancion}</c>.</summary>
public static partial class TextTemplate
{
    private const string Countdown = "dias_hasta";
    private const string SongLink = "enlace_cancion";
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    private static readonly string[] DateFormats = ["d/M/yyyy", "yyyy-M-d"];
    private static readonly char[] Separators = [' ', '-', '–', '—', '·', '|', ',', ':', '/'];

    private static readonly Dictionary<string, (LiveNeeds Needs, Func<LiveData, string?> Read)> Values = new()
    {
        ["cancion"] = (LiveNeeds.Song, d => d.Song?.Title),
        ["artista"] = (LiveNeeds.Song, d => d.Song?.Artist),
        ["album"] = (LiveNeeds.Song, d => d.Song?.Album),
        ["reproductor"] = (LiveNeeds.Song | LiveNeeds.Player, d => d.Song?.Player?.Name),
        [SongLink] = (LiveNeeds.Song | LiveNeeds.Player | LiveNeeds.Link, d => d.SongUrl),
        ["app"] = (LiveNeeds.App, d => d.App),
        ["hora"] = (LiveNeeds.None, d => d.Now.ToString("H:mm", Spanish)),
        ["fecha"] = (LiveNeeds.None, d => d.Now.ToString("d 'de' MMMM", Spanish)),
        ["cpu"] = (LiveNeeds.Usage, d => d.Cpu is { } value ? $"{value} %" : null),
        ["ram"] = (LiveNeeds.Usage, d => d.Memory is { } value ? $"{value} %" : null),
    };

    /// <summary>Los datos que se ofrecen, en el orden del menú.</summary>
    public static IReadOnlyList<TokenInfo> GetTokens(DateTimeOffset now) =>
    [
        new("{cancion}", "Canción"),
        new("{artista}", "Artista"),
        new("{album}", "Álbum"),
        new("{reproductor}", "Reproductor"),
        new("{app}", "Programa en uso"),
        new("{hora}", "Hora"),
        new("{fecha}", "Fecha"),
        new($"{{{Countdown}:31/12/{now.Year}}}", "Días hasta una fecha"),
        new("{cpu}", "Uso del procesador"),
        new("{ram}", "Uso de la memoria"),
    ];

    /// <summary>Los que se ofrecen en un enlace. El primero es una dirección completa; los demás, partes de una.</summary>
    public static IReadOnlyList<TokenInfo> LinkTokens { get; } =
    [
        new($"{{{SongLink}}}", "Enlace a la canción"),
        new("{cancion}", "Canción"),
        new("{artista}", "Artista"),
        new("{album}", "Álbum"),
    ];

    public static bool IsWholeUrl(string token) => token.Trim() == LinkTokens[0].Text;

    /// <summary>Indica si se ha añadido algo a un dato que ya es una dirección completa.</summary>
    public static bool HasBadUrl(string text) => Tokens().Matches(text) is var tokens && tokens.Any(m => NameOf(m) == SongLink) && tokens[0].Value != text.Trim();

    /// <summary>Una dirección como la que saldría, para comprobar que está bien escrita.</summary>
    public static string GetSampleUrl(string text) => Tokens().Replace(text, m => !IsKnown(m) ? m.Value : NameOf(m) == SongLink ? "https://example.com" : "x");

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
        var (known, found) = (0, 0);
        var result = Tokens().Replace(text, match =>
        {
            if (!IsKnown(match)) return match.Value;
            known++;
            var value = ReadValue(match, data)?.Trim();
            if (string.IsNullOrEmpty(value)) return "";
            found++;
            return value;
        });
        if (known == 0) return text;
        if (found == 0) return "";
        // Un dato que falta puede dejar un separador suelto: «Canción - ».
        if (found < known) result = result.Trim(Separators);
        return Shorten(result.Trim(), maxLength);
    }

    private static string? ReadValue(Match match, LiveData data)
    {
        if (NameOf(match) != Countdown) return Values[NameOf(match)].Read(data);
        if (ParseDate(match) is not { } date) return null;
        return Math.Max(0, date.DayNumber - DateOnly.FromDateTime(data.Now.DateTime).DayNumber).ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsKnown(Match match) => NameOf(match) is var name && (name == Countdown || Values.ContainsKey(name));

    private static DateOnly? ParseDate(Match match) =>
        DateOnly.TryParseExact(match.Groups[2].Value.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Sin acentos ni mayúsculas, para que «{Canción}» también valga.</summary>
    private static string NameOf(Match match) => string.Concat(match.Groups[1].Value.Normalize(NormalizationForm.FormD)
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
