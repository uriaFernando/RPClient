namespace RPClient.Windows;

/// <summary>Garantiza una sola copia abierta por sesión. Las demás avisan a la primera para que se muestre.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _activate;
    private readonly RegisteredWaitHandle? _registration;

    public SingleInstance(string name = "RPClient")
    {
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Activate", out var isFirst);
        IsFirst = isFirst;
        if (isFirst)
            _registration = ThreadPool.RegisterWaitForSingleObject(
                _activate, (_, _) => ActivationRequested?.Invoke(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public bool IsFirst { get; }

    /// <summary>Otra copia ha intentado abrirse. Se lanza desde un hilo de fondo.</summary>
    public event Action? ActivationRequested;

    public void NotifyFirst() => _activate.Set();

    public void Dispose()
    {
        _registration?.Unregister(null);
        _activate.Dispose();
    }
}
