using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using RPClient.App.Controls;
using RPClient.App.ViewModels;
using RPClient.Core.Live;
using RPClient.Core.Storage;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.App;

public partial class App : Application
{
    private SingleInstance? _instance;
    private PresenceService? _service;
    private MainViewModel? _model;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private Shortcuts? _shortcuts;
    private DispatcherTimer? _clock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new();
        if (!_instance.IsFirst)
        {
            _instance.NotifyFirst();
            Shutdown();
            return;
        }

        Palette.Apply(Resources, Palette.IsSystemDark);
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var portal = new PortalClient(http);
        CardImage.Loader = new(http, portal);
        _service = new();
        try
        {
            _model = new(AppPaths.Default, _service, new SongCatalog(new SystemMonitor(), http), new(Environment.ProcessPath!), action => Dispatcher.BeginInvoke(action), id => portal.GetNameAsync(id));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"No se han podido abrir tus datos en {AppPaths.Default.Root}.\n\n{error.Message}", "RPClient", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        _window = new(_model);
        _window.ExitRequested += Shutdown;
        _tray = new(_model, _window.ShowAndActivate, Shutdown);
        _model.AttentionRequired += _window.ShowAndActivate;
        _instance.ActivationRequested += () => Dispatcher.BeginInvoke(_window.ShowAndActivate);

        _shortcuts = new(_model);
        Field.ReadLive = () => _model.Data;

        if (!e.Args.Contains(StartupRegistration.MinimizedArgument)) _window.Show();
        _model.ResumeLast();
        // También cuenta con la ventana oculta: las reglas y los datos en vivo siguen funcionando.
        _clock = new() { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => _model.Tick(_window.IsVisible);
        _clock.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _clock?.Stop();
        _shortcuts?.Dispose();
        _tray?.Dispose();
        _model?.Flush();
        // Al desconectarse, Discord retira la presencia.
        if (_service is { } service) Task.Run(async () => await service.DisposeAsync()).Wait(TimeSpan.FromSeconds(3));
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Palette.Apply(Resources, Palette.IsSystemDark));
}
