using System.Windows;
using System.Windows.Controls;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void OnHideProgram(object sender, RoutedEventArgs e) =>
        Menus.Open(Menus.CreateProgramMenu(((MainViewModel)DataContext).HideProgram), (UIElement)sender);
}
