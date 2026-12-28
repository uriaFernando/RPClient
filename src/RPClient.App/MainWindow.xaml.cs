using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App;

public partial class MainWindow : Window
{
    private const string ProfileFilter = "Perfil de RPClient (*.json)|*.json";

    private readonly MainViewModel _model;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow(MainViewModel model)
    {
        DataContext = _model = model;
        InitializeComponent();
        _clock.Tick += (_, _) => _model.Tick();
        // El contador de la tarjeta solo hace falta mientras se ve.
        IsVisibleChanged += (_, _) => { _clock.IsEnabled = IsVisible; _model.Tick(); };
    }

    /// <summary>Se ha cerrado la ventana con «Seguir en la bandeja» desactivado.</summary>
    public event Action? ExitRequested;

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public ContextMenu CreateProfilesMenu()
    {
        var menu = Menus.Create(240);
        foreach (var profile in _model.Profiles)
            menu.Items.Add(Menus.Item(profile.Name, profile.Id == _model.Editor!.Profile.Id ? Glyphs.Check : null,
                () => _model.SelectProfile(profile.Id), _model.IsLive && _model.RunningId == profile.Id ? "Activo" : null));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item("Nuevo perfil", Glyphs.Add, _model.NewProfile));
        menu.Items.Add(Menus.Item("Importar…", Glyphs.Import, Import));
        return menu;
    }

    public ContextMenu CreateMoreMenu()
    {
        var menu = Menus.Create(200);
        menu.Items.Add(Menus.Item("Cambiar nombre", Glyphs.Rename, _model.BeginRename));
        menu.Items.Add(Menus.Item("Duplicar", Glyphs.Copy, _model.DuplicateProfile));
        menu.Items.Add(Menus.Item("Exportar…", Glyphs.Export, Export));
        if (!_model.CanDeleteProfile) return menu;
        menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item("Eliminar", Glyphs.Delete, Delete, color: "Bad"));
        return menu;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _model.CommitRename();
        _model.Flush();
        if (Application.Current.Dispatcher.HasShutdownStarted) return;
        e.Cancel = true;
        if (_model.CloseToTray) Hide();
        else ExitRequested?.Invoke();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        var maximized = WindowState == WindowState.Maximized;
        // Una ventana maximizada sobresale de la pantalla lo que mide su borde.
        Root.Margin = maximized ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : default;
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        AutomationProperties.SetName(MaximizeButton, maximized ? "Restaurar" : "Maximizar");
    }

    private void OnOpenProfiles(object sender, RoutedEventArgs e) => Open(CreateProfilesMenu(), ProfilesButton);
    private void OnOpenMore(object sender, RoutedEventArgs e) => Open(CreateMoreMenu(), MoreButton);

    private static void Open(ContextMenu menu, UIElement below)
    {
        menu.PlacementTarget = below;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Import()
    {
        var dialog = new OpenFileDialog { Title = "Importar perfil", Filter = ProfileFilter };
        if (dialog.ShowDialog(this) == true) _model.ImportProfile(dialog.FileName);
    }

    private void Export()
    {
        var name = string.Concat(_model.ProfileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var dialog = new SaveFileDialog { Title = "Exportar perfil", Filter = ProfileFilter, FileName = name + ".json" };
        if (dialog.ShowDialog(this) == true) _model.ExportProfile(dialog.FileName);
    }

    private void Delete()
    {
        var answer = MessageBox.Show(this, $"¿Eliminar el perfil «{_model.ProfileName}»? No se puede deshacer.", "RPClient",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) _model.DeleteProfile();
    }

    private void OnRenameVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Se espera a que el menú se cierre; si no, recuperaría el foco.
        if (RenameBox.IsVisible)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { RenameBox.Focus(); RenameBox.SelectAll(); });
    }

    private void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => _model.CommitRename();

    private void OnRenameKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) _model.CommitRename();
        else if (e.Key == Key.Escape) _model.CancelRename();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
