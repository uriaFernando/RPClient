using System.Diagnostics;
using RPClient.Core.Profiles;
using RPClient.Core.Validation;
using RPClient.Discord;
using RPClient.Discord.Ipc;

namespace RPClient.Tests;

public class PresenceServiceTests
{
    private readonly string _prefix = FakeDiscord.NewPrefix();

    private PresenceService CreateService(int limit = 100, TimeSpan? window = null) => new(new()
    {
        PipePrefix = _prefix, SendLimit = limit, SendWindow = window ?? TimeSpan.FromSeconds(20),
        MaxRetryDelay = TimeSpan.FromMilliseconds(200),
    });

    private static async Task<PresenceStatus> WaitFor(PresenceService service, Func<PresenceStatus, bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition(service.Status))
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Estado final: {service.Status}");
            await Task.Delay(10);
        }
        return service.Status;
    }

    private static Task<PresenceStatus> WaitFor(PresenceService service, PresenceState state) => WaitFor(service, s => s.State == state);

    [Fact]
    public async Task Publishes_and_reports_user()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService();
        service.Apply(Samples.Full);
        Assert.Equal("Mi música", (string)discord.NextActivity()!["name"]!);
        var status = await WaitFor(service, PresenceState.Published);
        Assert.Equal("prueba", status.User!.Username);
        Assert.Equal([Samples.AppId], discord.Handshakes);
    }

    [Fact]
    public async Task Finds_discord_on_another_pipe()
    {
        await using var discord = new FakeDiscord(_prefix, 4);
        await using var service = CreateService();
        service.Apply(Samples.Minimal);
        Assert.NotNull(discord.NextActivity());
    }

    [Fact]
    public async Task Waits_for_discord_to_open_and_survives_restart()
    {
        await using var service = CreateService();
        service.Apply(Samples.Minimal);
        await WaitFor(service, PresenceState.WaitingForDiscord);

        await using var discord = new FakeDiscord(_prefix);
        discord.NextActivity();
        await WaitFor(service, PresenceState.Published);

        discord.DropConnection();
        Assert.Equal("Probando", (string)discord.NextActivity()!["details"]!);
        await WaitFor(service, PresenceState.Published);
        Assert.Equal(2, discord.Handshakes.Count);
    }

    [Fact]
    public async Task Rapid_changes_send_only_the_latest()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService(limit: 1, window: TimeSpan.FromSeconds(1));
        var profile = Samples.Minimal;
        service.Apply(profile);
        discord.NextActivity();
        for (var i = 1; i <= 20; i++) service.Apply(profile with { Details = $"Cambio {i}" });
        Assert.Equal("Cambio 20", (string)discord.NextActivity()!["details"]!);
        await WaitFor(service, PresenceState.Published);
        Assert.Empty(discord.Activities);
    }

    [Fact]
    public async Task Returning_to_the_published_profile_needs_no_send()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService(limit: 1, window: TimeSpan.FromMinutes(1));
        var profile = Samples.Minimal;
        service.Apply(profile);
        await WaitFor(service, PresenceState.Published);
        service.Apply(profile with { Details = "Otro" });
        await WaitFor(service, PresenceState.Connected);
        service.Apply(profile);
        await WaitFor(service, PresenceState.Published);
        Assert.Single(discord.Activities);
    }

    [Fact]
    public async Task Editing_keeps_the_timer_but_switching_resets_it()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService();
        var profile = Samples.Minimal with { Timestamps = new() { Mode = TimestampMode.SinceApplied } };
        long NextStart() => (long)discord.NextActivity()!["timestamps"]!["start"]!;

        service.Apply(profile);
        var first = NextStart();
        await Task.Delay(30);
        service.Apply(profile with { Details = "Editado" });
        Assert.Equal(first, NextStart());
        service.Apply(profile.Duplicate("Copia"));
        Assert.True(NextStart() > first);
    }

    [Fact]
    public async Task Changing_application_reconnects()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService();
        service.Apply(Samples.Minimal);
        discord.NextActivity();
        service.Apply(Samples.Minimal with { ApplicationId = "987654321098765432" });
        discord.NextActivity();
        Assert.Equal([Samples.AppId, "987654321098765432"], discord.Handshakes);
    }

    [Fact]
    public async Task Rejected_activity_is_not_retried_and_can_be_fixed()
    {
        await using var discord = new FakeDiscord(_prefix) { Judge = a => (string?)a!["details"] == "Malo" ? "no válido" : null };
        await using var service = CreateService();
        service.Apply(Samples.Minimal with { Details = "Malo" });
        Assert.Equal("no válido", (await WaitFor(service, PresenceState.Rejected)).Error);
        await Task.Delay(300);
        Assert.Single(discord.Activities);
        service.Apply(Samples.Minimal);
        await WaitFor(service, PresenceState.Published);
        Assert.Single(discord.Handshakes);
    }

    [Fact]
    public async Task Unknown_application_is_not_retried()
    {
        await using var discord = new FakeDiscord(_prefix) { RejectClientId = Samples.AppId };
        await using var service = CreateService();
        service.Apply(Samples.Minimal);
        Assert.Contains("Application ID", (await WaitFor(service, PresenceState.Rejected)).Error);
        await Task.Delay(500);
        Assert.Single(discord.Handshakes);
        service.Apply(Samples.Minimal with { ApplicationId = "987654321098765432" });
        await WaitFor(service, PresenceState.Published);
    }

    [Fact]
    public async Task Stop_disconnects_and_can_resume()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService();
        service.Apply(Samples.Minimal);
        await WaitFor(service, PresenceState.Published);
        service.Stop();
        await WaitFor(service, PresenceState.Stopped);
        service.Apply(Samples.Minimal);
        await WaitFor(service, PresenceState.Published);
        Assert.Equal(2, discord.Handshakes.Count);
    }

    [Fact]
    public async Task Invalid_profile_is_refused_before_connecting()
    {
        await using var service = CreateService();
        Assert.Throws<ProfileValidationException>(() => service.Apply(Samples.Minimal with { Details = "x" }));
        Assert.Equal(PresenceState.Stopped, service.Status.State);
    }

    [Fact]
    public async Task Failing_subscriber_does_not_stop_the_service()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var service = CreateService();
        service.StatusChanged += _ => throw new InvalidOperationException();
        service.Apply(Samples.Minimal);
        await WaitFor(service, PresenceState.Published);
    }

    [Fact]
    public async Task Answers_pings()
    {
        await using var discord = new FakeDiscord(_prefix);
        await using var connection = await DiscordConnection.ConnectAsync(Samples.AppId, pipePrefix: _prefix);
        await discord.PingAsync("""{"x":1}""");
        Assert.True(discord.Pongs.TryTake(out var pong, TimeSpan.FromSeconds(5)));
        Assert.Equal("""{"x":1}""", pong);
    }

    [Fact]
    public void Throttle_allows_five_every_twenty_seconds()
    {
        var time = new ManualTime(DateTimeOffset.UnixEpoch.AddYears(50));
        var throttle = new SendThrottle(time);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(TimeSpan.Zero, throttle.GetDelay());
            throttle.Record();
            time.Now += TimeSpan.FromSeconds(1);
        }
        Assert.Equal(TimeSpan.FromSeconds(15), throttle.GetDelay());
        time.Now += TimeSpan.FromSeconds(15);
        Assert.Equal(TimeSpan.Zero, throttle.GetDelay());
        throttle.Record();
        Assert.Equal(TimeSpan.FromSeconds(1), throttle.GetDelay());
    }
}
