using System.Text.Json.Nodes;
using RPClient.Core.Activities;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Core.Validation;
using RPClient.Discord;

namespace RPClient.Tests;

public class ValidatorTests
{
    private static string[] Errors(PresenceProfile p) =>
        [.. ProfileValidator.Validate(p).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Field)];
    private static string[] Warnings(PresenceProfile p) =>
        [.. ProfileValidator.Validate(p).Where(i => i.Severity == IssueSeverity.Warning).Select(i => i.Field)];

    [Fact]
    public void Valid_profiles_have_no_errors()
    {
        Assert.Empty(ProfileValidator.Validate(Samples.Minimal));
        Assert.Empty(Errors(Samples.Full));
    }

    [Theory]
    [InlineData("a", false)]
    [InlineData("ab", true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    public void Text_minimum(string text, bool valid) =>
        Assert.Equal(valid, Errors(Samples.Minimal with { Details = text }).Length == 0);

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Text_maximum(int length, bool valid) =>
        Assert.Equal(valid, Errors(Samples.Minimal with { State = new string('x', length) }).Length == 0);

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345678901234567x")]
    public void Bad_application_id(string id) =>
        Assert.Equal(["ApplicationId"], Errors(Samples.Minimal with { ApplicationId = id }));

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///c:/x")]
    [InlineData("example.com")]
    [InlineData("")]
    public void Buttons_need_web_urls(string url) =>
        Assert.Equal(["Buttons[0].Url"], Errors(Samples.Minimal with { Buttons = [new("Ir", url)] }));

    [Fact]
    public void Button_limits()
    {
        var ok = new ProfileButton(new string('x', 32), "https://e.com");
        Assert.Empty(Errors(Samples.Minimal with { Buttons = [ok, ok] }));
        Assert.Contains("Buttons", Errors(Samples.Minimal with { Buttons = [ok, ok, ok] }));
        Assert.Equal(["Buttons[0].Label"], Errors(Samples.Minimal with { Buttons = [ok with { Label = new string('x', 33) }] }));
    }

    public static TheoryData<string, PresenceProfile> Broken => new()
    {
        { "Name", Samples.Minimal with { Name = " " } },
        { "Type", Samples.Minimal with { Type = (ActivityType)99 } },
        { "StatusDisplay", Samples.Minimal with { StatusDisplay = (StatusDisplay)99 } },
        { "DisplayName", Samples.Minimal with { DisplayName = new('x', 257) } },
        { "Timestamps", Samples.Minimal with { Timestamps = new() { Mode = (TimestampMode)99 } } },
        { "Timestamps", Samples.Minimal with { Timestamps = new() { Mode = TimestampMode.Custom, Start = DateTimeOffset.UnixEpoch } } },
        { "Rotation", Samples.Minimal with { Rotation = new() { Details = ["Otro texto"], Seconds = 1 } } },
        { "Details.Rotation[0]", Samples.Minimal with { Rotation = new() { Details = ["x"] } } },
        { "LargeImage.Source", Samples.Minimal with { LargeImage = new() { Source = new('x', 301) } } },
        { "LargeImage.Source", Samples.Minimal with { LargeImage = new() { Source = "ftp://example.com/a.png" } } },
        { "DetailsUrl", Samples.Minimal with { DetailsUrl = "https://example.com/" + new string('x', 256) } },
        { "DetailsUrl", Samples.Minimal with { DetailsUrl = "https://" } },
        { "DetailsUrl", Samples.Minimal with { DetailsUrl = "https://example.com/{song_link}" } },
        { "Details", Samples.Minimal with { Details = "{days_until:nunca}" } },
    };

    [Theory]
    [MemberData(nameof(Broken), DisableDiscoveryEnumeration = true)]
    public void Each_error_names_its_field(string field, PresenceProfile profile) => Assert.Equal([field], Errors(profile).Distinct());

    [Fact]
    public void Custom_timestamps()
    {
        var now = DateTimeOffset.UtcNow;
        string[] Check(DateTimeOffset? start, DateTimeOffset? end) => Errors(Samples.Minimal with
        { Timestamps = new() { Mode = TimestampMode.Custom, Start = start, End = end } });

        Assert.NotEmpty(Check(null, null));
        Assert.NotEmpty(Check(now, now.AddMinutes(-1)));
        Assert.NotEmpty(Check(DateTimeOffset.UnixEpoch.AddDays(-1), null));
        Assert.Empty(Check(null, now));
        Assert.Empty(Check(now, now.AddMinutes(1)));
    }

    [Fact]
    public void Party_size_must_fit()
    {
        Assert.Equal(["Party"], Errors(Samples.Minimal with { Party = new(5, 2) }));
        Assert.Equal(["Party"], Errors(Samples.Minimal with { Party = new(0, 2) }));
        Assert.Empty(Errors(Samples.Minimal with { Party = new(2, 2) }));
    }

    [Fact]
    public void Warns_about_things_discord_would_hide()
    {
        Assert.Equal(["LargeImage.Source"], Warnings(Samples.Minimal with
        { LargeImage = new() { Source = "https://cdn.discordapp.com/attachments/1/2/a.png" } }));
        Assert.Equal(["LargeImage.Source"], Warnings(Samples.Minimal with { LargeImage = new() { Text = "hola" } }));
        Assert.Equal(["StatusDisplay"], Warnings(Samples.Minimal with { StatusDisplay = StatusDisplay.State }));
        Assert.Equal(["Party"], Warnings(Samples.Minimal with { Type = ActivityType.Watching, Party = new(1, 2) }));
    }
}

public class ActivityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 15, 30, 10, 500, TimeSpan.FromHours(1));

    private static JsonObject Json(PresenceProfile p) =>
        ActivityJson.Create(ActivityBuilder.Build(p, new(Now, Now.AddHours(-2), Now.AddMinutes(-5))));

    [Fact]
    public void Full_profile_maps_to_discord_format()
    {
        var expected = JsonNode.Parse($$"""
            {"type":2,"status_display_type":2,"instance":false,"name":"Mi música",
             "details":"Canción ñ","details_url":"https://example.com/d","state":"Artista","state_url":"https://example.com/s",
             "timestamps":{"start":1700000000000,"end":1700000180000},
             "assets":{"large_image":"portada","large_text":"Álbum","large_url":"https://example.com/l","small_image":"https://example.com/Icono.GIF"},
             "party":{"id":"rpclient-{{Guid.Empty:N}}","size":[2,5]},
             "buttons":[{"label":"Web","url":"https://example.com"},{"label":"Otro","url":"https://example.org"}]}
            """);
        var actual = Json(Samples.Full with { Id = Guid.Empty });
        Assert.True(JsonNode.DeepEquals(expected, actual), actual.ToJsonString());
    }

    [Fact]
    public void Empty_fields_are_omitted() =>
        Assert.Equal(["type", "status_display_type", "instance"],
            Json(Samples.Minimal with { Details = " ", DetailsUrl = "https://e.com" }).Select(p => p.Key));

    [Theory]
    [InlineData(TimestampMode.SinceConnected, -7200)]
    [InlineData(TimestampMode.SinceApplied, -300)]
    [InlineData(TimestampMode.TimeOfDay, -55810.5)]
    public void Relative_timestamps(TimestampMode mode, double offsetSeconds)
    {
        var start = (long)Json(Samples.Minimal with { Timestamps = new() { Mode = mode } })["timestamps"]!["start"]!;
        Assert.Equal(Now.AddSeconds(offsetSeconds).ToUnixTimeMilliseconds(), start);
    }
}

public sealed class StorageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("rpclient-test").FullName;
    private AppPaths Paths => new(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Profile_round_trips()
    {
        var store = new ProfileStore(Paths.Profiles);
        store.Save(Samples.Full with { Id = Guid.Empty });
        var result = store.LoadAll();
        Assert.Empty(result.Problems);
        var loaded = Assert.Single(result.Profiles);
        Assert.Equivalent(Samples.Full with { Id = Guid.Empty }, loaded, strict: true);
        Assert.Contains("Canción ñ", File.ReadAllText(Directory.GetFiles(Paths.Profiles).Single()));
    }

    [Fact]
    public void Missing_directory_is_empty()
    {
        var store = new ProfileStore(Paths.Profiles);
        Assert.Empty(store.LoadAll().Profiles);
        store.Delete(Guid.NewGuid());
    }

    [Theory]
    [InlineData("{ roto")]
    [InlineData("null")]
    [InlineData("""{"schemaVersion":1}""")]
    [InlineData("""{"schemaVersion":99,"profile":{"name":"x"}}""")]
    [InlineData("""{"schemaVersion":1,"profile":{"name":"x","largeImage":null}}""")]
    [InlineData("""{"schemaVersion":1,"profile":{"name":"x","buttons":[null]}}""")]
    [InlineData("""{"schemaVersion":1,"profile":{"name":"x","type":"streaming"}}""")]
    public void Damaged_files_are_reported_and_kept(string content)
    {
        var store = new ProfileStore(Paths.Profiles);
        store.Save(Samples.Minimal);
        var bad = Path.Combine(Paths.Profiles, "malo.json");
        File.WriteAllText(bad, content);

        var result = store.LoadAll();
        Assert.Single(result.Profiles);
        Assert.Equal(bad, Assert.Single(result.Problems).Path);
        Assert.Equal(content, File.ReadAllText(bad));
    }

    [Fact]
    public void Import_never_overwrites()
    {
        var store = new ProfileStore(Paths.Profiles);
        var original = Samples.Minimal;
        store.Save(original);
        var file = Path.Combine(_root, "exportado.json");
        ProfileStore.Export(original, file);

        var imported = store.Import(file);
        Assert.NotEqual(original.Id, imported.Id);
        Assert.Equal(2, store.LoadAll().Profiles.Count);
        store.Delete(original.Id);
        Assert.Equal(imported.Id, Assert.Single(store.LoadAll().Profiles).Id);
    }

    [Fact]
    public void Settings_round_trip_and_recover()
    {
        var store = new SettingsStore(Paths.Settings);
        Assert.True(store.Load().Settings.CloseToTray);
        var settings = new AppSettings { Applications = [new("Mía", Samples.AppId)], PipeNumber = 3, CloseToTray = false };
        store.Save(settings);
        Assert.Equivalent(settings, store.Load().Settings, strict: true);

        File.WriteAllText(Paths.Settings, "{ roto");
        var recovered = store.Load();
        Assert.Equivalent(new AppSettings(), recovered.Settings, strict: true);
        Assert.Equal("{ roto", File.ReadAllText(recovered.BackupPath!));
    }
}
