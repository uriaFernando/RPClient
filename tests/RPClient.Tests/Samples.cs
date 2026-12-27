using RPClient.Core.Profiles;

namespace RPClient.Tests;

internal static class Samples
{
    public const string AppId = "123456789012345678";

    public static PresenceProfile Minimal => new() { Name = "Básico", ApplicationId = AppId, Details = "Probando" };

    public static PresenceProfile Full => new()
    {
        Name = "Completo ✨",
        ApplicationId = AppId,
        Type = ActivityType.Listening,
        StatusDisplay = StatusDisplay.Details,
        DisplayName = "Mi música",
        Details = "Canción ñ",
        DetailsUrl = "https://example.com/d",
        State = "Artista",
        StateUrl = "https://example.com/s",
        LargeImage = new() { Source = "Portada", Text = "Álbum", Url = "https://example.com/l" },
        SmallImage = new() { Source = "https://example.com/Icono.GIF" },
        Timestamps = new()
        {
            Mode = TimestampMode.Custom,
            Start = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000),
            End = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_180_000),
        },
        Party = new(2, 5),
        Buttons = [new("Web", "https://example.com"), new("Otro", "https://example.org")],
    };
}
