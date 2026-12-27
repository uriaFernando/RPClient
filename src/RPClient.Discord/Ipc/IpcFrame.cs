using System.Buffers.Binary;

namespace RPClient.Discord.Ipc;

public enum IpcOpcode
{
    Handshake = 0,
    Frame = 1,
    Close = 2,
    Ping = 3,
    Pong = 4,
}

/// <summary>Trama del canal local: opcode y longitud (int32 little-endian) seguidos de JSON en UTF-8.</summary>
public readonly record struct IpcFrame(IpcOpcode Opcode, byte[] Payload)
{
    private const int HeaderSize = 8;
    private const int MaxPayload = 1024 * 1024;

    public async Task WriteAsync(Stream stream, CancellationToken cancellationToken)
    {
        // Una sola escritura: Discord espera la cabecera y el contenido juntos.
        var buffer = new byte[HeaderSize + Payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, (int)Opcode);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), Payload.Length);
        Payload.CopyTo(buffer, HeaderSize);
        await stream.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <exception cref="EndOfStreamException">El otro extremo cerró el canal.</exception>
    public static async Task<IpcFrame> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[HeaderSize];
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var opcode = (IpcOpcode)BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (length is < 0 or > MaxPayload)
            throw new InvalidDataException($"Longitud de trama no válida: {length}.");

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return new IpcFrame(opcode, payload);
    }
}
