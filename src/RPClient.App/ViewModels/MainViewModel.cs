using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Threading;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Core.Validation;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.App.ViewModels;

public enum Screen { Editor, Settings, Welcome }

public enum StatusTone { Idle, Active, Error }

public sealed record PipeOption(string Name, int? Number);

public sealed class ApplicationViewModel(MainViewModel main, SavedApplication application) : Observable
{
    private string _name = application.Name;

    public string Id { get; } = application.ApplicationId;
    public string Name { get => _name; set { if (Set(ref _name, value)) main.SaveApplications(); } }
    public string RemoveLabel => $"Quitar {Name}";
    public bool CanRemove => !main.Profiles.Any(p => p.ApplicationId.Trim() == Id);
    public string? InUse => CanRemove ? null : "La usa alguno de tus perfiles.";
    public Command Remove => new(() => main.RemoveApplication(this));
    public SavedApplication Value => new(Name, Id);
    public void Refresh() => RaiseAll();
}

/// <summary>Estado completo de la aplicación. La ventana y la bandeja solo lo muestran.</summary>
public sealed class MainViewModel : Observable
{
    private readonly ProfileStore _profileStore;
    private readonly SettingsStore _settingsStore;
    private readonly PresenceService _service;
    private readonly StartupRegistration _startup;
    private readonly Action<Action> _post;
    private readonly Func<string, Task<string?>> _findName;
    private readonly DispatcherTimer _saveTimer;
    private readonly List<PresenceProfile> _profiles;
    private AppSettings _settings;
    private EditorViewModel _editor = null!;
    private PresenceStatus _status = new(PresenceState.Stopped);
    private PresenceProfile? _published;
    private DateTimeOffset? _appliedAt;
    private DateTimeOffset? _connectedAt;
    private Screen _screen;
    private string? _note;
    private bool _noteIsError;
    private bool _isRenaming;
    private string _renameText = "";
    private string _newApplicationId = "";
    private string? _newApplicationError;
    private bool _unsaved;

    /// <param name="post">Ejecuta una acción en el hilo de la interfaz.</param>
    /// <param name="findName">Busca en Discord el nombre de una aplicación. Null si no lo encuentra.</param>
    public MainViewModel(AppPaths paths, PresenceService service, StartupRegistration startup, Action<Action> post, Func<string, Task<string?>> findName)
    {
        _profileStore = new(paths.Profiles);
        _settingsStore = new(paths.Settings);
        _service = service;
        _startup = startup;
        _post = post;
        _findName = findName;
        _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => Flush();

        var settings = _settingsStore.Load();
        _settings = settings.Settings;
        var loaded = _profileStore.LoadAll();
        _profiles = [.. loaded.Profiles];
        Applications = [.. _settings.Applications.Select(a => new ApplicationViewModel(this, a))];
        AddMissingApplications();

        if (_profiles.Count > 0)
            Open(_profiles.Find(p => p.Id == _settings.LastPublished?.Id) ?? _profiles[0]);
        else if (Applications.Count > 0)
            AddProfile(new() { Name = "Mi perfil", ApplicationId = Applications[0].Id }, rename: false);
        _screen = Applications.Count == 0 ? Screen.Welcome : Screen.Editor;

        if (settings.BackupPath is not null)
            ShowNote($"Los ajustes estaban dañados y se han restablecido. Hay una copia en {settings.BackupPath}", isError: true);
        else if (loaded.Problems.Count > 0)
            ShowNote($"No se han podido abrir {loaded.Problems.Count} perfiles de {paths.Profiles}", isError: true);

        _service.StatusChanged += status => _post(() => OnStatusChanged(status));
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
    public bool IsRunning => _published is not null;
    /// <summary>El perfil que está en marcha.</summary>
    public Guid? RunningId => _published?.Id;
    /// <summary>El que se activaría desde la bandeja: el que está en marcha o el último que lo estuvo.</summary>
    public Guid? LastUsedId => _published?.Id ?? _profiles.Find(p => p.Id == _settings.LastPublished?.Id)?.Id ?? _editor?.Profile.Id;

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

    public void NewProfile() => AddProfile(new() { Name = UniqueName("Perfil nuevo"), ApplicationId = _editor.Profile.ApplicationId }, rename: true);
    public void DuplicateProfile() => AddProfile(_editor.Profile.Duplicate(UniqueName($"{ProfileName} (copia)")), rename: true);

    public void DeleteProfile()
    {
        if (!CanDeleteProfile) return;
        var id = _editor.Profile.Id;
        _saveTimer.Stop();
        _unsaved = false;
        if (!TryIo(() => _profileStore.Delete(id), "No se ha podido eliminar el perfil")) return;
        if (RunningId == id) Stop();
        if (_settings.LastPublished?.Id == id) SaveSettings(_settings with { LastPublished = null });
        _profiles.RemoveAll(p => p.Id == id);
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
        ShowNote($"Se ha importado «{profile.Name}».");
    }, "No se ha podido importar el perfil");

    public void ExportProfile(string path) => TryIo(() =>
    {
        _profileStore.Export(_editor.Profile, path);
        ShowNote($"Se ha exportado «{ProfileName}».");
    }, "No se ha podido exportar el perfil");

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

    private bool IsEditingPublished => _published?.Id == _editor?.Profile.Id;
    private bool HasUnpublishedChanges => _published is not null && IsEditingPublished && !_published.HasSamePresenceAs(_editor.Profile);

    /// <summary>Aviso puntual, como un error al guardar.</summary>
    public string? Note => _note;

    public string StatusText => _note ?? _status.State switch
    {
        _ when _published is null => "Sin activar",
        PresenceState.WaitingForDiscord => "Discord está cerrado. El perfil se activará cuando lo abras.",
        PresenceState.Rejected => $"Discord ha rechazado el perfil: {_status.Error}",
        PresenceState.Stopped or PresenceState.Connecting => "Conectando con Discord…",
        _ when !IsEditingPublished => $"Activo: {_published!.Name}",
        _ when HasUnpublishedChanges => "Activo, con cambios sin publicar",
        PresenceState.Connected => "Activo, enviando cambios…",
        _ => "Activo en Discord",
    };

    public StatusTone Tone => _note is not null && _noteIsError || _published is not null && _status.State == PresenceState.Rejected ? StatusTone.Error
        : IsLive ? StatusTone.Active : StatusTone.Idle;

    /// <summary>Texto de la bandeja, que no depende de lo que se esté editando.</summary>
    public string TrayStatus => _published is null ? "Sin activar" : _status.State switch
    {
        PresenceState.Published or PresenceState.Connected => "Activo en Discord",
        PresenceState.Rejected => "Discord ha rechazado el perfil",
        PresenceState.WaitingForDiscord => "Esperando a Discord",
        _ => "Conectando…",
    };

    public bool IsLive => _published is not null && _status.State is (PresenceState.Published or PresenceState.Connected);
    public string StopLabel => IsLive || _status.State == PresenceState.Rejected ? "Detener" : "Cancelar";
    public bool CanPublish => _published is null || !IsEditingPublished || HasUnpublishedChanges;
    public string PublishLabel => _published is null ? "Activar" : IsEditingPublished ? "Publicar cambios" : "Activar este";
    public Command Publish => new(() => PublishCurrent());
    public Command StopCommand => new(Stop);

    public bool PublishCurrent()
    {
        ClearNote();
        var firstError = _editor.Issues.FirstOrDefault(i => i.Severity == IssueSeverity.Error);
        if (firstError is not null || _editor.HasTimeFormatError)
        {
            Screen = Screen.Editor;
            _editor.Part = firstError is null ? CardPart.Time : EditorViewModel.PartOf(firstError.Field);
            ShowNote("Corrige el campo marcado y vuelve a intentarlo.", isError: true);
            return false;
        }
        Start(_editor.Profile);
        return true;
    }

    public void Stop()
    {
        _published = null;
        _appliedAt = _connectedAt = null;
        _service.Stop();
        ClearNote();
        RaiseStatus();
    }

    /// <summary>Interruptor de la bandeja.</summary>
    public void Toggle()
    {
        if (IsRunning) Stop();
        else if (LastUsedId is { } id) ActivateProfile(id);
        else AttentionRequired?.Invoke();
    }

    /// <summary>Activa un perfil guardado desde la bandeja.</summary>
    public void ActivateProfile(Guid id)
    {
        SelectProfile(id);
        if (!PublishCurrent()) AttentionRequired?.Invoke();
    }

    /// <summary>Recupera la última presencia publicada, sin incluir cambios a medias.</summary>
    public void ResumeLast()
    {
        if (!_settings.ConnectOnLaunch || _settings.LastPublished is not { } last || _profiles.All(p => p.Id != last.Id)) return;
        if (ProfileValidator.Validate(last).Any(i => i.Severity == IssueSeverity.Error)) return;
        Start(last);
    }

    public void Tick() => _editor?.Tick(DateTimeOffset.Now, IsEditingPublished ? _appliedAt : null, _connectedAt);

    // --- Ajustes ---

    public ObservableCollection<ApplicationViewModel> Applications { get; }

    public bool StartWithWindows
    {
        get => _startup.GetState() == StartupState.Enabled;
        set
        {
            TryIo(() => { if (value) _startup.Enable(); else _startup.Disable(); }, "No se ha podido cambiar el inicio con Windows");
            Raise();
            Raise(nameof(StartupHint));
        }
    }

    public string? StartupHint => _startup.GetState() == StartupState.BlockedByUser
        ? "Está desactivado en el Administrador de tareas, en Aplicaciones de arranque. Actívalo allí." : null;

    public bool ConnectOnLaunch { get => _settings.ConnectOnLaunch; set { SaveSettings(_settings with { ConnectOnLaunch = value }); Raise(); } }
    public bool CloseToTray { get => _settings.CloseToTray; set { SaveSettings(_settings with { CloseToTray = value }); Raise(); } }

    public IReadOnlyList<PipeOption> Pipes { get; } = [new("Automático", null), new("El primero", 0), new("El segundo", 1), new("El tercero", 2)];

    public PipeOption Pipe
    {
        get => Pipes.FirstOrDefault(p => p.Number == _settings.PipeNumber) ?? Pipes[0];
        set
        {
            if (value is null || value.Number == _settings.PipeNumber) return;
            SaveSettings(_settings with { PipeNumber = value.Number });
            Raise();
            if (_published is not null) _service.Apply(_published, value.Number);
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
            NewApplicationError = "El Application ID tiene entre 17 y 20 cifras.";
            return;
        }
        if (Applications.Any(a => a.Id == id))
        {
            NewApplicationError = "Ya has añadido esta aplicación.";
            return;
        }

        var isFirst = Applications.Count == 0;
        var application = new ApplicationViewModel(this, new(isFirst ? "Mi aplicación" : $"Aplicación {Applications.Count + 1}", id));
        Applications.Add(application);
        _ = FillNameAsync(application);
        SaveApplications();
        Raise(nameof(CanCancelWelcome));
        if (_profiles.Count == 0) AddProfile(new() { Name = "Mi perfil", ApplicationId = id }, rename: false);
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
        _unsaved = !TryIo(() => _profileStore.Save(_editor.Profile), "No se ha podido guardar el perfil");
    }

    private void Open(PresenceProfile profile)
    {
        _editor = new(profile, id => Applications.FirstOrDefault(a => a.Id == id.Trim())?.Name);
        _editor.Changed += OnEdited;
        Tick();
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
        Tick();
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
        for (var i = 2; _profiles.Any(p => p.Name.Equals(candidate, StringComparison.CurrentCultureIgnoreCase)); i++) candidate = $"{name} {i}";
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
            var application = new ApplicationViewModel(this, new($"Aplicación {Applications.Count + 1}", id));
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

    private void Start(PresenceProfile profile)
    {
        if (_published?.Id != profile.Id) _appliedAt = DateTimeOffset.Now;
        _published = profile;
        _service.Apply(profile, _settings.PipeNumber);
        SaveSettings(_settings with { LastPublished = profile });
        Tick();
        RaiseStatus();
    }

    private void OnStatusChanged(PresenceStatus status)
    {
        if (status.State is PresenceState.Published or PresenceState.Connected) _connectedAt ??= DateTimeOffset.Now;
        else if (status.State != PresenceState.Rejected) _connectedAt = null;
        _status = status;
        Tick();
        RaiseStatus();
    }

    private void SaveSettings(AppSettings settings)
    {
        _settings = settings;
        TryIo(() => _settingsStore.Save(settings), "No se han podido guardar los ajustes");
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
            nameof(StopLabel), nameof(CanPublish), nameof(PublishLabel), nameof(CanDeleteProfile), nameof(ProfileName) })
            Raise(name);
    }
}
