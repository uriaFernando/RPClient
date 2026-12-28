using RPClient.Core.Live;

namespace RPClient.Core.Automation;

public enum RuleTrigger
{
    /// <summary>Un programa está abierto.</summary>
    Program,
    /// <summary>Suena música en el equipo.</summary>
    Music,
    /// <summary>Hace un rato que no se usa el equipo.</summary>
    Idle,
    /// <summary>Es una hora determinada.</summary>
    Schedule,
}

public enum RuleDays { Every, Weekdays, Weekend }

/// <summary>Mientras se cumpla, se muestra su perfil. Los datos de los otros tipos se conservan sin usarse.</summary>
public sealed record Rule
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public RuleTrigger Trigger { get; init; }
    public ProgramRef? Program { get; init; }
    public int IdleMinutes { get; init; } = 10;
    public RuleDays Days { get; init; }
    public TimeOnly From { get; init; } = new(9, 0);
    /// <summary>Si es anterior a <see cref="From"/>, el horario termina al día siguiente.</summary>
    public TimeOnly To { get; init; } = new(17, 0);
    /// <summary>Null = no mostrar nada.</summary>
    public Guid? ProfileId { get; init; }

    public LiveNeeds Needs => Trigger switch
    {
        RuleTrigger.Program => LiveNeeds.Programs,
        RuleTrigger.Music => LiveNeeds.Song,
        _ => LiveNeeds.None,
    };

    public bool IsMet(LiveData data) => Trigger switch
    {
        RuleTrigger.Program => Program is { } program && data.Programs.Contains(program.Process),
        RuleTrigger.Music => data.Song is not null,
        RuleTrigger.Idle => data.Idle >= TimeSpan.FromMinutes(Math.Max(1, IdleMinutes)),
        RuleTrigger.Schedule => IsInSchedule(data.Now.DateTime),
        _ => false,
    };

    private bool IsInSchedule(DateTime now)
    {
        var time = TimeOnly.FromDateTime(now);
        if (From == To) return IsOnDay(now);
        if (From < To) return time >= From && time < To && IsOnDay(now);
        // De madrugada cuenta el día en que empezó el horario.
        return time >= From ? IsOnDay(now) : time < To && IsOnDay(now.AddDays(-1));
    }

    private bool IsOnDay(DateTime date)
    {
        var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        return Days switch { RuleDays.Weekdays => !weekend, RuleDays.Weekend => weekend, _ => true };
    }
}
