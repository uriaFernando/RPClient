namespace RPClient.Windows;

/// <summary>Garantiza una sola copia abierta por sesión. Las demás avisan a la primera para que se muestre.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _activate;
    private readonly ManualResetEvent _stop = new(false);
    private readonly Thread? _listener;

    public SingleInstance(string name = "RPClient")
    {
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Activate", out var isFirst);
        IsFirst = isFirst;
        if (!isFirst) return;
        _listener = new(Listen) { IsBackground = true, Name = "Una sola copia" };
        _listener.Start();
    }

    public bool IsFirst { get; }

    /// <summary>Otra copia ha intentado abrirse. Se lanza desde un hilo de fondo.</summary>
    public event Action? ActivationRequested;

    public void NotifyFirst() => _activate.Set();

    public void Dispose()
    {
        // Mientras el hilo espere, el evento sigue vivo y otra copia no podría ser la primera.
        _stop.Set();
        _listener?.Join();
        _activate.Dispose();
        _stop.Dispose();
    }

    private void Listen()
    {
        WaitHandle[] handles = [_stop, _activate];
        while (WaitHandle.WaitAny(handles) != 0) ActivationRequested?.Invoke();
    }
}
