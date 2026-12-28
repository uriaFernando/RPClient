using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RPClient.Discord.Ipc;

namespace RPClient.Tests;

/// <summary>Cliente de Discord simulado en un canal propio: las pruebas nunca tocan el Discord real.</summary>
internal sealed class FakeDiscord : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly string _pipeName;
    private readonly Task _loop;
    private NamedPipeServerStream? _current;

    public FakeDiscord(string prefix, int number = 0)
    {
        _pipeName = prefix + number;
        // El canal ya existe al volver del constructor, aunque el equipo tarde en arrancar el bucle.
        var first = Listen();
        _loop = Task.Run(() => RunAsync(first));
    }

    public static string NewPrefix() => $"rpclient-test-{Guid.NewGuid():N}-";

    public ConcurrentQueue<string> Handshakes { get; } = new();
    public BlockingCollection<JsonNode?> Activities { get; } = [];
    public BlockingCollection<string> Pongs { get; } = [];
    public string? RejectClientId { get; set; }
    /// <summary>Devuelve un mensaje para rechazar la actividad, o null para aceptarla.</summary>
    public Func<JsonNode?, string?> Judge { get; set; } = _ => null;

    public JsonNode? NextActivity(int seconds = 10) =>
        Activities.TryTake(out var activity, TimeSpan.FromSeconds(seconds)) ? activity : throw new TimeoutException("No llegó ninguna actividad.");

    public void DropConnection() => _current?.Dispose();

    public Task PingAsync(string text) =>
        new IpcFrame(IpcOpcode.Ping, Encoding.UTF8.GetBytes(text)).WriteAsync(_current!, _stop.Token);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _current?.Dispose();
        await _loop;
    }

    private NamedPipeServerStream Listen() =>
        _current = new(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private async Task RunAsync(NamedPipeServerStream? first)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = first ?? Listen();
                first = null;
                await pipe.WaitForConnectionAsync(_stop.Token);
                await ServeAsync(pipe);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    private async Task ServeAsync(Stream pipe)
    {
        while (true)
        {
            var frame = await IpcFrame.ReadAsync(pipe, _stop.Token);
            if (frame.Opcode == IpcOpcode.Pong)
            {
                Pongs.Add(Encoding.UTF8.GetString(frame.Payload));
                continue;
            }

            var message = JsonNode.Parse(frame.Payload)!;
            if (frame.Opcode == IpcOpcode.Handshake)
            {
                var clientId = (string)message["client_id"]!;
                Handshakes.Enqueue(clientId);
                if (clientId == RejectClientId)
                {
                    await SendAsync(pipe, IpcOpcode.Close, """{"code":4000,"message":"Invalid Client ID"}""");
                    return;
                }
                await SendAsync(pipe, IpcOpcode.Frame,
                    """{"cmd":"DISPATCH","evt":"READY","nonce":null,"data":{"v":1,"user":{"id":"42","username":"prueba","global_name":"Prueba","avatar":null}}}""");
                continue;
            }

            var activity = message["args"]!["activity"];
            var nonce = JsonSerializer.Serialize((string)message["nonce"]!);
            var error = Judge(activity);
            await SendAsync(pipe, IpcOpcode.Frame, error is null
                ? $$$"""{"cmd":"SET_ACTIVITY","evt":null,"nonce":{{{nonce}}},"data":{}}"""
                : $$$"""{"cmd":"SET_ACTIVITY","evt":"ERROR","nonce":{{{nonce}}},"data":{"code":4000,"message":{{{JsonSerializer.Serialize(error)}}}}}""");
            Activities.Add(activity?.DeepClone());
        }
    }

    private Task SendAsync(Stream pipe, IpcOpcode opcode, string json) =>
        new IpcFrame(opcode, Encoding.UTF8.GetBytes(json)).WriteAsync(pipe, _stop.Token);
}

internal sealed class ManualTime(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    public override long GetTimestamp() => Now.UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;
}
