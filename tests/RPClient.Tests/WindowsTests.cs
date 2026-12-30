using Microsoft.Win32;
using RPClient.Windows;

namespace RPClient.Tests;

public sealed class WindowsTests : IDisposable
{
    // Clave de prueba propia: no se toca el inicio real de Windows.
    private readonly string _key = $@"Software\RPClient.Tests.{Guid.NewGuid():N}";
    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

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

    [Fact]
    public void Connection_is_shared_until_it_fails_or_expires()
    {
        var time = new ManualTime(DateTimeOffset.UnixEpoch);
        var opened = new List<FakeConnection>();
        var shared = new SharedConnection<FakeConnection>(() =>
        {
            opened.Add(new());
            return opened[^1];
        }, TimeSpan.FromMinutes(10), time);

        // Una por consulta es lo que acababa ocupando el procesador.
        for (var i = 0; i < 100; i++) shared.Use(c => c);
        Assert.Same(shared.Use(c => c), Assert.Single(opened));

        Assert.Throws<InvalidOperationException>(() => shared.Use<int>(_ => throw new InvalidOperationException()));
        Assert.True(opened[0].IsClosed);
        Assert.Same(shared.Use(c => c), opened[1]);

        time.Now += TimeSpan.FromMinutes(9);
        Assert.Same(shared.Use(c => c), opened[1]);
        time.Now += TimeSpan.FromMinutes(1);
        Assert.Same(shared.Use(c => c), opened[2]);
        Assert.True(opened[1].IsClosed);
        Assert.False(opened[2].IsClosed);
        Assert.Equal(3, opened.Count);
    }

    private sealed class FakeConnection : IDisposable
    {
        public bool IsClosed { get; private set; }
        public void Dispose() => IsClosed = true;
    }
}
