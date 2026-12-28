using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Threading;
using RPClient.Core;
using RPClient.Core.Live;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Core.Validation;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.App.ViewModels;

public enum Screen { Editor, Automation, Settings, Welcome }

public enum StatusTone { Idle, Active, Error }

public sealed record PipeOption(string Name, int? Number);

public sealed class ApplicationViewModel(MainViewModel main, SavedApplication application) : Observable
{
    private string _name = application.Name;

    public string Id { get; } = application.ApplicationId;
    public string Name { get => _name; set { if (Set(ref _name, value)) main.SaveApplications(); } }
    public string RemoveLabel => string.Format(Texts.RemoveNamed, Name);
    public bool CanRemove => !main.Profiles.Any(p => p.ApplicationId.Trim() == Id);
    public string? InUse => CanRemove ? null : Texts.ApplicationInUse;
    public Command Remove => new(() => main.RemoveApplication(this));
    public SavedApplication Value => new(Name, Id);
    public void Refresh() => RaiseAll();
}

/// <summary>Estado completo de la aplicación. La ventana y la bandeja solo lo muestran.</summary>
public sealed class MainViewModel : Observable
{
    private readonly ProfileStore _profileStore;
    private readonly SettingsStore _settingsStore;
    private readonly LivePresence _live;
    private readonly ILiveSource _source;
    private readonly StartupRegistration _startup;
    private readonly Action<Action> _post;
    private readonly Func<string, Task<string?>> _findName;
    private readonly UpdateChecker? _updates;
    private readonly DispatcherTimer _saveTimer;
    private readonly List<PresenceProfile> _profiles;
    private AppSettings _settings;
    private EditorViewModel _editor = null!;
    private PresenceStatus _status = new(PresenceState.Stopped);
    private LiveData _data;
    private DateTimeOffset? _connectedAt;
    private Screen _screen;
    private string? _note;
    private bool _noteIsError;
    private bool _isRenaming;
    private string _renameText = "";
    private string _newApplicationId = "";
    private string? _newApplicationError;
    private bool _unsaved;
    private bool _visible = true;
    private string? _newVersion;

    /// <param name="source">De dónde salen los datos en vivo.</param>
    /// <param name="post">Ejecuta una acción en el hilo de la interfaz.</param>
    /// <param name="findName">Busca en Discord el nombre de una aplicación. Null si no lo encuentra.</param>
    public MainViewModel(AppPaths paths, PresenceService service, ILiveSource source, StartupRegistration startup, Action<Action> post, Func<string, Task<string?>> findName,
        UpdateChecker? updates = null)
    {
        _profileStore = new(paths.Profiles);
        _settingsStore = new(paths.Settings);
        _live = new(service);
        _source = source;
        _startup = startup;
        _post = post;
        _findName = findName;
        _updates = updates;
        _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => Flush();

        var settings = _settingsStore.Load();
        _settings = settings.Settings;
        Core.Language.Apply(_settings.Language);
        _source.Hidden = [.. _settings.HiddenPrograms.Select(p => p.Process)];
        _source.WebPlayer = MusicPlayer.Find(_settings.WebPlayer);
        _source.Videos = _settings.Videos;
        _data = _source.Read(LiveNeeds.None);
        var loaded = _profileStore.LoadAll();
        _profiles = [.. loaded.Profiles];
        Applications = [.. _settings.Applications.Select(a => new ApplicationViewModel(this, a))];
        AddMissingApplications();
        _live.Configure(_settings, FindPublishable);
        Automation = new(this);

        if (_profiles.Count > 0)
            Open(_profiles.Find(p => p.Id == _settings.LastPublished?.Id) ?? _profiles[0]);
        else if (Applications.Count > 0)
            AddProfile(new() { Name = Texts.MyProfile, ApplicationId = Applications[0].Id }, rename: false);
        _screen = Applications.Count == 0 ? Screen.Welcome : Screen.Editor;

        if (settings.BackupPath is not null)
            ShowNote(string.Format(Texts.SettingsReset, settings.BackupPath), isError: true);
        else if (loaded.Problems.Count > 0)
            ShowNote(string.Format(Texts.ProfilesNotOpened, loaded.Problems.Count, paths.Profiles), isError: true);

        service.StatusChanged += status => _post(() => OnStatusChanged(status));
    }

    /// <summary>Hay que mostrar la ventana, por ejemplo para corregir un perfil elegido en la bandeja.</summary>
    public event Action? AttentionRequired;

    // --- Pantallas ---

    public Screen Screen { get => _screen; private set => Set(ref _screen, value); }
    public Command ShowSettings => new(() =>
    {
        ClearNote();
        // Pueden haber cambiado desde fuera, por ejemplo en el Administrador de tareas.
        Raise(nameof(StartWithWindows));
        Raise(nameof(StartupHint));
        foreach (var application in Applications) application.Refresh();
        Screen = Screen.Settings;
    });
    public Command ShowAutomation => new(() =>
    {
        ClearNote();
        Automation.Refresh();
        Screen = Screen.Automation;
    });
    public Command ShowEditor => new(() => Screen = Screen.Editor);
    public Command ShowWelcome => new(() => { NewApplicationId = ""; Screen = Screen.Welcome; });

    /// <summary>La primera vez no hay a dónde volver.</summary>
    public bool CanCancelWelcome => Applications.Count > 0;

    // --- Perfiles ---

    public IReadOnlyList<PresenceProfile> Profiles => _profiles;
    /// <summary>Null hasta que se añade la primera aplicación.</summary>
    public EditorViewModel? Editor => _editor;
    public string ProfileName => _editor?.Profile.Name ?? "";
    public bool CanDeleteProfile => _profiles.Count > 1;
    public bool IsRunning => _live.Base is not null;
    /// <summary>El perfil que se está mostrando.</summary>
    public Guid? RunningId => _live.Shown?.Id;
    /// <summary>El que se activaría desde la bandeja: el que está en marcha o el último que lo estuvo.</summary>
    public Guid? LastUsedId => _live.Base?.Id ?? _profiles.Find(p => p.Id == _settings.LastPublished?.Id)?.Id ?? _editor?.Profile.Id;
    /// <summary>El que se marca en la bandeja.</summary>
    public Guid? MarkedId => IsRunning ? RunningId : LastUsedId;

    public void SelectProfile(Guid id)
    {
        if (id == _editor.Profile.Id || _profiles.Find(p => p.Id == id) is not { } profile) return;
        Flush();
        CancelRename();
        var part = _editor.Part;
        Open(profile);
        _editor.Part = part;
        ClearNote();
    }

    public void NewProfile() => AddProfile(new() { Name = UniqueName(Texts.NewProfileName), ApplicationId = _editor.Profile.ApplicationId }, rename: true);
    public void NewMusicProfile() => AddProfile(new()
    {
        Name = UniqueName(Texts.NewMusicProfileName),
        ApplicationId = _editor.Profile.ApplicationId,
        Type = ActivityType.Listening,
        StatusDisplay = StatusDisplay.Details,
        Details = TextTemplate.Token("song"),
        State = TextTemplate.Token("artist"),
        LargeImage = new() { SongCover = true, Url = TextTemplate.LinkTokens[0].Text },
        SmallImage = new() { PlayerLogo = true, Text = TextTemplate.Token("player") },
        Timestamps = new() { Mode = TimestampMode.Song },
    }, rename: false);
    public void DuplicateProfile() => AddProfile(_editor.Profile.Duplicate(UniqueName(string.Format(Texts.CopyOf, ProfileName))), rename: true);

    public void DeleteProfile()
    {
        if (!CanDeleteProfile) return;
        var id = _editor.Profile.Id;
        _saveTimer.Stop();
        _unsaved = false;
        if (!TryIo(() => _profileStore.Delete(id), Texts.ProfileDeleteFailed)) return;
        if (_live.Base?.Id == id) Stop();
        if (_settings.LastPublished?.Id == id) SaveSettings(_settings with { LastPublished = null });
        _profiles.RemoveAll(p => p.Id == id);
        Automation.RemoveProfile(id);
        CancelRename();
        Open(_profiles[0]);
        ClearNote();
    }

    public void ImportProfile(string path) => TryIo(() =>
    {
        var profile = _profileStore.Import(path);
        _profiles.Add(profile);
        AddMissingApplications();
        Flush();
        Open(profile);
        ShowNote(string.Format(Texts.Imported, profile.Name));
    }, Texts.ImportFailed);

    public void ExportProfile(string path) => TryIo(() =>
    {
        ProfileStore.Export(_editor.Profile, path);
        ShowNote(string.Format(Texts.Exported, ProfileName));
    }, Texts.ExportFailed);

    public bool IsRenaming { get => _isRenaming; private set => Set(ref _isRenaming, value); }
    public string RenameText { get => _renameText; set => Set(ref _renameText, value); }

    public void BeginRename()
    {
        RenameText = ProfileName;
        IsRenaming = true;
    }

    public void CommitRename()
    {
        if (!IsRenaming) return;
        IsRenaming = false;
        if (!string.IsNullOrWhiteSpace(RenameText)) _editor.Rename(RenameText.Trim());
        Raise(nameof(ProfileName));
    }

    public void CancelRename() => IsRenaming = false;

    // --- Estado y activación ---

    private bool IsEditingShown => _live.Shown is { } shown && shown.Id == _editor?.Profile.Id;
    private bool HasUnpublishedChanges => IsEditingShown && !_live.Shown!.HasSamePresenceAs(_editor.Profile);
    /// <summary>El nombre actual, que puede haber cambiado desde que se publicó.</summary>
    private string ShownName => _profiles.Find(p => p.Id == RunningId)?.Name ?? "";

    /// <summary>Aviso puntual, como un error al guardar.</summary>
    public string? Note => _note;

    public string StatusText => _note ?? _status.State switch
    {
        _ when !IsRunning => Texts.NotActive,
        _ when _live.Shown is null => _live.Rule is null ? Texts.WaitingForRule : Texts.PausedByRule,
        PresenceState.WaitingForDiscord => Texts.DiscordNotRunning,
        PresenceState.Rejected => string.Format(Texts.RejectedReason, _status.Error),
        PresenceState.Stopped or PresenceState.Connecting => Texts.ConnectingToDiscord,
        _ when !IsEditingShown => string.Format(_live.Rule is null ? Texts.ActiveOther : Texts.ActiveOtherByRule, ShownName),
        _ when HasUnpublishedChanges => Texts.ActiveUnpublished,
        PresenceState.Connected => Texts.ActiveSending,
        _ => _live.Rule is null ? Texts.ActiveInDiscord : Texts.ActiveInDiscordByRule,
    };

    public StatusTone Tone
    {
        get
        {
            if (_note is not null && _noteIsError || _live.Shown is not null && _status.State == PresenceState.Rejected) return StatusTone.Error;
            return IsLive ? StatusTone.Active : StatusTone.Idle;
        }
    }

    /// <summary>Texto de la bandeja, que no depende de lo que se esté editando.</summary>
    public string TrayStatus => _status.State switch
    {
        _ when !IsRunning => Texts.NotActive,
        _ when _live.Shown is null => Texts.Waiting,
        PresenceState.Published or PresenceState.Connected => Texts.ActiveInDiscord,
        PresenceState.Rejected => Texts.Rejected,
        PresenceState.WaitingForDiscord => Texts.WaitingForDiscord,
        _ => Texts.Connecting,
    };

    public bool IsLive => _live.Shown is not null && _status.State is (PresenceState.Published or PresenceState.Connected);
    public string StopLabel => IsLive || _live.Shown is null || _status.State == PresenceState.Rejected ? Texts.Stop : Texts.Cancel;
    public bool CanPublish => IsEditingShown ? HasUnpublishedChanges : !(IsRunning && _live.Shown is null && _live.IsWaitedFor(_editor.Profile.Id));
    public string PublishLabel
    {
        get
        {
            if (!IsRunning) return Texts.Activate;
            return IsEditingShown ? Texts.PublishChanges : Texts.ActivateThis;
        }
    }
    public Command Publish => new(() => PublishCurrent());
    public Command StopCommand => new(Stop);

    /// <param name="byHand">El usuario ha elegido este perfil, así que se muestra aunque una regla pida otro.</param>
    public bool PublishCurrent(bool byHand = true)
    {
        ClearNote();
        var firstError = _editor.Issues.FirstOrDefault(i => i.Severity == IssueSeverity.Error);
        if (firstError is not null || _editor.HasTimeFormatError)
        {
            Screen = Screen.Editor;
            _editor.Part = firstError is null ? CardPart.Time : EditorViewModel.PartOf(firstError.Field);
            ShowNote(Texts.FixMarkedField, isError: true);
            return false;
        }
        Start(_editor.Profile, byHand);
        return true;
    }

    public void Stop()
    {
        _connectedAt = null;
        _live.Stop();
        ClearNote();
        RaiseStatus();
    }

    /// <summary>Interruptor de la bandeja.</summary>
    public void Toggle()
    {
        if (IsRunning) Stop();
        else if (LastUsedId is { } id) ActivateProfile(id, byHand: false);
        else AttentionRequired?.Invoke();
    }

    /// <summary>Activa un perfil guardado desde la bandeja.</summary>
    public void ActivateProfile(Guid id, bool byHand = true)
    {
        SelectProfile(id);
        if (!PublishCurrent(byHand)) AttentionRequired?.Invoke();
    }

    /// <summary>Pasa al siguiente perfil que se pueda publicar.</summary>
    public void ActivateNext()
    {
        var current = _profiles.FindIndex(p => p.Id == MarkedId);
        var next = Enumerable.Range(1, _profiles.Count).Select(step => _profiles[(current + step) % _profiles.Count])
            .FirstOrDefault(p => FindPublishable(p.Id) is not null);
        if (next is not null) ActivateProfile(next.Id);
    }

    internal PresenceProfile? FindPublishable(Guid id) =>
        _profiles.Find(p => p.Id == id) is { } profile && ProfileValidator.Validate(profile).All(i => i.Severity != IssueSeverity.Error) ? profile : null;

    /// <summary>Recupera la última presencia publicada, sin incluir cambios a medias.</summary>
    public void ResumeLast()
    {
        if (!_settings.ConnectOnLaunch || _settings.LastPublished is not { } last || _profiles.All(p => p.Id != last.Id)) return;
        if (ProfileValidator.Validate(last).Any(i => i.Severity == IssueSeverity.Error)) return;
        Start(last, byHand: false);
    }

    /// <summary>Se llama cada segundo. Con la ventana oculta solo se lee del equipo lo que la presencia necesite.</summary>
    public void Tick(bool visible = true)
    {
        _visible = visible;
        if (visible || _live.CanChange) Refresh();
        if (CheckForUpdates && _updates is { IsDue: true }) _ = FindUpdateAsync(_updates);
    }

    /// <summary>Lo último que se ha leído del equipo.</summary>
    public LiveData Data => _data;

    // Con la ventana a la vista también se leen los datos que se ofrecen para insertar.
    // La carátula se busca por Internet, así que solo se pide si el perfil que se edita la usa.
    private LiveData Read(LiveNeeds needs) =>
        _source.Read(_visible ? needs | LiveNeeds.App | LiveNeeds.Song | LiveNeeds.Usage | LivePresence.NeedsOf(_editor?.Profile) : needs);

    private void Refresh()
    {
        var before = (_live.Shown, _live.Rule);
        _data = Read(_live.Needs);
        _live.Update(_data);
        _editor?.Tick(_data, IsEditingShown ? _live.ShownAt : null, _connectedAt, isPublished: IsEditingShown && !HasUnpublishedChanges);
        if (before != (_live.Shown, _live.Rule)) RaiseStatus();
    }

    // --- Ajustes ---

    public ObservableCollection<ApplicationViewModel> Applications { get; }
    public AutomationViewModel Automation { get; }
    internal AppSettings Settings => _settings;

    public IReadOnlyList<ProgramRef> HiddenPrograms => _settings.HiddenPrograms;

    public void HideProgram(ProgramRef program)
    {
        if (HiddenPrograms.Any(p => p.Process.Equals(program.Process, StringComparison.OrdinalIgnoreCase))) return;
        SetHidden([.. HiddenPrograms, program]);
    }

    public Command ShowProgram => new(program => SetHidden([.. HiddenPrograms.Where(p => p != (ProgramRef)program!)]));

    private void SetHidden(IReadOnlyList<ProgramRef> programs)
    {
        UpdateSettings(s => s with { HiddenPrograms = programs });
        _source.Hidden = [.. programs.Select(p => p.Process)];
        Raise(nameof(HiddenPrograms));
    }

    public IReadOnlyList<Choice<string>> WebPlayers => [new("", Texts.Nothing), .. MusicPlayer.All.Select(p => new Choice<string>(p.Name, p.Name))];

    public string WebPlayer
    {
        get => _settings.WebPlayer;
        set
        {
            _source.WebPlayer = MusicPlayer.Find(value);
            UpdateSettings(s => s with { WebPlayer = value });
            Raise();
        }
    }

    public IReadOnlyList<Choice<VideoFilter>> VideoFilters =>
        [new(VideoFilter.All, Texts.VideosAll), new(VideoFilter.Songs, Texts.VideosSongs), new(VideoFilter.None, Texts.VideosNone)];

    public VideoFilter Videos
    {
        get => _settings.Videos;
        set
        {
            _source.Videos = value;
            UpdateSettings(s => s with { Videos = value });
            Raise();
        }
    }

    // --- Versiones nuevas ---

    /// <summary>La versión más reciente, si hay que avisar de ella.</summary>
    public string? NewVersion => CheckForUpdates ? _newVersion : null;
    public string NewVersionHint => string.Format(Texts.NewVersionHint, NewVersion);
    public string UpdatesHint => string.Format(Texts.CheckForUpdatesHint, _updates?.Installed);

    public bool CheckForUpdates
    {
        get => _settings.CheckForUpdates;
        set
        {
            SaveSettings(_settings with { CheckForUpdates = value });
            Raise();
            Raise(nameof(NewVersion));
        }
    }

    private async Task FindUpdateAsync(UpdateChecker updates)
    {
        // Sin conexión no se sabe nada nuevo, así que se conserva el aviso que hubiera.
        if (await updates.FindNewerAsync() is not { } version) return;
        _post(() =>
        {
            _newVersion = version;
            Raise(nameof(NewVersion));
            Raise(nameof(NewVersionHint));
        });
    }

    // Cada idioma se escribe en el suyo para que se encuentre aunque no se entienda el resto.
    public IReadOnlyList<Choice<string>> Languages => [new("", Texts.LanguageSystem), new("en", "English"), new("es", "Español")];

    /// <summary>Hay que volver a crear la ventana, que ya tiene puestos los textos del idioma anterior.</summary>
    public event Action? LanguageChanged;

    public string Language
    {
        get => _settings.Language;
        set
        {
            if (value == _settings.Language) return;
            Core.Language.Apply(value);
            UpdateSettings(s => s with { Language = value });
            ClearNote();
            _editor?.Revalidate();
            Automation.Refresh();
            RaiseAll();
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>Los atajos han cambiado y hay que volver a registrarlos en Windows.</summary>
    public event Action? ShortcutsChanged;

    public string ToggleShortcut { get => _settings.ToggleShortcut; set => SetShortcuts(_settings with { ToggleShortcut = value }); }
    public string NextShortcut { get => _settings.NextShortcut; set => SetShortcuts(_settings with { NextShortcut = value }); }
    public string? ToggleShortcutError { get; private set; }
    public string? NextShortcutError { get; private set; }

    /// <summary>Resultado de registrar los atajos: Windows rechaza los que ya usa otro programa.</summary>
    public void ReportShortcuts(bool toggleWorks, bool nextWorks)
    {
        var nextError = NextShortcut == ToggleShortcut ? Texts.ShortcutDuplicate : Texts.ShortcutTaken;
        ToggleShortcutError = toggleWorks ? null : Texts.ShortcutTaken;
        NextShortcutError = nextWorks ? null : nextError;
        Raise(nameof(ToggleShortcutError));
        Raise(nameof(NextShortcutError));
    }

    private void SetShortcuts(AppSettings settings)
    {
        SaveSettings(settings);
        Raise(nameof(ToggleShortcut));
        Raise(nameof(NextShortcut));
        ShortcutsChanged?.Invoke();
    }

    internal void UpdateSettings(Func<AppSettings, AppSettings> change)
    {
        SaveSettings(change(_settings));
        Refresh();
        RaiseStatus();
    }

    public bool StartWithWindows
    {
        get => _startup.GetState() == StartupState.Enabled;
        set
        {
            TryIo(() => { if (value) _startup.Enable(); else _startup.Disable(); }, Texts.StartupFailed);
            Raise();
            Raise(nameof(StartupHint));
        }
    }

    public string? StartupHint => _startup.GetState() == StartupState.BlockedByUser
        ? Texts.StartupBlocked : null;

    public bool ConnectOnLaunch { get => _settings.ConnectOnLaunch; set { SaveSettings(_settings with { ConnectOnLaunch = value }); Raise(); } }
    public bool CloseToTray { get => _settings.CloseToTray; set { SaveSettings(_settings with { CloseToTray = value }); Raise(); } }

    public IReadOnlyList<PipeOption> Pipes => [new(Texts.Automatic, null), new(Texts.FirstPipe, 0), new(Texts.SecondPipe, 1), new(Texts.ThirdPipe, 2)];

    public PipeOption Pipe
    {
        get => Pipes.FirstOrDefault(p => p.Number == _settings.PipeNumber) ?? Pipes[0];
        set
        {
            if (value is null || value.Number == _settings.PipeNumber) return;
            UpdateSettings(s => s with { PipeNumber = value.Number });
            Raise();
        }
    }

    public string NewApplicationId
    {
        get => _newApplicationId;
        set { if (Set(ref _newApplicationId, value)) NewApplicationError = null; }
    }

    public string? NewApplicationError { get => _newApplicationError; private set => Set(ref _newApplicationError, value); }

    public Command AddApplication => new(() =>
    {
        var id = NewApplicationId.Trim();
        if (!ProfileValidator.IsApplicationId(id))
        {
            NewApplicationError = Texts.ApplicationIdLength;
            return;
        }
        if (Applications.Any(a => a.Id == id))
        {
            NewApplicationError = Texts.ApplicationExists;
            return;
        }

        var isFirst = Applications.Count == 0;
        var application = new ApplicationViewModel(this, new(isFirst ? Texts.MyApplication : string.Format(Texts.ApplicationNumber, Applications.Count + 1), id));
        Applications.Add(application);
        _ = FillNameAsync(application);
        SaveApplications();
        Raise(nameof(CanCancelWelcome));
        if (_profiles.Count == 0) AddProfile(new() { Name = Texts.MyProfile, ApplicationId = id }, rename: false);
        if (isFirst) Screen = Screen.Editor; else ShowSettings.Execute(null);
    });

    public Command CancelWelcome => new(() => ShowSettings.Execute(null));

    internal void SaveApplications()
    {
        SaveSettings(_settings with { Applications = [.. Applications.Select(a => a.Value)] });
        _editor?.Refresh();
    }

    internal void RemoveApplication(ApplicationViewModel application)
    {
        if (!application.CanRemove) return;
        Applications.Remove(application);
        SaveApplications();
        Raise(nameof(CanCancelWelcome));
    }

    // --- Guardado ---

    /// <summary>Guarda ya los cambios pendientes del perfil abierto.</summary>
    public void Flush()
    {
        _saveTimer.Stop();
        if (!_unsaved) return;
        // Si falla, sigue pendiente y se reintenta con el próximo cambio o al cerrar.
        _unsaved = !TryIo(() => _profileStore.Save(_editor.Profile), Texts.ProfileSaveFailed);
    }

    private void Open(PresenceProfile profile)
    {
        _editor = new(profile, id => Applications.FirstOrDefault(a => a.Id == id.Trim())?.Name);
        _editor.Changed += OnEdited;
        Refresh();
        RaiseAll();
    }

    private void OnEdited()
    {
        var index = _profiles.FindIndex(p => p.Id == _editor.Profile.Id);
        _profiles[index] = _editor.Profile;
        _unsaved = true;
        _saveTimer.Stop();
        _saveTimer.Start();
        ClearNote();
        Refresh();
        RaiseStatus();
    }

    private void AddProfile(PresenceProfile profile, bool rename)
    {
        if (_editor is not null) Flush();
        _profiles.Add(profile);
        Open(profile);
        ClearNote();
        _unsaved = true;
        Flush();
        if (rename) BeginRename();
    }

    private string UniqueName(string name)
    {
        var candidate = name;
        var number = 1;
        while (_profiles.Any(p => p.Name.Equals(candidate, StringComparison.CurrentCultureIgnoreCase))) candidate = $"{name} {++number}";
        return candidate;
    }

    /// <summary>Los perfiles importados pueden usar una aplicación que aún no está guardada.</summary>
    private void AddMissingApplications()
    {
        var missing = _profiles.Select(p => p.ApplicationId.Trim()).Where(ProfileValidator.IsApplicationId)
            .Distinct().Where(id => Applications.All(a => a.Id != id)).ToList();
        if (missing.Count == 0) return;
        foreach (var id in missing)
        {
            var application = new ApplicationViewModel(this, new(string.Format(Texts.ApplicationNumber, Applications.Count + 1), id));
            Applications.Add(application);
            _ = FillNameAsync(application);
        }
        SaveApplications();
    }

    private async Task FillNameAsync(ApplicationViewModel application)
    {
        var provisional = application.Name;
        // Si no hay conexión o el usuario ya le ha puesto nombre, se queda como está.
        if (await _findName(application.Id) is { Length: > 0 } name)
            _post(() => { if (application.Name == provisional) application.Name = name; });
    }

    private void Start(PresenceProfile profile, bool byHand)
    {
        _data = Read(ProfileRenderer.GetNeeds(profile) | _live.Needs | _live.RuleNeeds);
        _live.Publish(profile, byHand, _data);
        SaveSettings(_settings with { LastPublished = _live.Base });
        Refresh();
        RaiseStatus();
    }

    private void OnStatusChanged(PresenceStatus status)
    {
        if (status.State is PresenceState.Published or PresenceState.Connected) _connectedAt ??= DateTimeOffset.Now;
        else if (status.State != PresenceState.Rejected) _connectedAt = null;
        _status = status;
        Refresh();
        RaiseStatus();
    }

    private void SaveSettings(AppSettings settings)
    {
        _settings = settings;
        _live.Configure(settings, FindPublishable);
        TryIo(() => _settingsStore.Save(settings), Texts.SettingsSaveFailed);
    }

    private bool TryIo(Action action, string failure)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or System.Security.SecurityException)
        {
            ShowNote($"{failure}: {e.Message}", isError: true);
            return false;
        }
    }

    private void ShowNote(string text, bool isError = false)
    {
        (_note, _noteIsError) = (text, isError);
        RaiseStatus();
    }

    private void ClearNote()
    {
        if (_note is null) return;
        _note = null;
        RaiseStatus();
    }

    private void RaiseStatus()
    {
        foreach (var name in new[] { nameof(StatusText), nameof(Note), nameof(Tone), nameof(TrayStatus), nameof(IsRunning), nameof(IsLive),
            nameof(StopLabel), nameof(CanPublish), nameof(PublishLabel), nameof(CanDeleteProfile), nameof(ProfileName), nameof(MarkedId) })
            Raise(name);
        Automation?.RefreshStatus();
    }
}
