using RPClient.Core.Automation;
using RPClient.Core.Live;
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
    /// <summary>«en» o «es». Vacío = el de Windows.</summary>
    public string Language { get; init; } = "";
    public bool ConnectOnLaunch { get; init; } = true;
    public bool CloseToTray { get; init; } = true;
    /// <summary>Cliente de Discord al que conectarse (0-9). Null = el primero disponible.</summary>
    public int? PipeNumber { get; init; }

    /// <summary>Cambiar de perfil según <see cref="Rules"/> mientras la presencia está activa.</summary>
    public bool AutomationEnabled { get; init; }
    /// <summary>Por orden de prioridad: se aplica la primera que se cumpla.</summary>
    public IReadOnlyList<Rule> Rules { get; init; } = [];
    /// <summary>Si no se cumple ninguna, mostrar el perfil que activó el usuario. Si no, nada.</summary>
    public bool ShowWithoutRule { get; init; } = true;

    /// <summary>Programas que nunca aparecen en los datos en vivo.</summary>
    public IReadOnlyList<ProgramRef> HiddenPrograms { get; init; } = [];

    /// <summary>Dónde se supone que suena la música del navegador si no se reconoce la página. Vacío = no suponer nada.</summary>
    public string WebPlayer { get; init; } = "";
    public VideoFilter Videos { get; init; }

    /// <summary>Avisar cuando haya una versión más reciente en GitHub.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>Atajos globales, como <c>Control+Alt+P</c>. Vacío = sin atajo.</summary>
    public string ToggleShortcut { get; init; } = "";
    public string NextShortcut { get; init; } = "";
}
