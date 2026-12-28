using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace RPClient.App.Views;

public partial class WelcomeView : UserControl
{
    public WelcomeView() => InitializeComponent();

    private void OnOpenPortal(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://discord.com/developers/applications") { UseShellExecute = true });
}
