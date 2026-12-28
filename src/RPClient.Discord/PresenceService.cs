using System.Diagnostics;
using RPClient.Core;
using RPClient.Core.Activities;
using RPClient.Core.Profiles;
using RPClient.Core.Validation;
using RPClient.Discord.Ipc;

namespace RPClient.Discord;

public enum PresenceState
{
    /// <summary>Sin presencia activa.</summary>
    Stopped,
    Connecting,
    /// <summary>Discord no está disponible; se reintenta automáticamente.</summary>
    WaitingForDiscord,
    /// <summary>Conectado, con cambios aún por enviar.</summary>
    Connected,
    /// <summary>Discord ha aceptado la presencia actual.</summary>
    Published,
    /// <summary>Discord ha rechazado el perfil. No se reintenta hasta que cambie.</summary>
    Rejected,
}

public sealed record PresenceStatus(PresenceState State, DiscordUser? User = null, string? Error = null);

public sealed record PresenceServiceOptions
{
    public TimeProvider Time { get; init; } = TimeProvider.System;
    public string PipePrefix { get; init; } = DiscordConnection.DefaultPipePrefix;
    public int SendLimit { get; init; } = 5;
    public TimeSpan SendWindow { get; init; } = TimeSpan.FromSeconds(20);
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromSeconds(15);
}

/// <summary>
/// Mantiene publicado el perfil elegido: conecta, reconecta y respeta el límite de envíos.
/// Si hay varios cambios seguidos, solo se envía el último.
/// </summary>
public sealed class PresenceService : IAsyncDisposable
{
    private sealed record Target(PresenceProfile Profile, int? PipeNumber, DateTimeOffset AppliedAt);

    private static readonly TimeSpan ClockCheckInterval = TimeSpan.FromMinutes(1);

    private readonly PresenceServiceOptions _options;
    private readonly SendThrottle _throttle;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _lock = new();
    private readonly Task _worker;
    private Target? _target;
    private TaskCompletionSource _changed = NewSignal();

    // Solo los usa el bucle de RunAsync.
    private DiscordConnection? _connection;
    private Target? _connectedTo;
    private DateTimeOffset _connectedAt;
    private string? _lastSent;
    private PresenceStatus? _lastResult;
    private int _failures;

    public PresenceService(PresenceServiceOptions? options = null)
    {
        _options = options ?? new();
        _throttle = new(_options.Time, _options.SendLimit, _options.SendWindow);
        _worker = Task.Run(RunAsync, CancellationToken.None);
    }

    /// <summary>Se lanza desde un hilo de fondo; la interfaz debe pasar al suyo.</summary>
    public event Action<PresenceStatus>? StatusChanged;

    public PresenceStatus Status { get; private set; } = new(PresenceState.Stopped);

    /// <summary>Activa un perfil. Volver a aplicar el mismo, aunque se haya editado, no reinicia su contador.</summary>
    /// <exception cref="ProfileValidationException">El perfil tiene errores.</exception>
    public void Apply(PresenceProfile profile, int? pipeNumber = null)
    {
        var errors = ProfileValidator.Validate(profile).Where(i => i.Severity == IssueSeverity.Error).ToList();
        if (errors.Count > 0) throw new ProfileValidationException(errors);

        lock (_lock)
        {
            var appliedAt = _target?.Profile.Id == profile.Id ? _target.AppliedAt : _options.Time.GetUtcNow();
            SetTarget(new(profile, pipeNumber, appliedAt));
        }
    }

    /// <summary>Retira la presencia y se desconecta.</summary>
    public void Stop()
    {
        lock (_lock) SetTarget(null);
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync().ConfigureAwait(false);
        await _worker.ConfigureAwait(false);
        _shutdown.Dispose();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void SetTarget(Target? target)
    {
        _target = target;
        _changed.TrySetResult();
        _changed = NewSignal();
    }

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                Target? target;
                Task changed;
                lock (_lock) (target, changed) = (_target, _changed.Task);

                if (!CanReuseConnection(target)) await DisconnectAsync().ConfigureAwait(false);
                if (target is not null)
                {
                    await PublishAsync(target, changed).ConfigureAwait(false);
                    continue;
                }
                _failures = 0;
                SetStatus(new(PresenceState.Stopped));
                await WaitAsync(changed).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // Se está cerrando la aplicación.
        }
        finally
        {
            await DisconnectAsync().ConfigureAwait(false);
        }
    }

    private bool CanReuseConnection(Target? target) =>
        _connection is { Completion.IsCompleted: false } && target is not null
        && target.Profile.ApplicationId.Trim() == _connectedTo!.Profile.ApplicationId.Trim()
        && target.PipeNumber == _connectedTo.PipeNumber;

    private async Task DisconnectAsync()
    {
        if (_connection is not { } connection) return;
        _connection = null;
        await connection.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Da un paso para que Discord muestre el perfil y espera a que haga falta otro.</summary>
    private async Task PublishAsync(Target target, Task changed)
    {
        try
        {
            var connection = _connection ?? await ConnectAsync(target).ConfigureAwait(false);
            await SendAsync(connection, target, changed).ConfigureAwait(false);
        }
        catch (DiscordCommandException e)
        {
            _lastResult = new(PresenceState.Rejected, _connection?.User, e.Message);
            SetStatus(_lastResult);
        }
        catch (DiscordClosedException e) when (e.Code == DiscordClosedException.InvalidClientId)
        {
            SetStatus(new(PresenceState.Rejected, null, Texts.DiscordUnknownApplication));
            await WaitAsync(changed).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (e is not (DiscordUnavailableException or DiscordClosedException))
                Trace.TraceError($"Error inesperado en la conexión con Discord: {e}");
            await DisconnectAsync().ConfigureAwait(false);
            SetStatus(new(PresenceState.WaitingForDiscord, null, e.Message));
            await WaitAsync(changed, delay: RetryDelay(_failures++)).ConfigureAwait(false);
        }
    }

    private async Task<DiscordConnection> ConnectAsync(Target target)
    {
        if (_failures == 0) SetStatus(new(PresenceState.Connecting));
        var connection = await DiscordConnection.ConnectAsync(
            target.Profile.ApplicationId.Trim(), target.PipeNumber, _options.PipePrefix, _shutdown.Token).ConfigureAwait(false);
        (_connection, _connectedTo, _connectedAt, _lastSent, _failures) = (connection, target, _options.Time.GetUtcNow(), null, 0);
        return connection;
    }

    private async Task SendAsync(DiscordConnection connection, Target target, Task changed)
    {
        var activity = ActivityJson.Create(ActivityBuilder.Build(
            target.Profile, new(_options.Time.GetLocalNow(), _connectedAt, target.AppliedAt)));
        var serialized = activity.ToJsonString();

        if (serialized == _lastSent)
        {
            // Puede haberse vuelto a lo ya enviado mientras otro cambio esperaba su turno.
            SetStatus(_lastResult!);
            // Con la hora local hay que revisar el reloj para detectar la medianoche o un cambio de hora.
            TimeSpan? recheck = target.Profile.Timestamps.Mode == TimestampMode.TimeOfDay ? ClockCheckInterval : null;
            await WaitAsync(changed, connection.Completion, recheck).ConfigureAwait(false);
            return;
        }

        if (_throttle.GetDelay() is var delay && delay > TimeSpan.Zero)
        {
            SetStatus(new(PresenceState.Connected, connection.User));
            await WaitAsync(changed, connection.Completion, delay).ConfigureAwait(false);
            return;
        }

        _throttle.Record();
        // Se marca antes de enviar: si Discord lo rechaza, repetir lo mismo no serviría.
        _lastSent = serialized;
        await connection.SetActivityAsync(activity, _shutdown.Token).ConfigureAwait(false);
        _lastResult = new(PresenceState.Published, connection.User);
        SetStatus(_lastResult);
    }

    private TimeSpan RetryDelay(int failures)
    {
        var delay = TimeSpan.FromSeconds(Math.Pow(2, Math.Min(failures, 10)));
        return delay < _options.MaxRetryDelay ? delay : _options.MaxRetryDelay;
    }

    /// <summary>Espera a que cambie el perfil, se pierda la conexión o venza el plazo.</summary>
    private async Task WaitAsync(Task changed, Task? disconnected = null, TimeSpan? delay = null)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        var timeout = Task.Delay(delay ?? Timeout.InfiniteTimeSpan, _options.Time, cancel.Token);
        await Task.WhenAny(changed, timeout, disconnected ?? timeout).ConfigureAwait(false);
        await cancel.CancelAsync().ConfigureAwait(false);
        _shutdown.Token.ThrowIfCancellationRequested();
    }

    private void SetStatus(PresenceStatus status)
    {
        if (status == Status) return;
        Status = status;
        try
        {
            StatusChanged?.Invoke(status);
        }
        catch (Exception e)
        {
            // Un fallo de la interfaz no debe detener la conexión.
            Trace.TraceError($"Error en StatusChanged: {e}");
        }
    }
}
