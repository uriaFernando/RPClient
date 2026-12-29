namespace RPClient.Windows;

/// <summary>Una conexión que se abre la primera vez que hace falta y se reutiliza en las siguientes.</summary>
/// <param name="lifetime">Cada cuánto se renueva, por si el otro lado se reinicia y deja de responder sin dar ningún error.</param>
public sealed class SharedConnection<T>(Func<T> open, TimeSpan lifetime, TimeProvider? time = null) where T : IDisposable
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private (T Connection, long OpenedAt)? _current;

    /// <summary>Si la consulta falla, la siguiente abre otra conexión.</summary>
    public TResult Use<TResult>(Func<T, TResult> query)
    {
        lock (_lock)
        {
            if (_current is { } old && _time.GetElapsedTime(old.OpenedAt) >= lifetime) Close();
            _current ??= (open(), _time.GetTimestamp());
            try
            {
                return query(_current.Value.Connection);
            }
            catch
            {
                Close();
                throw;
            }
        }
    }

    private void Close()
    {
        _current?.Connection.Dispose();
        _current = null;
    }
}
