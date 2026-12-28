using RPClient.Core.Profiles;

namespace RPClient.Core.Storage;

/// <summary>Una aplicación del Developer Portal guardada con un nombre reconocible.</summary>
public sealed record SavedApplication(string Name, string ApplicationId);

public sealed record AppSettings
{
    public IReadOnlyList<SavedApplication> Applications { get; init; } = [];
    /// <summary>
    /// El último perfil tal y como se publicó. Se guarda entero para que, al abrir la aplicación,
    /// no se publiquen cambios que el usuario dejó a medias.
    /// </summary>
    public PresenceProfile? LastPublished { get; init; }
    public bool ConnectOnLaunch { get; init; } = true;
    public bool CloseToTray { get; init; } = true;
    /// <summary>Cliente de Discord al que conectarse (0-9). Null = el primero disponible.</summary>
    public int? PipeNumber { get; init; }
}
