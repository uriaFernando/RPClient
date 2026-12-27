namespace RPClient.Discord;

/// <summary>Ventana deslizante de envíos. Por defecto, el límite documentado por Discord: 5 cada 20 segundos.</summary>
public sealed class SendThrottle(TimeProvider time, int limit = 5, TimeSpan? window = null)
{
    private readonly TimeSpan _window = window ?? TimeSpan.FromSeconds(20);
    private readonly Queue<long> _sent = new();

    /// <summary>Cuánto hay que esperar antes del próximo envío; cero si ya se puede enviar.</summary>
    public TimeSpan GetDelay()
    {
        while (_sent.TryPeek(out var oldest) && time.GetElapsedTime(oldest) >= _window) _sent.Dequeue();
        return _sent.Count < limit ? TimeSpan.Zero : _window - time.GetElapsedTime(_sent.Peek());
    }

    public void Record() => _sent.Enqueue(time.GetTimestamp());
}
