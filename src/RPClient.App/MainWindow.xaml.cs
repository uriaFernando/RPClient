using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using RPClient.Core;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App;

public partial class MainWindow : Window
{
    private static string ProfileFilter => $"{Texts.ProfileFileType} (*.json)|*.json";

    private readonly MainViewModel _model;
    private bool _isReplaced;

    public MainWindow(MainViewModel model)
    {
        DataContext = _model = model;
        InitializeComponent();
        // Sin esto, los calendarios escriben las fechas como en Estados Unidos.
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.Name);
        IsVisibleChanged += (_, _) => _model.Tick(IsVisible);
    }

    /// <summary>Se ha cerrado la ventana con «Seguir en la bandeja» desactivado.</summary>
    public event Action? ExitRequested;

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Se cierra porque otra ocupa su lugar, así que la aplicación sigue abierta.</summary>
    public void CloseForReplacement()
    {
        _isReplaced = true;
        Close();
    }

    public ContextMenu CreateProfilesMenu()
    {
        var menu = Menus.Create(240);
        foreach (var profile in _model.Profiles)
            menu.Items.Add(Menus.Item(profile.Name, profile.Id == _model.Editor!.Profile.Id ? Glyphs.Check : null,
                () => _model.SelectProfile(profile.Id), _model.IsLive && _model.RunningId == profile.Id ? Texts.Active : null));
        menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item(Texts.NewProfile, Glyphs.Add, _model.NewProfile));
        menu.Items.Add(Menus.Item(Texts.NewMusicProfile, Glyphs.Music, _model.NewMusicProfile));
        menu.Items.Add(Menus.Item(Texts.Import, Glyphs.Import, Import));
        return menu;
    }

    public ContextMenu CreateMoreMenu()
    {
        var menu = Menus.Create(200);
        menu.Items.Add(Menus.Item(Texts.Rename, Glyphs.Rename, _model.BeginRename));
        menu.Items.Add(Menus.Item(Texts.Duplicate, Glyphs.Copy, _model.DuplicateProfile));
        menu.Items.Add(Menus.Item(Texts.Export, Glyphs.Export, Export));
        if (!_model.CanDeleteProfile) return menu;
        menu.Items.Add(new Separator());
        menu.Items.Add(Menus.Item(Texts.Delete, Glyphs.Delete, Delete, color: "Bad"));
        return menu;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _model.CommitRename();
        _model.Flush();
        if (Application.Current.Dispatcher.HasShutdownStarted) return;
        if (_isReplaced || _model.CloseToTray) return;
        e.Cancel = true;
        ExitRequested?.Invoke();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        var maximized = WindowState == WindowState.Maximized;
        // Una ventana maximizada sobresale de la pantalla lo que mide su borde.
        Root.Margin = maximized ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : default;
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        AutomationProperties.SetName(MaximizeButton, maximized ? Texts.Restore : Texts.Maximize);
    }

    private void OnOpenProfiles(object sender, RoutedEventArgs e) => Menus.Open(CreateProfilesMenu(), ProfilesButton);
    private void OnOpenMore(object sender, RoutedEventArgs e) => Menus.Open(CreateMoreMenu(), MoreButton);

    private void Import()
    {
        var dialog = new OpenFileDialog { Title = Texts.ImportProfile, Filter = ProfileFilter };
        if (dialog.ShowDialog(this) == true) _model.ImportProfile(dialog.FileName);
    }

    private void Export()
    {
        var name = string.Concat(_model.ProfileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var dialog = new SaveFileDialog { Title = Texts.ExportProfile, Filter = ProfileFilter, FileName = name + ".json" };
        if (dialog.ShowDialog(this) == true) _model.ExportProfile(dialog.FileName);
    }

    private void Delete()
    {
        var answer = MessageBox.Show(this, string.Format(Texts.DeleteQuestion, _model.ProfileName), "RPClient",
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
    private void OnOpenUpdate(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(UpdateChecker.DownloadUrl) { UseShellExecute = true });

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
