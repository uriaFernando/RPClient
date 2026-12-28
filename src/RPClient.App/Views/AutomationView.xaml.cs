using System.Windows;
using System.Windows.Controls;
using RPClient.App.Controls;
using RPClient.App.ViewModels;

namespace RPClient.App.Views;

public partial class AutomationView : UserControl
{
    public AutomationView() => InitializeComponent();

    private void OnChooseProgram(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var rule = (RuleViewModel)button.DataContext;
        Menus.Open(Menus.CreateProgramMenu(program => rule.Program = program), button);
    }
}
