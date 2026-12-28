using System.Collections.Concurrent;
using System.Text.Json;

namespace RPClient.Discord;

/// <summary>
/// Consulta los datos públicos de una aplicación del Developer Portal, sin iniciar sesión.
/// Discord no documenta estas direcciones, así que cualquier fallo se trata como «no encontrado».
/// </summary>
public sealed class PortalClient(HttpClient http)
{
    private sealed record Application(string Name);
    private sealed record Asset(string Id, string Name);

    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, (DateTime At, Task<Asset[]?> Assets)> _assets = new();

    public async Task<string?> GetNameAsync(string applicationId, CancellationToken cancellation = default) =>
        (await GetAsync<Application>($"https://discord.com/api/v10/applications/{applicationId}/rpc", cancellation).ConfigureAwait(false))?.Name;

    /// <summary>Dirección de una imagen subida al portal, o null si no existe.</summary>
    public async Task<Uri?> FindAssetAsync(string applicationId, string name)
    {
        if (!_assets.TryGetValue(applicationId, out var entry) || DateTime.UtcNow - entry.At > CacheTime)
            _assets[applicationId] = entry = (DateTime.UtcNow,
                GetAsync<Asset[]>($"https://discord.com/api/v10/oauth2/applications/{applicationId}/assets", default));

        var asset = (await entry.Assets.ConfigureAwait(false))?.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return asset is null ? null : new($"https://cdn.discordapp.com/app-assets/{applicationId}/{asset.Id}.png?size=256");
    }

    private async Task<T?> GetAsync<T>(string url, CancellationToken cancellation) where T : class
    {
        try
        {
            using var stream = await http.GetStreamAsync(url, cancellation).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonSerializerOptions.Web, cancellation).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }
}
