using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;

namespace RPClient.App.Views;

public partial class EditorView : UserControl
{
    public EditorView() => InitializeComponent();

    /// <summary>Hace que los lectores de pantalla anuncien los cambios de estado.</summary>
    private void OnStatusUpdated(object? sender, DataTransferEventArgs e) =>
        UIElementAutomationPeer.FromElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
}
