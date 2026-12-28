using System.Collections.ObjectModel;
using System.Globalization;
using RPClient.Core.Profiles;
using RPClient.Core.Validation;

namespace RPClient.App.ViewModels;

/// <summary>Las partes de la tarjeta que se pueden elegir para editarlas.</summary>
public enum CardPart
{
    Activity,
    Details,
    State,
    LargeImage,
    SmallImage,
    Time,
    Buttons,
    MemberList,
}

/// <summary>Mensajes por campo. La clave es el campo del validador sin signos: <c>LargeImage.Url</c> → <c>LargeImageUrl</c>.</summary>
public sealed class FieldMessages(IEnumerable<ValidationIssue> issues)
{
    private readonly Dictionary<string, string> _messages = issues
        .GroupBy(i => Key(i.Field)).ToDictionary(g => g.Key, g => g.First().Message);

    public string? this[string field] => _messages.GetValueOrDefault(field);
    private static string Key(string field) => string.Concat(field.Where(char.IsLetterOrDigit));
}

public sealed class PartErrors(IEnumerable<ValidationIssue> errors)
{
    private readonly HashSet<CardPart> _parts = [.. errors.Select(e => EditorViewModel.PartOf(e.Field))];
    public bool this[string part] => _parts.Contains(Enum.Parse<CardPart>(part));
}

public sealed class ButtonViewModel(EditorViewModel editor, ProfileButton button) : Observable
{
    private string _label = button.Label;
    private string _url = button.Url;

    public int Index => editor.Buttons.IndexOf(this);
    public string Title => $"Botón {Index + 1}";
    public string RemoveLabel => $"Quitar el botón {Index + 1}";
    public string Label { get => _label; set { if (Set(ref _label, value)) editor.CommitButtons(); } }
    public string Url { get => _url; set { if (Set(ref _url, value)) editor.CommitButtons(); } }
    public string CardLabel => string.IsNullOrWhiteSpace(Label) ? "Botón sin texto" : Label;
    public string? LabelError => editor.Errors[$"Buttons{Index}Label"];
    public string? UrlError => editor.Errors[$"Buttons{Index}Url"];
    public Command Remove => new(() => editor.RemoveButton(this));
    public ProfileButton Value => new(Label, Url);
    public void Refresh() => RaiseAll();
}

/// <summary>Edición de un perfil. Cada cambio genera una copia nueva del perfil y vuelve a validarla.</summary>
public sealed class EditorViewModel : Observable
{
    private static readonly string[] TimeFormats = ["H:mm", "H:mm:ss"];

    private readonly Func<string, string?> _applicationName;
    private readonly HashSet<string> _revealed = [];
    private CardPart _part = CardPart.Details;
    private CardTimeText _time = new(null);
    private string _startTime;
    private string _endTime;

    public EditorViewModel(PresenceProfile profile, Func<string, string?> applicationName)
    {
        Profile = profile;
        _applicationName = applicationName;
        _startTime = FormatTime(profile.Timestamps.Start);
        _endTime = FormatTime(profile.Timestamps.End);
        Buttons = [.. profile.Buttons.Select(b => new ButtonViewModel(this, b))];
        (Issues, Errors, Warnings, PartErrors) = Check(profile);
    }

    /// <summary>El usuario ha modificado el perfil.</summary>
    public event Action? Changed;

    public PresenceProfile Profile { get; private set; }
    public IReadOnlyList<ValidationIssue> Issues { get; private set; }
    public FieldMessages Errors { get; private set; }
    public FieldMessages Warnings { get; private set; }
    public PartErrors PartErrors { get; private set; }

    public CardPart Part
    {
        get => _part;
        set { if (Set(ref _part, value)) Raise(nameof(PartTitle)); }
    }

    public string PartTitle => Part switch
    {
        CardPart.Activity => "Actividad",
        CardPart.Details => "Detalles",
        CardPart.State => "Estado",
        CardPart.LargeImage => "Imagen grande",
        CardPart.SmallImage => "Imagen pequeña",
        CardPart.Time => "Tiempo",
        CardPart.Buttons => "Botones",
        _ => "Lista de miembros",
    };

    // --- Campos del perfil ---

    public ActivityType Type { get => Profile.Type; set => Update(Profile with { Type = value }); }
    public StatusDisplay StatusDisplay { get => Profile.StatusDisplay; set => Update(Profile with { StatusDisplay = value }); }
    public string DisplayName { get => Profile.DisplayName; set => Update(Profile with { DisplayName = value }); }
    public string Details { get => Profile.Details; set => Update(Profile with { Details = value }); }
    public string DetailsUrl { get => Profile.DetailsUrl; set => Update(Profile with { DetailsUrl = value }); }
    public string State { get => Profile.State; set => Update(Profile with { State = value }); }
    public string StateUrl { get => Profile.StateUrl; set => Update(Profile with { StateUrl = value }); }
    public string LargeSource { get => Profile.LargeImage.Source; set => Update(Profile with { LargeImage = Profile.LargeImage with { Source = value } }); }
    public string LargeText { get => Profile.LargeImage.Text; set => Update(Profile with { LargeImage = Profile.LargeImage with { Text = value } }); }
    public string LargeUrl { get => Profile.LargeImage.Url; set => Update(Profile with { LargeImage = Profile.LargeImage with { Url = value } }); }
    public string SmallSource { get => Profile.SmallImage.Source; set => Update(Profile with { SmallImage = Profile.SmallImage with { Source = value } }); }
    public string SmallText { get => Profile.SmallImage.Text; set => Update(Profile with { SmallImage = Profile.SmallImage with { Text = value } }); }
    public string SmallUrl { get => Profile.SmallImage.Url; set => Update(Profile with { SmallImage = Profile.SmallImage with { Url = value } }); }

    /// <summary>Null llega desde la lista desplegable mientras se actualizan sus opciones, y se ignora.</summary>
    public string? ApplicationId
    {
        get => Profile.ApplicationId.Trim();
        set { if (value is not null) Update(Profile with { ApplicationId = value }); }
    }

    public bool ShowParty
    {
        get => Profile.Party is not null;
        set => Update(Profile with { Party = value ? Profile.Party ?? new(1, 4) : null });
    }

    public string PartySize { get => FormatNumber(Profile.Party?.Size); set => SetParty(p => p with { Size = ParseNumber(value) }); }
    public string PartyMax { get => FormatNumber(Profile.Party?.Max); set => SetParty(p => p with { Max = ParseNumber(value) }); }

    // --- Tiempo ---

    public TimestampMode TimeMode
    {
        get => Profile.Timestamps.Mode;
        set
        {
            var t = Profile.Timestamps with { Mode = value };
            if (value == TimestampMode.Custom && t is { Start: null, End: null })
            {
                // Un punto de partida válido, en lugar de recibir al usuario con un error.
                var now = DateTimeOffset.Now;
                now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
                t = t with { Start = now, End = now.AddHours(1) };
                _startTime = FormatTime(t.Start);
                _endTime = FormatTime(t.End);
            }
            Update(Profile with { Timestamps = t });
        }
    }

    public DateTime? StartDate { get => Profile.Timestamps.Start?.LocalDateTime.Date; set => SetMoment(true, value, _startTime); }
    public DateTime? EndDate { get => Profile.Timestamps.End?.LocalDateTime.Date; set => SetMoment(false, value, _endTime); }
    public string StartTime { get => _startTime; set { _startTime = value; SetMoment(true, StartDate, value); } }
    public string EndTime { get => _endTime; set { _endTime = value; SetMoment(false, EndDate, value); } }
    public string? StartTimeError => TimeError(StartDate, _startTime);
    public string? EndTimeError => TimeError(EndDate, _endTime);
    public bool HasTimeFormatError => TimeMode == TimestampMode.Custom && (StartTimeError ?? EndTimeError) is not null;

    // --- Opciones que se añaden y se quitan ---

    public bool ShowDetailsUrl => IsRevealed(nameof(DetailsUrl), DetailsUrl);
    public bool ShowStateUrl => IsRevealed(nameof(StateUrl), StateUrl);
    public bool ShowLargeText => IsRevealed(nameof(LargeText), LargeText);
    public bool ShowLargeUrl => IsRevealed(nameof(LargeUrl), LargeUrl);
    public bool ShowSmallText => IsRevealed(nameof(SmallText), SmallText);
    public bool ShowSmallUrl => IsRevealed(nameof(SmallUrl), SmallUrl);

    /// <summary>Muestra un campo opcional. El parámetro es el nombre de la propiedad.</summary>
    public Command Reveal => new(name => { _revealed.Add((string)name!); RaiseAll(); });

    /// <summary>Vacía y oculta un campo opcional.</summary>
    public Command Remove => new(parameter =>
    {
        var name = (string)parameter!;
        _revealed.Remove(name);
        GetType().GetProperty(name)!.SetValue(this, "");
        RaiseAll();
    });

    public ObservableCollection<ButtonViewModel> Buttons { get; }
    public bool HasButtons => Buttons.Count > 0;
    public bool CanAddButton => Buttons.Count < ProfileValidator.MaxButtons;
    public string AddButtonLabel => HasButtons ? "Añadir otro botón" : "Añadir botón";
    public Command AddButton => new(() =>
    {
        if (!CanAddButton) return;
        Buttons.Add(new(this, new("Más información", "https://")));
        CommitButtons();
    });

    internal void RemoveButton(ButtonViewModel button)
    {
        Buttons.Remove(button);
        CommitButtons();
    }

    internal void CommitButtons()
    {
        Update(Profile with { Buttons = [.. Buttons.Select(b => b.Value)] });
        foreach (var button in Buttons) button.Refresh();
    }

    // --- Tarjeta ---

    public string CardType => Type switch
    {
        ActivityType.Listening => "Escuchando",
        ActivityType.Watching => "Viendo",
        ActivityType.Competing => "Compitiendo en",
        _ => "Jugando a",
    };

    public string ApplicationName => _applicationName(Profile.ApplicationId) ?? "Tu aplicación";
    public string CardName => IsBlank(DisplayName) ? ApplicationName : DisplayName;
    public bool HasDetails => !IsBlank(Details);
    public string CardDetails => HasDetails ? Details : "Añadir detalles";
    public bool HasState => !IsBlank(State) || ShowParty;

    public string CardState
    {
        get
        {
            var party = Profile.Party is { } p ? $"({p.Size} de {p.Max})" : "";
            var text = $"{State.Trim()} {party}".Trim();
            return text.Length > 0 ? text : "Añadir estado";
        }
    }

    public string CardTimeText => _time.Text ?? "Tiempo sin indicar";
    public bool HasTime => _time.Text is not null;
    public bool HasProgress => _time.Progress is not null;
    public double Progress => _time.Progress ?? 0;

    public string MemberListText
    {
        get
        {
            var chosen = StatusDisplay switch { StatusDisplay.Details => Details, StatusDisplay.State => State, _ => CardName };
            return $"{CardType} {(IsBlank(chosen) ? CardName : chosen)}";
        }
    }

    /// <summary>Actualiza el contador de la tarjeta.</summary>
    public void Tick(DateTimeOffset now, DateTimeOffset? appliedAt, DateTimeOffset? connectedAt)
    {
        var time = CardTime.Describe(Profile, now, appliedAt, connectedAt);
        if (time == _time) return;
        _time = time;
        Raise(nameof(CardTimeText));
        Raise(nameof(HasTime));
        Raise(nameof(HasProgress));
        Raise(nameof(Progress));
    }

    /// <summary>Refresca los datos que dependen de los ajustes, como el nombre de la aplicación.</summary>
    public void Refresh() => RaiseAll();

    public void Rename(string name) => Update(Profile with { Name = name });

    public static CardPart PartOf(string field) => field switch
    {
        _ when field.StartsWith(nameof(PresenceProfile.Details)) => CardPart.Details,
        _ when field.StartsWith(nameof(PresenceProfile.StatusDisplay)) => CardPart.MemberList,
        _ when field.StartsWith(nameof(PresenceProfile.State)) || field == nameof(PresenceProfile.Party) => CardPart.State,
        _ when field.StartsWith(nameof(PresenceProfile.LargeImage)) => CardPart.LargeImage,
        _ when field.StartsWith(nameof(PresenceProfile.SmallImage)) => CardPart.SmallImage,
        _ when field.StartsWith(nameof(PresenceProfile.Timestamps)) => CardPart.Time,
        _ when field.StartsWith(nameof(PresenceProfile.Buttons)) => CardPart.Buttons,
        _ => CardPart.Activity,
    };

    private void Update(PresenceProfile profile)
    {
        if (profile == Profile)
        {
            RaiseAll();
            return;
        }
        Profile = profile;
        (Issues, Errors, Warnings, PartErrors) = Check(profile);
        RaiseAll();
        Changed?.Invoke();
    }

    private static (IReadOnlyList<ValidationIssue>, FieldMessages, FieldMessages, PartErrors) Check(PresenceProfile profile)
    {
        var issues = ProfileValidator.Validate(profile);
        var errors = issues.Where(i => i.Severity == IssueSeverity.Error).ToList();
        return (issues, new(errors), new(issues.Where(i => i.Severity == IssueSeverity.Warning)), new(errors));
    }

    private bool IsRevealed(string field, string value) => value.Length > 0 || _revealed.Contains(field);

    private void SetParty(Func<ProfileParty, ProfileParty> change)
    {
        if (Profile.Party is { } party) Update(Profile with { Party = change(party) });
    }

    private void SetMoment(bool isStart, DateTime? date, string time)
    {
        var current = isStart ? Profile.Timestamps.Start : Profile.Timestamps.End;
        DateTimeOffset? moment = null;
        if (date is { } day)
        {
            // Con una hora a medio escribir se conserva la anterior; el error se muestra junto al campo.
            var timeOfDay = time.Trim().Length == 0 ? TimeSpan.Zero
                : ParseTime(time) ?? current?.LocalDateTime.TimeOfDay ?? TimeSpan.Zero;
            moment = new DateTimeOffset(DateTime.SpecifyKind(day.Date + timeOfDay, DateTimeKind.Local));
        }
        var t = Profile.Timestamps;
        Update(Profile with { Timestamps = isStart ? t with { Start = moment } : t with { End = moment } });
    }

    private static string? TimeError(DateTime? date, string time) =>
        date is null || time.Trim().Length == 0 || ParseTime(time) is not null ? null : "Escribe la hora como 14:30.";

    private static TimeSpan? ParseTime(string text) =>
        DateTime.TryParseExact(text.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value.TimeOfDay : null;

    private static string FormatTime(DateTimeOffset? value) =>
        value?.LocalDateTime.ToString(value.Value.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture) ?? "";

    private static string FormatNumber(int? value) => value is null or 0 ? "" : value.Value.ToString(CultureInfo.InvariantCulture);
    private static int ParseNumber(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static bool IsBlank(string value) => string.IsNullOrWhiteSpace(value);
}
