using Microsoft.Win32;
using RPClient.Windows;

namespace RPClient.Tests;

public sealed class WindowsTests : IDisposable
{
    // Clave de prueba propia: no se toca el inicio real de Windows.
    private readonly string _key = $@"Software\RPClient.Tests\{Guid.NewGuid():N}";
    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(@"Software\RPClient.Tests", throwOnMissingSubKey: false);

    [Fact]
    public void Startup_can_be_toggled()
    {
        var startup = new StartupRegistration(@"C:\Mis apps\RPClient.exe", rootKey: _key);
        startup.Disable();
        Assert.Equal(StartupState.Disabled, startup.GetState());

        startup.Enable();
        Assert.Equal(StartupState.Enabled, startup.GetState());
        using (var run = Registry.CurrentUser.OpenSubKey($@"{_key}\Run"))
            Assert.Equal("\"C:\\Mis apps\\RPClient.exe\" --minimized", run!.GetValue("RPClient"));
        Assert.Equal(StartupState.Disabled, new StartupRegistration(@"C:\Otra\RPClient.exe", rootKey: _key).GetState());

        using (var approved = Registry.CurrentUser.CreateSubKey($@"{_key}\Explorer\StartupApproved\Run"))
            approved.SetValue("RPClient", new byte[] { 3, 0, 0, 0 });
        Assert.Equal(StartupState.BlockedByUser, startup.GetState());

        startup.Disable();
        Assert.Equal(StartupState.Disabled, startup.GetState());
    }

    [Fact]
    public void Second_instance_wakes_the_first()
    {
        var name = $"RPClient.Tests.{Guid.NewGuid():N}";
        using var activated = new ManualResetEventSlim();
        using (var first = new SingleInstance(name))
        {
            first.ActivationRequested += activated.Set;
            using var second = new SingleInstance(name);
            Assert.True(first.IsFirst);
            Assert.False(second.IsFirst);
            second.NotifyFirst();
            Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
        }
        using var next = new SingleInstance(name);
        Assert.True(next.IsFirst);
    }
}
