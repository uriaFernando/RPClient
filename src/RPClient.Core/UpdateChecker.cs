using System.Text.Json;

namespace RPClient.Core;

/// <summary>Mira en GitHub si hay una versión más reciente. Solo avisa: no descarga ni instala nada.</summary>
/// <param name="version">La instalada, como «2.1.8+código». Las compilaciones de desarrollo, como «2.1.0-dev», no consultan nada.</param>
public sealed class UpdateChecker(HttpClient http, string version, TimeProvider? time = null)
{
    private sealed record Release(string? Tag_name);

    public const string DownloadUrl = "https://github.com/uriaFernando/RPClient/releases/latest";
    private const string LatestUrl = "https://api.github.com/repos/uriaFernando/RPClient/releases/latest";
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    // Al arrancar con Windows, la conexión puede tardar en estar lista.
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Version? _installed = Parse(version.Split('+')[0]);
    private long? _checkedAt;
    private TimeSpan _wait = RetryDelay;

    /// <summary>La versión instalada, tal como se enseña.</summary>
    public string Installed { get; } = version.Split('+')[0];

    public bool IsDue => _installed is not null && (_checkedAt is not { } at || _time.GetElapsedTime(at) >= _wait);

    /// <returns>La más reciente, si es posterior a la instalada. Null si no la hay o no se ha podido saber.</returns>
    public async Task<string?> FindNewerAsync()
    {
        (_checkedAt, _wait) = (_time.GetTimestamp(), RetryDelay);
        if (await GetLatestAsync().ConfigureAwait(false) is not { } latest) return null;
        _wait = Interval;
        return latest > _installed ? latest.ToString() : null;
    }

    private async Task<Version?> GetLatestAsync()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            // GitHub rechaza las consultas que no dicen qué programa las hace.
            request.Headers.UserAgent.Add(new("RPClient", null));
            using var response = await http.SendAsync(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var release = await JsonSerializer.DeserializeAsync<Release>(stream, JsonSerializerOptions.Web).ConfigureAwait(false);
            return Parse(release?.Tag_name?.TrimStart('v'));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    private static Version? Parse(string? text) => Version.TryParse(text, out var version) ? version : null;
}
