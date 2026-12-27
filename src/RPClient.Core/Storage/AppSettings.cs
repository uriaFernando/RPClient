namespace RPClient.Core.Storage;

/// <summary>Una aplicación del Developer Portal guardada con un nombre reconocible.</summary>
public sealed record SavedApplication(string Name, string ApplicationId);

public sealed record AppSettings
{
    public IReadOnlyList<SavedApplication> Applications { get; init; } = [];
    public Guid? ActiveProfileId { get; init; }
    public bool ConnectOnLaunch { get; init; } = true;
    public bool StartMinimized { get; init; }
    public bool CloseToTray { get; init; } = true;
    /// <summary>Cliente de Discord al que conectarse (0-9). Null = el primero disponible.</summary>
    public int? PipeNumber { get; init; }
}
