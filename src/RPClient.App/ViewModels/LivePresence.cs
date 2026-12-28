using RPClient.Core.Automation;
using RPClient.Core.Live;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Discord;

namespace RPClient.App.ViewModels;

/// <summary>
/// Decide qué se muestra en cada momento: el perfil que activó el usuario o el de una regla,
/// con sus alternativas y datos en vivo ya resueltos.
/// </summary>
public sealed class LivePresence(PresenceService service)
{
    // La música tarda un instante en leerse: una regla que se cumpla en este margen ya se cumplía al elegir.
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(4);

    private AppSettings _settings = new();
    private Func<Guid, PresenceProfile?> _find = _ => null;
    // Lo que elige el usuario a mano manda hasta que cambia la regla que se cumplía en ese momento.
    private bool _chosenByHand;
    private Guid? _ruleWhenChosen;
    private DateTimeOffset _chosenAt;
    private PresenceProfile? _sent;
    private int? _sentPipe;

    /// <summary>El perfil que activó el usuario. Null = presencia desactivada.</summary>
    public PresenceProfile? Base { get; private set; }

    /// <summary>El perfil que se muestra, tal como se publicó. Null = nada, por no cumplirse ninguna regla o por pedirlo una.</summary>
    public PresenceProfile? Shown { get; private set; }

    public DateTimeOffset? ShownAt { get; private set; }

    /// <summary>La regla que decide ahora, si hay alguna.</summary>
    public Rule? Rule { get; private set; }

    /// <summary>Qué hay que leer del equipo para mantener al día la presencia.</summary>
    public LiveNeeds Needs => Base is null ? LiveNeeds.None : NeedsOf(Shown) | RuleNeeds;

    /// <summary>Indica si puede cambiar sola, sin que el usuario haga nada.</summary>
    public bool CanChange => Base is not null && (_settings.AutomationEnabled && _settings.Rules.Count > 0
        || Shown is { } shown && (shown.Rotation.IsUsed || ProfileRenderer.HasLiveParts(shown)));

    /// <summary>Lo que necesitan las reglas, aunque la presencia esté desactivada.</summary>
    public LiveNeeds RuleNeeds => _settings.AutomationEnabled ? _settings.Rules.Aggregate(LiveNeeds.None, (all, r) => all | r.Needs) : LiveNeeds.None;

    /// <param name="find">Busca un perfil que se pueda publicar; null si no existe o tiene errores.</param>
    public void Configure(AppSettings settings, Func<Guid, PresenceProfile?> find) => (_settings, _find) = (settings, find);

    /// <param name="byHand">El usuario ha elegido este perfil, así que se muestra aunque una regla pida otro.</param>
    public void Publish(PresenceProfile profile, bool byHand, LiveData data)
    {
        if (Base is not null && Shown?.Id == profile.Id)
        {
            // Son cambios de lo que ya se está mostrando: no alteran quién lo decidió.
            Shown = profile;
            if (Base.Id == profile.Id) Base = profile;
        }
        else
        {
            Base = profile;
            _ruleWhenChosen = FindRule(data)?.Id;
            // Si solo debe verse cuando lo pida su regla y no se cumple ninguna, activarlo es empezar a esperarla.
            _chosenByHand = byHand && (_ruleWhenChosen is not null || !IsWaitedFor(profile.Id));
            _chosenAt = data.Now;
        }
        Update(data);
    }

    /// <summary>Indica si el perfil solo se muestra cuando se cumple una regla.</summary>
    public bool IsWaitedFor(Guid id) => _settings.AutomationEnabled && !_settings.ShowWithoutRule && _settings.Rules.Any(r => r.ProfileId == id);

    public void Stop()
    {
        (Base, Shown, ShownAt, Rule, _chosenByHand) = (null, null, null, null, false);
        Send(null);
    }

    public void Update(LiveData data)
    {
        if (Base is null) return;
        var met = FindRule(data);
        if (_chosenByHand && met is not null && data.Now - _chosenAt < Settling) _ruleWhenChosen = met.Id;
        if (_chosenByHand && met?.Id != _ruleWhenChosen) _chosenByHand = false;
        Rule = _chosenByHand ? null : met;

        var target = Choose();
        // El mismo perfil conserva su versión publicada: los cambios a medias no se muestran.
        if (target?.Id != Shown?.Id) (Shown, ShownAt) = (target, target is null ? null : data.Now);
        Send(Shown is null ? null : ProfileRenderer.Render(Shown, data, ShownAt ?? data.Now));
    }

    private PresenceProfile? Choose()
    {
        if (Rule is not null) return Rule.ProfileId is { } id ? _find(id) : null;
        return _chosenByHand || !_settings.AutomationEnabled || _settings.ShowWithoutRule ? Base : null;
    }

    /// <summary>Qué datos en vivo usa un perfil, si hay alguno.</summary>
    public static LiveNeeds NeedsOf(PresenceProfile? profile) => profile is null ? LiveNeeds.None : ProfileRenderer.GetNeeds(profile);

    private Rule? FindRule(LiveData data) => !_settings.AutomationEnabled ? null
        : _settings.Rules.FirstOrDefault(r => r.IsMet(data) && (r.ProfileId is not { } id || _find(id) is not null));

    private void Send(PresenceProfile? profile)
    {
        if (profile is null)
        {
            if (_sent is not null) service.Stop();
        }
        else if (_sent?.Id != profile.Id || _sentPipe != _settings.PipeNumber || !_sent.HasSamePresenceAs(profile))
        {
            service.Apply(profile, _settings.PipeNumber);
        }
        (_sent, _sentPipe) = (profile, _settings.PipeNumber);
    }
}
