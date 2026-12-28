using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Shapes;
using RPClient.Core;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App;

/// <summary>Icono de la bandeja y su menú.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly MainViewModel _model;
    private readonly Action _open;
    private readonly Action _exit;
    private readonly IntPtr _active = NotifyIcon.LoadIcon("app");
    private readonly IntPtr _idle = NotifyIcon.LoadIcon("off");
    private readonly NotifyIcon _icon = new();

    public TrayIcon(MainViewModel model, Action open, Action exit)
    {
        (_model, _open, _exit) = (model, open, exit);
        _icon.LeftClick += _open;
        _icon.RightClick += ShowMenu;
        _model.PropertyChanged += OnModelChanged;
        Update();
    }

    public ContextMenu CreateMenu()
    {
        var menu = Menus.Create(260);
        menu.DataContext = _model;
        menu.Items.Add(CreateSwitch());
        menu.Items.Add(new Separator());
        foreach (var profile in _model.Profiles)
            menu.Items.Add(Menus.Item(profile.Name, profile.Id == _model.MarkedId ? Glyphs.Check : null, () => _model.ActivateProfile(profile.Id)));
        if (_model.Profiles.Count > 0) menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item(Texts.OpenRPClient, null, _open));
        menu.Items.Add(Menus.Item(Texts.Quit, null, _exit));
        return menu;
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _icon.Dispose();
        NotifyIcon.FreeIcon(_active);
        NotifyIcon.FreeIcon(_idle);
    }

    /// <summary>El estado es a la vez el interruptor: un clic activa o desactiva la presencia.</summary>
    private MenuItem CreateSwitch()
    {
        // Muestra el cambio; quien recibe el clic es la fila entera.
        var toggle = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), IsHitTestVisible = false, Focusable = false };
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(MainViewModel.IsRunning)) { Mode = BindingMode.OneWay });
        toggle.SetBinding(ContentControl.ContentProperty, new Binding(nameof(MainViewModel.TrayStatus)));

        var dot = new Ellipse { Width = 10, Height = 10 };
        dot.SetResourceReference(Shape.FillProperty, "Edge");
        var item = new MenuItem { Header = toggle, Icon = dot, StaysOpenOnClick = true, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        item.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(MainViewModel.TrayStatus)));

        void UpdateDot() => dot.SetResourceReference(Shape.FillProperty, _model.IsLive ? "Good" : "Edge");
        void OnChanged(object? sender, PropertyChangedEventArgs e) => UpdateDot();
        UpdateDot();
        item.Loaded += (_, _) => _model.PropertyChanged += OnChanged;
        item.Unloaded += (_, _) => _model.PropertyChanged -= OnChanged;
        item.Click += (_, _) => _model.Toggle();
        return item;
    }

    private void ShowMenu()
    {
        // El menú necesita una ventana activa propia: al perder el foco sabe que se ha pulsado fuera y se cierra.
        var owner = new Window
        {
            Title = "RPClient", Width = 1, Height = 1, Left = -32000, Top = -32000,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
        };
        owner.Show();
        SetForegroundWindow(new WindowInteropHelper(owner).Handle);

        var menu = CreateMenu();
        menu.Placement = PlacementMode.MousePoint;
        menu.Closed += (_, _) => owner.Close();
        owner.Deactivated += (_, _) => menu.IsOpen = false;
        menu.IsOpen = true;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.TrayStatus) or "") Update();
    }

    private void Update() => _icon.Show(_model.IsLive ? _active : _idle, $"RPClient: {_model.TrayStatus}");

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
