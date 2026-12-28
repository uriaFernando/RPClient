using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RPClient.App.Controls;

/// <summary>Imagen de la tarjeta. Espera a que se deje de escribir antes de descargarla.</summary>
public sealed class CardImage : Image
{
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(400);
    private CancellationTokenSource? _loading;

    public static readonly DependencyProperty AddressProperty = DependencyProperty.Register(nameof(Address), typeof(string), typeof(CardImage),
        new PropertyMetadata("", (d, _) => ((CardImage)d).Reload()));
    public static readonly DependencyProperty ApplicationIdProperty = DependencyProperty.Register(nameof(ApplicationId), typeof(string), typeof(CardImage),
        new PropertyMetadata("", (d, _) => ((CardImage)d).Reload()));

    public CardImage() => Stretch = Stretch.UniformToFill;

    public static ImageLoader? Loader { get; set; }

    /// <summary>Nombre de una imagen del portal o URL pública.</summary>
    public string? Address { get => (string?)GetValue(AddressProperty); set => SetValue(AddressProperty, value); }
    public string? ApplicationId { get => (string?)GetValue(ApplicationIdProperty); set => SetValue(ApplicationIdProperty, value); }

    private void Reload()
    {
        _loading?.Cancel();
        _loading = null;
        Source = null;
        var address = Address?.Trim() ?? "";
        if (address.Length > 0 && Loader is { } loader) _ = LoadAsync(loader, address);
    }

    private async Task LoadAsync(ImageLoader loader, string address)
    {
        using var loading = new CancellationTokenSource();
        _loading = loading;
        try
        {
            await Task.Delay(TypingDelay, loading.Token);
            var image = await loader.LoadAsync(ApplicationId ?? "", address, loading.Token);
            if (!loading.IsCancellationRequested) Source = image;
        }
        catch (OperationCanceledException)
        {
            // Se ha escrito otra dirección, que ya se está cargando.
        }
        finally
        {
            if (_loading == loading) _loading = null;
        }
    }
}
