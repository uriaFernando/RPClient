namespace RPClient.Discord.Ipc;

/// <summary>No hay ningún cliente de Discord accesible, o la conexión se ha perdido.</summary>
public sealed class DiscordUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Discord ha rechazado una orden concreta; la conexión sigue abierta.</summary>
public sealed class DiscordCommandException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

/// <summary>Discord ha cerrado la conexión indicando un motivo.</summary>
public sealed class DiscordClosedException(int code, string message) : Exception(message)
{
    public const int InvalidClientId = 4000;
    public int Code { get; } = code;
}
