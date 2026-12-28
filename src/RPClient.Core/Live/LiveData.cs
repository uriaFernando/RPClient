namespace RPClient.Core.Live;

/// <summary>Un programa, por el nombre de su proceso y el que reconoce el usuario.</summary>
public sealed record ProgramRef(string Process, string Name);

/// <param name="Start">Cuándo habría empezado para estar donde está; null si el reproductor no lo dice.</param>
public sealed record Song(string Title, string Artist, string Album, DateTimeOffset? Start = null, DateTimeOffset? End = null)
{
    /// <summary>Dónde suena; null si no se reconoce o no se ha pedido.</summary>
    public MusicPlayer? Player { get; init; }

    /// <summary>Puede ser un vídeo cualquiera, y se ha pedido distinguirlo.</summary>
    public bool IsUnsure { get; init; }
}

/// <summary>Qué hacer con lo que suena fuera de un reproductor de música, como YouTube u otras páginas.</summary>
public enum VideoFilter
{
    /// <summary>Tratarlo como música.</summary>
    All,
    /// <summary>Solo si es una canción conocida.</summary>
    Songs,
    None,
}

/// <summary>Qué hay que consultar, para no leer del equipo nada que no se use.</summary>
[Flags]
public enum LiveNeeds
{
    None = 0,
    /// <summary>El programa en primer plano.</summary>
    App = 1,
    Song = 2,
    /// <summary>Uso de procesador y memoria.</summary>
    Usage = 4,
    /// <summary>Los programas abiertos.</summary>
    Programs = 8,
    /// <summary>La carátula de la canción, que se busca por Internet.</summary>
    Cover = 16,
    /// <summary>En qué plataforma suena.</summary>
    Player = 32,
    /// <summary>La dirección de la canción, que puede buscarse por Internet.</summary>
    Link = 64,
}

/// <summary>Lo que ocurre en el equipo en un momento dado. Null significa que no hay dato.</summary>
public sealed record LiveData(DateTimeOffset Now)
{
    public string? App { get; init; }
    public Song? Song { get; init; }
    /// <summary>Dirección pública de la carátula.</summary>
    public string? Cover { get; init; }
    /// <summary>Dirección de la canción en la plataforma en la que suena.</summary>
    public string? SongUrl { get; init; }
    public int? Cpu { get; init; }
    public int? Memory { get; init; }
    public TimeSpan Idle { get; init; }
    /// <summary>Procesos abiertos, sin distinguir mayúsculas.</summary>
    public IReadOnlySet<string> Programs { get; init; } = new HashSet<string>();
}

public interface ILiveSource
{
    /// <summary>Programas que nunca se muestran, por el nombre de su proceso.</summary>
    IReadOnlyCollection<string> Hidden { get; set; }

    /// <summary>La plataforma que se supone cuando suena en un navegador y no se reconoce la página.</summary>
    MusicPlayer? WebPlayer { get; set; }

    VideoFilter Videos { get; set; }

    LiveData Read(LiveNeeds needs);
}
