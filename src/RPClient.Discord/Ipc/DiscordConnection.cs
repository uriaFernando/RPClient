using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RPClient.Discord.Ipc;

public sealed record DiscordUser(string Id, string Username, string? DisplayName, string? AvatarHash);

/// <summary>Una conexión ya autenticada con el cliente de Discord. Al cerrarla, Discord retira la presencia.</summary>
public sealed class DiscordConnection : IAsyncDisposable
{
    public const string DefaultPipePrefix = "discord-ipc-";
    private const int PipeCount = 10;
    private static readonly TimeSpan PipeTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);

    private readonly Stream _stream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _pending = new();
    private readonly TaskCompletionSource<DiscordUser> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task _readLoop = Task.CompletedTask;

    private DiscordConnection(Stream stream) => _stream = stream;

    public DiscordUser User { get; private set; } = null!;

    /// <summary>Termina, sin lanzar nunca, cuando la conexión deja de ser utilizable.</summary>
    public Task Completion => _readLoop;

    /// <exception cref="DiscordUnavailableException">Discord no está abierto o no responde.</exception>
    /// <exception cref="DiscordClosedException">Discord rechaza la conexión, p. ej. por un Application ID no válido.</exception>
    public static async Task<DiscordConnection> ConnectAsync(
        string applicationId, int? pipeNumber = null, string pipePrefix = DefaultPipePrefix, CancellationToken cancellationToken = default)
    {
        var pipe = await OpenPipeAsync(pipePrefix, pipeNumber, cancellationToken).ConfigureAwait(false);
        var connection = new DiscordConnection(pipe);
        try
        {
            connection._readLoop = Task.Run(connection.ReadLoopAsync, CancellationToken.None);
            await connection.SendAsync(IpcOpcode.Handshake,
                new JsonObject { ["v"] = 1, ["client_id"] = applicationId }, cancellationToken).ConfigureAwait(false);
            connection.User = await connection._ready.Task.WaitAsync(ReplyTimeout, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch (Exception e)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            // Si Discord explicó el cierre, ese motivo vale más que el fallo de escritura que provoca.
            if (connection._ready.Task.Exception?.InnerException is DiscordClosedException closed) throw closed;
            if (e is TimeoutException) throw new DiscordUnavailableException("Discord no ha respondido a tiempo.", e);
            throw;
        }
    }

    /// <summary>Publica una actividad, o la retira si es null, y espera la respuesta de Discord.</summary>
    public async Task SetActivityAsync(JsonObject? activity, CancellationToken cancellationToken = default)
    {
        var nonce = Guid.NewGuid().ToString("N");
        var reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[nonce] = reply;
        try
        {
            await SendAsync(IpcOpcode.Frame, new JsonObject
            {
                ["cmd"] = "SET_ACTIVITY",
                ["nonce"] = nonce,
                ["args"] = new JsonObject { ["pid"] = Environment.ProcessId, ["activity"] = activity?.DeepClone() },
            }, cancellationToken).ConfigureAwait(false);

            // El bucle de lectura pudo terminar antes de registrar esta orden y no la habría visto.
            if (_readLoop.IsCompleted) throw ConnectionLost();
            await reply.Task.WaitAsync(ReplyTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException e)
        {
            throw new DiscordUnavailableException("Discord no ha respondido a tiempo.", e);
        }
        finally
        {
            _pending.TryRemove(nonce, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdown.CancelAsync().ConfigureAwait(false);
        await _stream.DisposeAsync().ConfigureAwait(false);
        await _readLoop.ConfigureAwait(false);
    }

    private static async Task<Stream> OpenPipeAsync(string prefix, int? pipeNumber, CancellationToken cancellationToken)
    {
        var candidates = pipeNumber is { } only ? [only] : Enumerable.Range(0, PipeCount);
        Exception? last = null;
        foreach (var number in candidates)
        {
            var pipe = new NamedPipeClientStream(".", prefix + number, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(PipeTimeout, cancellationToken).ConfigureAwait(false);
                return pipe;
            }
            catch (Exception e)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                if (e is not (TimeoutException or IOException or UnauthorizedAccessException)) throw;
                last = e;
            }
        }
        throw new DiscordUnavailableException("No se encuentra Discord. Comprueba que la aplicación de escritorio está abierta.", last);
    }

    private async Task SendAsync(IpcOpcode opcode, JsonObject payload, CancellationToken cancellationToken) =>
        await SendAsync(new IpcFrame(opcode, JsonSerializer.SerializeToUtf8Bytes(payload)), cancellationToken).ConfigureAwait(false);

    private async Task SendAsync(IpcFrame frame, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await frame.WriteAsync(_stream, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            throw ConnectionLost(e);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadLoopAsync()
    {
        Exception reason;
        try
        {
            while (true)
            {
                var frame = await IpcFrame.ReadAsync(_stream, _shutdown.Token).ConfigureAwait(false);
                switch (frame.Opcode)
                {
                    case IpcOpcode.Ping:
                        await SendAsync(frame with { Opcode = IpcOpcode.Pong }, _shutdown.Token).ConfigureAwait(false);
                        break;
                    case IpcOpcode.Frame:
                        HandleMessage(frame.Payload);
                        break;
                    case IpcOpcode.Close:
                        throw ParseClose(frame.Payload);
                }
            }
        }
        catch (DiscordClosedException e)
        {
            reason = e;
        }
        catch (Exception e)
        {
            reason = ConnectionLost(e);
        }

        _ready.TrySetException(reason);
        // Evita avisos de excepción no observada cuando nadie espera ya la conexión.
        _ = _ready.Task.Exception;
        foreach (var reply in _pending.Values) reply.TrySetException(reason);
    }

    private void HandleMessage(byte[] payload)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var eventName = GetString(root, "evt");
        root.TryGetProperty("data", out var data);

        if (GetString(root, "cmd") == "DISPATCH" && eventName == "READY")
        {
            data.TryGetProperty("user", out var user);
            _ready.TrySetResult(new DiscordUser(
                GetString(user, "id") ?? "", GetString(user, "username") ?? "", GetString(user, "global_name"), GetString(user, "avatar")));
            return;
        }

        if (GetString(root, "nonce") is not { } nonce || !_pending.TryGetValue(nonce, out var reply)) return;
        if (eventName == "ERROR")
            reply.TrySetException(new DiscordCommandException(GetInt(data, "code"), GetString(data, "message") ?? "Error desconocido de Discord."));
        else
            reply.TrySetResult();
    }

    private static DiscordClosedException ParseClose(byte[] payload)
    {
        using var document = JsonDocument.Parse(payload);
        return new(GetInt(document.RootElement, "code"), GetString(document.RootElement, "message") ?? "Discord ha cerrado la conexión.");
    }

    private static DiscordUnavailableException ConnectionLost(Exception? inner = null) =>
        new("Se ha perdido la conexión con Discord.", inner);

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static int GetInt(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number) ? number : 0;
}
