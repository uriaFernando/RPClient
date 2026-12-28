using System.Collections.ObjectModel;
using System.Globalization;
using RPClient.Core.Automation;
using RPClient.Core.Live;

namespace RPClient.App.ViewModels;

/// <param name="Id">Null = no mostrar nada.</param>
public sealed record ProfileOption(Guid? Id, string Name);

public sealed record Choice<T>(T Value, string Name);

public sealed class RuleViewModel : Observable
{
    private readonly AutomationViewModel _owner;
    private string _minutes, _from, _to;

    public RuleViewModel(AutomationViewModel owner, Rule rule)
    {
        (_owner, Rule) = (owner, rule);
        _minutes = rule.IdleMinutes.ToString(CultureInfo.InvariantCulture);
        (_from, _to) = (Format(rule.From), Format(rule.To));
    }

    public Rule Rule { get; private set; }

    public RuleTrigger Trigger { get => Rule.Trigger; set => Update(Rule with { Trigger = value }); }
    public RuleDays Days { get => Rule.Days; set => Update(Rule with { Days = value }); }
    public string ProgramName => Rule.Program?.Name ?? "Elegir programa";
    public ProgramRef? Program { get => Rule.Program; set => Update(Rule with { Program = value }); }

    /// <summary>Null llega desde la lista desplegable mientras se actualizan sus opciones, y se ignora.</summary>
    public ProfileOption? Profile
    {
        get => _owner.Profiles.FirstOrDefault(p => p.Id == Rule.ProfileId);
        set { if (value is not null) Update(Rule with { ProfileId = value.Id }); }
    }

    public string Minutes
    {
        get => _minutes;
        set { _minutes = value; Update(ParseMinutes(value) is { } minutes ? Rule with { IdleMinutes = minutes } : Rule); }
    }

    public string From { get => _from; set { _from = value; Update(ParseTime(value) is { } time ? Rule with { From = time } : Rule); } }
    public string To { get => _to; set { _to = value; Update(ParseTime(value) is { } time ? Rule with { To = time } : Rule); } }

    /// <summary>Lo que falta para que la regla funcione.</summary>
    public string? Problem => Trigger switch
    {
        RuleTrigger.Program when Rule.Program is null => "Elige qué programa tiene que estar abierto.",
        RuleTrigger.Idle when ParseMinutes(_minutes) is null => "Escribe los minutos con un número, a partir de 1.",
        RuleTrigger.Schedule when ParseTime(_from) is null || ParseTime(_to) is null => "Escribe las horas como 14:30.",
        _ => _owner.GetProfileProblem(Rule.ProfileId),
    };

    public bool IsFirst => _owner.Rules.IndexOf(this) == 0;
    public Command MoveUp => new(() => _owner.MoveUp(this));
    public Command Remove => new(() => _owner.RemoveRule(this));
    public void Refresh() => RaiseAll();

    private void Update(Rule rule)
    {
        var changed = rule != Rule;
        Rule = rule;
        RaiseAll();
        if (changed) _owner.Save();
    }

    private static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
    private static TimeOnly? ParseTime(string text) =>
        TimeOnly.TryParseExact(text.Trim(), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    private static int? ParseMinutes(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= 1440 ? value : null;
}

/// <summary>Pantalla «Automático»: qué perfil se muestra según lo que ocurra en el equipo.</summary>
public sealed class AutomationViewModel : Observable
{
    private readonly MainViewModel _main;

    public AutomationViewModel(MainViewModel main)
    {
        _main = main;
        Rules = [.. main.Settings.Rules.Select(r => new RuleViewModel(this, r))];
    }

    public ObservableCollection<RuleViewModel> Rules { get; }
    public IReadOnlyList<ProfileOption> Profiles { get; private set; } = [];

    public IReadOnlyList<Choice<RuleTrigger>> Triggers { get; } =
    [
        new(RuleTrigger.Program, "tengo abierto"),
        new(RuleTrigger.Music, "suena música"),
        new(RuleTrigger.Idle, "no uso el equipo"),
        new(RuleTrigger.Schedule, "es este horario"),
    ];

    public IReadOnlyList<Choice<RuleDays>> DayOptions { get; } =
    [
        new(RuleDays.Every, "Todos los días"),
        new(RuleDays.Weekdays, "Lunes a viernes"),
        new(RuleDays.Weekend, "Fin de semana"),
    ];

    public bool HasRules => Rules.Count > 0;
    public bool HasSeveral => Rules.Count > 1;

    public bool IsEnabled
    {
        get => _main.Settings.AutomationEnabled;
        set { _main.UpdateSettings(s => s with { AutomationEnabled = value }); Raise(); }
    }

    public bool ShowWithoutRule
    {
        get => _main.Settings.ShowWithoutRule;
        set { _main.UpdateSettings(s => s with { ShowWithoutRule = value }); Raise(); }
    }

    public IReadOnlyList<Choice<bool>> Otherwise { get; } = [new(true, "El perfil que activé"), new(false, "Nada")];

    /// <summary>Las reglas solo actúan con la presencia activa; si no lo está, se ofrece activarla aquí mismo.</summary>
    public bool NeedsStart => IsEnabled && HasRules && !_main.IsRunning;
    public Command Start => new(_main.Toggle);

    internal void RefreshStatus() => Raise(nameof(NeedsStart));

    public Command AddRule => new(() =>
    {
        // La primera regla se crea para usarla; pedir además que se encienda sería un paso de más.
        if (!HasRules) IsEnabled = true;
        Rules.Add(new(this, new() { ProfileId = _main.Editor?.Profile.Id }));
        Save();
    });

    /// <summary>Vuelve a leer los perfiles, que pueden haber cambiado de nombre o de validez.</summary>
    public void Refresh()
    {
        Profiles = [.. _main.Profiles.Select(p => new ProfileOption(p.Id, p.Name)), new(null, "Nada")];
        RaiseAll();
        foreach (var rule in Rules) rule.Refresh();
    }

    internal string? GetProfileProblem(Guid? id) =>
        id is { } known && _main.FindPublishable(known) is null ? "Este perfil tiene errores. Corrígelo para que se pueda mostrar." : null;

    internal void RemoveProfile(Guid id)
    {
        foreach (var rule in Rules.Where(r => r.Rule.ProfileId == id).ToList()) Rules.Remove(rule);
        Save();
    }

    internal void MoveUp(RuleViewModel rule)
    {
        var index = Rules.IndexOf(rule);
        if (index > 0) Rules.Move(index, index - 1);
        Save();
    }

    internal void RemoveRule(RuleViewModel rule)
    {
        Rules.Remove(rule);
        Save();
    }

    internal void Save()
    {
        _main.UpdateSettings(s => s with { Rules = [.. Rules.Select(r => r.Rule)] });
        Raise(nameof(HasRules));
        Raise(nameof(HasSeveral));
        foreach (var rule in Rules) rule.Refresh();
    }
}
