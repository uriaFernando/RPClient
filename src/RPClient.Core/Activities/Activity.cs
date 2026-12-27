using RPClient.Core.Profiles;

namespace RPClient.Core.Activities;

public sealed record ActivityImage(string Source, string? Text, string? Url);

/// <summary>Una presencia con todos los valores ya resueltos, lista para enviarse. Los campos vacíos son null.</summary>
public sealed record Activity
{
    public required ActivityType Type { get; init; }
    public required StatusDisplay StatusDisplay { get; init; }
    public string? Name { get; init; }
    public string? Details { get; init; }
    public string? DetailsUrl { get; init; }
    public string? State { get; init; }
    public string? StateUrl { get; init; }
    public DateTimeOffset? Start { get; init; }
    public DateTimeOffset? End { get; init; }
    public ActivityImage? LargeImage { get; init; }
    public ActivityImage? SmallImage { get; init; }
    public string? PartyId { get; init; }
    public ProfileParty? Party { get; init; }
    public IReadOnlyList<ProfileButton> Buttons { get; init; } = [];
}

/// <param name="Now">Momento actual, en la zona horaria local.</param>
public sealed record ActivityContext(DateTimeOffset Now, DateTimeOffset ConnectedAt, DateTimeOffset AppliedAt);

public static class ActivityBuilder
{
    /// <summary>Convierte un perfil válido en la actividad que se enviará a Discord.</summary>
    public static Activity Build(PresenceProfile profile, ActivityContext context)
    {
        var (start, end) = ResolveTimestamps(profile.Timestamps, context);
        var details = Clean(profile.Details);
        var state = Clean(profile.State);

        return new Activity
        {
            Type = profile.Type,
            StatusDisplay = profile.StatusDisplay,
            Name = Clean(profile.DisplayName),
            Details = details,
            DetailsUrl = details is null ? null : Clean(profile.DetailsUrl),
            State = state,
            StateUrl = state is null ? null : Clean(profile.StateUrl),
            Start = start,
            End = end,
            LargeImage = BuildImage(profile.LargeImage),
            SmallImage = BuildImage(profile.SmallImage),
            PartyId = profile.Party is null ? null : $"rpclient-{profile.Id:N}",
            Party = profile.Party,
            Buttons = [.. profile.Buttons.Select(b => new ProfileButton(b.Label.Trim(), b.Url.Trim()))],
        };
    }

    private static (DateTimeOffset?, DateTimeOffset?) ResolveTimestamps(ProfileTimestamps timestamps, ActivityContext context) =>
        timestamps.Mode switch
        {
            TimestampMode.SinceConnected => (context.ConnectedAt, null),
            TimestampMode.SinceApplied => (context.AppliedAt, null),
            // Restar la hora actual, y no usar la medianoche real, mantiene la hora correcta en los cambios de horario.
            TimestampMode.TimeOfDay => (context.Now - context.Now.TimeOfDay, null),
            TimestampMode.Custom => (timestamps.Start, timestamps.End),
            _ => (null, null),
        };

    private static ActivityImage? BuildImage(ProfileImage image)
    {
        if (Clean(image.Source) is not { } source) return null;
        // El portal guarda los nombres de los assets en minúsculas; las URL sí distinguen mayúsculas.
        if (!source.Contains("://")) source = source.ToLowerInvariant();
        return new ActivityImage(source, Clean(image.Text), Clean(image.Url));
    }

    private static string? Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
