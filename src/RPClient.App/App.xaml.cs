using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using RPClient.Core;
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
    private Rect? _bounds;
    private bool _wasMaximized;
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
            _model = new(AppPaths.Default, _service, new SongCatalog(new SystemMonitor(), http), new(Environment.ProcessPath!), action => Dispatcher.BeginInvoke(action), id => portal.GetNameAsync(id),
                new(http, typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(string.Format(Texts.DataNotOpened, AppPaths.Default.Root) + $"\n\n{error.Message}", "RPClient", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        // La ventana no tiene efectos que necesiten la tarjeta gráfica, y su controlador ocupa más memoria que ella.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        _tray = new(_model, ShowWindow, Shutdown);
        _model.AttentionRequired += ShowWindow;
        _model.LanguageChanged += () => Dispatcher.BeginInvoke(() =>
        {
            _window?.CloseForReplacement();
            ShowWindow();
        });
        _instance.ActivationRequested += () => Dispatcher.BeginInvoke(ShowWindow);

        _shortcuts = new(_model);
        Field.ReadLive = () => _model.Data;

        if (!e.Args.Contains(StartupRegistration.MinimizedArgument)) ShowWindow();
        else ReleaseMemory();
        _model.ResumeLast();
        // También cuenta con la ventana oculta: las reglas y los datos en vivo siguen funcionando.
        _clock = new() { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => _model.Tick(_window?.IsVisible == true);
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

    /// <summary>La ventana solo existe mientras se ve: en la bandeja no hace falta y ocupa memoria.</summary>
    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new(_model!);
            if (_bounds is { } bounds)
                (_window.WindowStartupLocation, _window.Left, _window.Top, _window.Width, _window.Height) = (WindowStartupLocation.Manual, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            if (_wasMaximized) _window.WindowState = WindowState.Maximized;
            _window.ExitRequested += Shutdown;
            // Una vez cerrada ya no se sabe dónde estaba.
            _window.Closing += (_, _) => (_bounds, _wasMaximized) = (_window.RestoreBounds, _window.WindowState == WindowState.Maximized);
            _window.Closed += (_, _) =>
            {
                _window = null;
                ReleaseMemory();
            };
        }
        MainWindow = _window;
        _window.ShowAndActivate();
    }

    /// <summary>Devuelve a Windows lo que se usó para abrir la aplicación o la ventana, cuando ya no se usa.</summary>
    private void ReleaseMemory() => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
    {
        if (_window is not null) return;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        SetProcessWorkingSetSize(GetCurrentProcess(), -1, -1);
    });

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint minimum, nint maximum);

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Palette.Apply(Resources, Palette.IsSystemDark));
}
