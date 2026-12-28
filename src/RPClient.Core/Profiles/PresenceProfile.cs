namespace RPClient.Core.Profiles;

/// <summary>Tipos que Discord admite por el canal local. Streaming (1) y Custom (4) no están permitidos.</summary>
public enum ActivityType
{
    Playing = 0,
    Listening = 2,
    Watching = 3,
    Competing = 5,
}

/// <summary>Qué texto aparece junto al usuario en la lista de miembros.</summary>
public enum StatusDisplay
{
    Name = 0,
    State = 1,
    Details = 2,
}

public enum TimestampMode
{
    /// <summary>No se envía ningún tiempo; Discord decide qué mostrar.</summary>
    Automatic,
    /// <summary>Desde que se conectó con Discord.</summary>
    SinceConnected,
    /// <summary>Desde que se activó el perfil.</summary>
    SinceApplied,
    /// <summary>La hora local, contada desde medianoche.</summary>
    TimeOfDay,
    /// <summary>Inicio, fin o ambos, elegidos por el usuario.</summary>
    Custom,
    /// <summary>Lo que lleva y lo que dura la canción que suena.</summary>
    Song,
}

public sealed record ProfileImage
{
    /// <summary>Nombre de un asset del Developer Portal o URL pública.</summary>
    public string Source { get; init; } = "";
    /// <summary>Mostrar la carátula de la canción que suena y, si no hay, la imagen de siempre.</summary>
    public bool SongCover { get; init; }
    /// <summary>Mostrar el logo de la plataforma en la que suena la música y, si no se reconoce, la imagen de siempre.</summary>
    public bool PlayerLogo { get; init; }
    public bool IsLive => SongCover || PlayerLogo;
    public string Text { get; init; } = "";
    public string Url { get; init; } = "";
}

public sealed record ProfileTimestamps
{
    public TimestampMode Mode { get; init; } = TimestampMode.Automatic;
    public DateTimeOffset? Start { get; init; }
    public DateTimeOffset? End { get; init; }
}

/// <summary>Alternativas que se turnan con el texto o la imagen principal.</summary>
public sealed record ProfileRotation
{
    /// <summary>Discord admite 5 cambios cada 20 segundos; así queda margen para los demás.</summary>
    public const int MinSeconds = 15;

    public int Seconds { get; init; } = 30;
    public IReadOnlyList<string> Details { get; init; } = [];
    public IReadOnlyList<string> State { get; init; } = [];
    /// <summary>Alternativas de la imagen grande.</summary>
    public IReadOnlyList<string> Images { get; init; } = [];

    public bool IsUsed => Details.Count + State.Count + Images.Count > 0;

    public bool SameAs(ProfileRotation other) => IsUsed == other.IsUsed && (!IsUsed || Seconds == other.Seconds
        && Details.SequenceEqual(other.Details) && State.SequenceEqual(other.State) && Images.SequenceEqual(other.Images));
}

public sealed record ProfileParty(int Size, int Max);

public sealed record ProfileButton(string Label, string Url);

/// <summary>Un perfil tal y como lo edita y guarda el usuario.</summary>
public sealed record PresenceProfile
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public string ApplicationId { get; init; } = "";

    public ActivityType Type { get; init; } = ActivityType.Playing;
    public StatusDisplay StatusDisplay { get; init; } = StatusDisplay.Name;

    /// <summary>Sustituye al nombre de la aplicación de Discord. Vacío = usar el de la aplicación.</summary>
    public string DisplayName { get; init; } = "";
    public string Details { get; init; } = "";
    public string DetailsUrl { get; init; } = "";
    public string State { get; init; } = "";
    public string StateUrl { get; init; } = "";

    public ProfileImage LargeImage { get; init; } = new();
    public ProfileImage SmallImage { get; init; } = new();
    public ProfileTimestamps Timestamps { get; init; } = new();
    public ProfileParty? Party { get; init; }
    public IReadOnlyList<ProfileButton> Buttons { get; init; } = [];
    public ProfileRotation Rotation { get; init; } = new();

    public PresenceProfile Duplicate(string name) => this with { Id = Guid.NewGuid(), Name = name };

    /// <summary>Indica si ambos se verían igual en Discord; el nombre del perfil no cuenta.</summary>
    public bool HasSamePresenceAs(PresenceProfile other)
    {
        // Las listas se comparan por referencia en los records, así que van aparte.
        return Buttons.SequenceEqual(other.Buttons) && Rotation.SameAs(other.Rotation)
            && this with { Id = other.Id, Name = other.Name, Buttons = other.Buttons, Rotation = other.Rotation } == other;
    }
}
