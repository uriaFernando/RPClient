using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App;

/// <summary>Atajos que funcionan desde cualquier programa.</summary>
public sealed class Shortcuts : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const int ToggleId = 1, NextId = 2;
    private const uint NoRepeat = 0x4000;

    private readonly MainViewModel _model;
    // Una ventana que solo recibe mensajes: los atajos no dependen de que la principal exista o se vea.
    private readonly HwndSource _window = new(new HwndSourceParameters("RPClient.Shortcuts") { ParentWindow = -3, WindowStyle = 0 });

    public Shortcuts(MainViewModel model)
    {
        _model = model;
        _window.AddHook(OnMessage);
        model.ShortcutsChanged += Register;
        Register();
    }

    public void Dispose()
    {
        _model.ShortcutsChanged -= Register;
        Unregister();
        _window.Dispose();
    }

    private void Register()
    {
        Unregister();
        _model.ReportShortcuts(Register(ToggleId, _model.ToggleShortcut), Register(NextId, _model.NextShortcut));
    }

    private bool Register(int id, string text) => Shortcut.Parse(text) is not { } shortcut
        || RegisterHotKey(_window.Handle, id, (uint)shortcut.Modifiers | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(shortcut.Key)) != 0;

    private void Unregister()
    {
        _ = UnregisterHotKey(_window.Handle, ToggleId);
        _ = UnregisterHotKey(_window.Handle, NextId);
    }

    private nint OnMessage(nint window, int message, nint id, nint keys, ref bool handled)
    {
        if (message != HotkeyMessage) return 0;
        handled = true;
        if (id == ToggleId) _model.Toggle();
        else if (id == NextId) _model.ActivateNext();
        return 0;
    }

    [DllImport("user32.dll")]
    private static extern int RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern int UnregisterHotKey(nint window, int id);
}
