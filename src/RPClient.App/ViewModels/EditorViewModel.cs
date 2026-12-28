using System.Collections.ObjectModel;
using System.Globalization;
using RPClient.Core;
using RPClient.Core.Live;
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

/// <summary>Qué sustituye a una imagen mientras suena música.</summary>
public enum LiveImage { None, Cover, Logo }

public sealed class ButtonViewModel(EditorViewModel editor, ProfileButton button) : Observable
{
    private string _label = button.Label;
    private string _url = button.Url;

    public int Index => editor.Buttons.IndexOf(this);
    public string Title => string.Format(Texts.ButtonNumber, Index + 1);
    public string RemoveLabel => string.Format(Texts.RemoveButton, Index + 1);
    public string Label { get => _label; set { if (Set(ref _label, value)) editor.CommitButtons(); } }
    public string Url { get => _url; set { if (Set(ref _url, value)) editor.CommitButtons(); } }
    public string CardLabel => string.IsNullOrWhiteSpace(Label) ? Texts.ButtonWithoutText : editor.RenderLabel(Label);
    public void RefreshCard() => Raise(nameof(CardLabel));
    public string? LabelError => editor.Errors[$"Buttons{Index}Label"];
    public string? UrlError => editor.Errors[$"Buttons{Index}Url"];
    public Command Remove => new(() => editor.RemoveButton(this));
    public ProfileButton Value => new(Label, Url);
    public void Refresh() => RaiseAll();
}

/// <summary>Un texto o una imagen que se turna con el principal.</summary>
public sealed class AlternativeViewModel(EditorViewModel editor, AlternativeList list, string text) : Observable
{
    private string _text = text;

    private int Index => list.Items.IndexOf(this);
    public string Text { get => _text; set { if (Set(ref _text, value)) editor.CommitAlternatives(list, Index + 1); } }
    public string Label => $"{list.Noun} {Index + 2}";
    public string RemoveLabel => string.Format(Texts.RemoveNamed, Label.ToLowerInvariant());
    public string? Error => editor.Errors[$"{list.Field}Rotation{Index}"];
    public string? Warning => editor.Warnings[$"{list.Field}Rotation{Index}"];
    public Command Remove => new(() => { list.Items.Remove(this); editor.CommitAlternatives(list, 0); });
    public void Refresh() => RaiseAll();
}

/// <summary>Las alternativas de un campo.</summary>
/// <param name="profileField">Campo del perfil, como lo nombra el validador.</param>
public sealed class AlternativeList(EditorViewModel editor, string profileField, Func<string> noun) : Observable
{
    private const int Max = 9;

    public string Field => profileField;
    public string Noun => noun();
    public ObservableCollection<AlternativeViewModel> Items { get; } = [];
    public bool HasItems => Items.Count > 0;
    /// <summary>Las imágenes no admiten datos en vivo: tienen que existir de antemano.</summary>
    public bool CanInsert => profileField != nameof(PresenceProfile.LargeImage);
    public bool CanAdd => Items.Count < Max;
    public IReadOnlyList<string> GetValues() => [.. Items.Select(i => i.Text)];

    /// <summary>Cuál se enseña en la tarjeta mientras se edita: 0 es la principal.</summary>
    public int Edited { get; set; }

    public Command Add => new(() =>
    {
        if (!CanAdd) return;
        Items.Add(new(editor, this, ""));
        editor.CommitAlternatives(this, 0);
    });

    public void Refresh()
    {
        RaiseAll();
        foreach (var item in Items) item.Refresh();
    }
}

/// <summary>Edición de un perfil. Cada cambio genera una copia nueva del perfil y vuelve a validarla.</summary>
public sealed class EditorViewModel : Observable
{
    private static readonly string[] TimeFormats = ["H:mm", "H:mm:ss"];

    private readonly Func<string, string?> _applicationName;
    private readonly HashSet<string> _revealed = [];
    private CardPart _part = CardPart.Details;
    private CardTimeText _time = new(null);
    private LiveData _data = new(DateTimeOffset.Now);
    private int? _turn;
    private PresenceProfile _rendered;
    private string _startTime;
    private string _endTime;

    public EditorViewModel(PresenceProfile profile, Func<string, string?> applicationName)
    {
        Profile = profile;
        _applicationName = applicationName;
        _startTime = FormatTime(profile.Timestamps.Start);
        _endTime = FormatTime(profile.Timestamps.End);
        Buttons = [.. profile.Buttons.Select(b => new ButtonViewModel(this, b))];
        MoreDetails = new(this, nameof(PresenceProfile.Details), () => Texts.Text);
        MoreState = new(this, nameof(PresenceProfile.State), () => Texts.Text);
        MoreImages = new(this, nameof(PresenceProfile.LargeImage), () => Texts.Image);
        Fill(MoreDetails, profile.Rotation.Details);
        Fill(MoreState, profile.Rotation.State);
        Fill(MoreImages, profile.Rotation.Images);
        _rendered = Render();
        (Issues, Errors, Warnings, PartErrors) = Check(profile);
    }

    /// <summary>Vuelve a escribir los avisos, que dependen del idioma.</summary>
    internal void Revalidate()
    {
        (Issues, Errors, Warnings, PartErrors) = Check(Profile);
        Refresh();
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
        CardPart.Activity => Texts.PartActivity,
        CardPart.Details => Texts.Details,
        CardPart.State => Texts.PartState,
        CardPart.LargeImage => Texts.LargeImage,
        CardPart.SmallImage => Texts.SmallImage,
        CardPart.Time => Texts.PartTime,
        CardPart.Buttons => Texts.PartButtons,
        _ => Texts.MemberList,
    };

    // --- Campos del perfil ---

    public ActivityType Type { get => Profile.Type; set => Update(Profile with { Type = value }); }
    /// <summary>Discord no deja elegir la prioridad: ordena por tipo y, si coincide, pone antes lo más reciente.</summary>
    public string TypeOrder => Type switch
    {
        ActivityType.Competing => Texts.TypeCompeting,
        ActivityType.Playing => Texts.TypePlaying,
        _ => Texts.TypeBelow,
    };
    public StatusDisplay StatusDisplay { get => Profile.StatusDisplay; set => Update(Profile with { StatusDisplay = value }); }
    public string DisplayName { get => Profile.DisplayName; set => Update(Profile with { DisplayName = value }); }
    public string Details { get => Profile.Details; set { MoreDetails.Edited = 0; Update(Profile with { Details = value }); } }
    public string DetailsUrl { get => Profile.DetailsUrl; set => Update(Profile with { DetailsUrl = value }); }
    public string State { get => Profile.State; set { MoreState.Edited = 0; Update(Profile with { State = value }); } }
    public string StateUrl { get => Profile.StateUrl; set => Update(Profile with { StateUrl = value }); }
    public string LargeSource { get => Profile.LargeImage.Source; set { MoreImages.Edited = 0; Update(Profile with { LargeImage = Profile.LargeImage with { Source = value } }); } }
    public IReadOnlyList<Choice<LiveImage>> LiveImages =>
    [
        new(LiveImage.None, Texts.WhileMusicSame),
        new(LiveImage.Cover, Texts.WhileMusicCover),
        new(LiveImage.Logo, Texts.WhileMusicLogo),
    ];
    public LiveImage LargeLive { get => LiveOf(Profile.LargeImage); set => Update(Profile with { LargeImage = WithLive(Profile.LargeImage, value) }); }
    public LiveImage SmallLive { get => LiveOf(Profile.SmallImage); set => Update(Profile with { SmallImage = WithLive(Profile.SmallImage, value) }); }
    public string LargeLabel => LabelOf(LargeLive);
    public string SmallLabel => LabelOf(SmallLive);
    public string? LargeLiveHint => HintOf(LargeLive);
    public string? SmallLiveHint => HintOf(SmallLive);

    private static LiveImage LiveOf(ProfileImage image) => image switch
    {
        { SongCover: true } => LiveImage.Cover,
        { PlayerLogo: true } => LiveImage.Logo,
        _ => LiveImage.None,
    };
    private static ProfileImage WithLive(ProfileImage image, LiveImage live) => image with { SongCover = live == LiveImage.Cover, PlayerLogo = live == LiveImage.Logo };
    private static string LabelOf(LiveImage live) => live switch { LiveImage.Cover => Texts.ImageIfNoCover, LiveImage.Logo => Texts.ImageIfNoLogo, _ => Texts.Image };
    private static string? HintOf(LiveImage live) => live switch
    {
        LiveImage.Cover => Texts.LiveCoverHint,
        LiveImage.Logo => Texts.LiveLogoHint,
        _ => null,
    };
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
    public string AddButtonLabel => HasButtons ? Texts.AddAnotherButton : Texts.AddButton;
    public Command AddButton => new(() =>
    {
        if (!CanAddButton) return;
        Buttons.Add(new(this, new(Texts.MoreInformation, "https://")));
        CommitButtons();
    });

    internal void RemoveButton(ButtonViewModel button)
    {
        Buttons.Remove(button);
        CommitButtons();
    }

    /// <summary>Si faltan los datos, el botón no se vería en Discord; aquí se deja tal como está escrito.</summary>
    internal string RenderLabel(string label) => FirstWithText(TextTemplate.Render(label, _data, ProfileValidator.MaxButtonLabel), label);

    internal void CommitButtons()
    {
        Update(Profile with { Buttons = [.. Buttons.Select(b => b.Value)] });
        foreach (var button in Buttons) button.Refresh();
    }

    // --- Alternativas que se turnan ---

    public AlternativeList MoreDetails { get; }
    public AlternativeList MoreState { get; }
    public AlternativeList MoreImages { get; }

    public IReadOnlyList<Choice<int>> RotationTimes =>
        [new(15, string.Format(Texts.Seconds, 15)), new(30, string.Format(Texts.Seconds, 30)), new(60, Texts.Minute),
            new(300, string.Format(Texts.Minutes, 5)), new(600, string.Format(Texts.Minutes, 10)), new(1800, string.Format(Texts.Minutes, 30))];

    /// <summary>Null llega si el archivo tiene una duración que no está en la lista, y se conserva.</summary>
    public int? RotationSeconds
    {
        get => Profile.Rotation.Seconds;
        set { if (value is { } seconds) Update(Profile with { Rotation = Profile.Rotation with { Seconds = seconds } }); }
    }

    internal void CommitAlternatives(AlternativeList list, int edited)
    {
        list.Edited = edited;
        Update(Profile with
        {
            Rotation = Profile.Rotation with { Details = MoreDetails.GetValues(), State = MoreState.GetValues(), Images = MoreImages.GetValues() },
        });
    }

    private void Fill(AlternativeList list, IReadOnlyList<string> values)
    {
        foreach (var value in values) list.Items.Add(new(this, list, value));
    }

    // --- Tarjeta ---

    public string CardType => Type switch
    {
        ActivityType.Listening => Texts.ListeningTo,
        ActivityType.Watching => Texts.Watching,
        ActivityType.Competing => Texts.CompetingIn,
        _ => Texts.PlayingGame,
    };

    public string ApplicationName => _applicationName(Profile.ApplicationId) ?? Texts.YourApplication;
    public string CardName => IsBlank(_rendered.DisplayName) ? ApplicationName : _rendered.DisplayName;
    public bool HasDetails => !IsBlank(_rendered.Details);
    // Un dato sin valor no se vería en Discord; aquí se deja escrito, atenuado, para que se sepa que está.
    public string CardDetails => FirstWithText(_rendered.Details, Pick(Details, MoreDetails), Texts.AddDetails);
    public bool HasState => !IsBlank(_rendered.State) || ShowParty;
    public string CardLargeSource => _rendered.LargeImage.Source;
    public string CardLargeLabel => FirstWithText(CardLargeSource, LargeLive switch { LiveImage.Cover => Texts.NoCover, LiveImage.Logo => Texts.NoLogo, _ => Texts.AddImage });
    public string CardSmallSource => _rendered.SmallImage.Source;

    public string CardState
    {
        get
        {
            var party = Profile.Party is { } p ? string.Format(Texts.PartyCount, p.Size, p.Max) : "";
            var text = $"{_rendered.State.Trim()} {party}".Trim();
            return FirstWithText(text, Pick(State, MoreState), Texts.AddState);
        }
    }

    public string CardTimeText => _time.Text ?? (TimeMode == TimestampMode.Song ? Texts.TimeWhenMusic : Texts.TimeUnset);
    public bool HasTime => _time.Text is not null;
    public bool HasProgress => _time.Progress is not null;
    public double Progress => _time.Progress ?? 0;

    public string MemberListText
    {
        get
        {
            var chosen = StatusDisplay switch { StatusDisplay.Details => _rendered.Details, StatusDisplay.State => _rendered.State, _ => CardName };
            return $"{CardType} {(IsBlank(chosen) ? CardName : chosen)}";
        }
    }

    /// <summary>Actualiza el contador y los datos en vivo de la tarjeta.</summary>
    /// <param name="isPublished">Lo que se edita es lo que se está mostrando, así que las alternativas se turnan como en Discord.</param>
    public void Tick(LiveData data, DateTimeOffset? shownAt, DateTimeOffset? connectedAt, bool isPublished)
    {
        _data = data;
        _turn = isPublished && shownAt is { } start ? ProfileRenderer.GetTurn(Profile.Rotation, data.Now, start) : null;
        var rendered = Render();
        if (!rendered.HasSamePresenceAs(_rendered))
        {
            _rendered = rendered;
            foreach (var name in new[] { nameof(CardName), nameof(CardDetails), nameof(HasDetails), nameof(CardState), nameof(HasState), nameof(CardLargeSource), nameof(CardLargeLabel), nameof(CardSmallSource), nameof(MemberListText) })
                Raise(name);
            foreach (var button in Buttons) button.RefreshCard();
        }

        var time = CardTime.Describe(rendered, data.Now, shownAt, connectedAt);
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
        _turn = null;
        _rendered = Render();
        RaiseAll();
        foreach (var list in new[] { MoreDetails, MoreState, MoreImages }) list.Refresh();
        Changed?.Invoke();
    }

    private static (IReadOnlyList<ValidationIssue>, FieldMessages, FieldMessages, PartErrors) Check(PresenceProfile profile)
    {
        var issues = ProfileValidator.Validate(profile);
        var errors = issues.Where(i => i.Severity == IssueSeverity.Error).ToList();
        return (issues, new(errors), new(issues.Where(i => i.Severity == IssueSeverity.Warning)), new(errors));
    }

    private PresenceProfile Render() => ProfileRenderer.Render(Profile with
    {
        Details = Pick(Details, MoreDetails),
        State = Pick(State, MoreState),
        LargeImage = Profile.LargeImage with { Source = Pick(LargeSource, MoreImages) },
        Rotation = new(),
    }, _data, _data.Now);

    /// <summary>La alternativa a la que le toca o, mientras se edita, la última que se ha tocado.</summary>
    private string Pick(string first, AlternativeList list)
    {
        if (_turn is { } turn) return ProfileRenderer.Pick(first, list.GetValues(), turn);
        return list.Edited > 0 && list.Edited <= list.Items.Count ? list.Items[list.Edited - 1].Text : first;
    }

    private static string FirstWithText(params string[] options) => options.First(o => !IsBlank(o));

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
        date is null || time.Trim().Length == 0 || ParseTime(time) is not null ? null : Texts.TimeProblem;

    private static TimeSpan? ParseTime(string text) =>
        DateTime.TryParseExact(text.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value.TimeOfDay : null;

    private static string FormatTime(DateTimeOffset? value) =>
        value?.LocalDateTime.ToString(value.Value.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture) ?? "";

    private static string FormatNumber(int? value) => value is null or 0 ? "" : value.Value.ToString(CultureInfo.InvariantCulture);
    private static int ParseNumber(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static bool IsBlank(string value) => string.IsNullOrWhiteSpace(value);
}
