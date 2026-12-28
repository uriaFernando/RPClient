using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPClient.Core.Validation;
using RPClient.Discord;

namespace RPClient.App.Controls;

/// <summary>Descarga las imágenes de la vista previa: URLs públicas o imágenes subidas al portal.</summary>
public sealed class ImageLoader(HttpClient http, PortalClient portal)
{
    private const int MaxBytes = 10 * 1024 * 1024;

    /// <returns>Null si no existe o no se puede mostrar.</returns>
    public async Task<ImageSource?> LoadAsync(string applicationId, string source, CancellationToken cancellation)
    {
        try
        {
            var url = await FindAsync(applicationId, source).ConfigureAwait(false);
            if (url is null || url.Scheme is not ("http" or "https")) return null;

            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(MaxBytes, cancellation).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false);

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 256;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        // Una imagen corrupta o de un formato desconocido puede fallar con muchos tipos de error distintos.
        catch (Exception e) when (e is HttpRequestException or IOException or UriFormatException or NotSupportedException or ArgumentException
            or OperationCanceledException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException)
        {
            return null;
        }
    }

    private async Task<Uri?> FindAsync(string applicationId, string source)
    {
        if (source.Contains("://")) return new(source);
        return ProfileValidator.IsApplicationId(applicationId) ? await portal.FindAssetAsync(applicationId, source).ConfigureAwait(false) : null;
    }
}
