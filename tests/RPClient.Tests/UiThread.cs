using System.Windows;
using System.Windows.Threading;
using RPClient.App;

namespace RPClient.Tests;

/// <summary>Un hilo como el de la aplicación, con sus estilos. WPF solo admite uno por proceso.</summary>
public sealed class UiThread : IDisposable
{
    private readonly Thread _thread;
    private Dispatcher _dispatcher = null!;

    public UiThread()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/RPClient;component/Styles.xaml") });
            Palette.Apply(app.Resources, dark: false);
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    /// <summary>Los fallos llegan a la prueba que lo llama.</summary>
    public void Run(Action action) => _dispatcher.Invoke(action);

    /// <summary>Deja que la interfaz trabaje hasta que se cumpla la condición.</summary>
    public static void WaitFor(Func<bool> condition, int seconds = 10)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException();
            Pump();
            Thread.Sleep(5);
        }
    }

    /// <summary>Atiende todo lo que esté pendiente, incluido el dibujo.</summary>
    public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    public void Dispose()
    {
        _dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
    }
}
