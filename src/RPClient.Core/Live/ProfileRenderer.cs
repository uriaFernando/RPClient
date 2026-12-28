using RPClient.Core.Profiles;
using RPClient.Core.Validation;

namespace RPClient.Core.Live;

/// <summary>Convierte un perfil con alternativas y datos en vivo en lo que toca mostrar ahora mismo.</summary>
public static class ProfileRenderer
{
    /// <param name="appliedAt">Cuándo empezó a mostrarse el perfil; las alternativas se cuentan desde ahí.</param>
    public static PresenceProfile Render(PresenceProfile profile, LiveData data, DateTimeOffset appliedAt)
    {
        var turn = GetTurn(profile.Rotation, data.Now, appliedAt);
        return profile with
        {
            DisplayName = Text(profile.DisplayName, ProfileValidator.MaxDisplayName),
            Details = Text(Pick(profile.Details, profile.Rotation.Details, turn)),
            DetailsUrl = Url(profile.DetailsUrl),
            State = Text(Pick(profile.State, profile.Rotation.State, turn)),
            StateUrl = Url(profile.StateUrl),
            LargeImage = Image(profile.LargeImage, Pick(profile.LargeImage.Source, profile.Rotation.Images, turn)),
            SmallImage = Image(profile.SmallImage, profile.SmallImage.Source),
            Buttons = RenderButtons(profile.Buttons),
            Timestamps = RenderTime(profile.Timestamps, data.Song),
            Rotation = new(),
        };

        ProfileImage Image(ProfileImage image, string source) => new()
        {
            Source = LiveSource(image) ?? source,
            Text = Text(image.Text),
            Url = Url(image.Url),
        };

        string? LiveSource(ProfileImage image) => image switch
        {
            { SongCover: true } => data.Cover,
            { PlayerLogo: true } => data.Song?.Player?.Logo,
            _ => null,
        };

        string Url(string url, int max = ProfileValidator.MaxLinkUrl) => TextTemplate.RenderUrl(url, data, max);

        // Discord rechaza los botones sin texto o sin enlace, que aquí pueden venir de un dato que falta.
        IReadOnlyList<ProfileButton> RenderButtons(IReadOnlyList<ProfileButton> buttons) =>
            [.. buttons.Select(b => new ProfileButton(TextTemplate.Render(b.Label, data, ProfileValidator.MaxButtonLabel), Url(b.Url, ProfileValidator.MaxButtonUrl)))
                .Where(b => !string.IsNullOrWhiteSpace(b.Label) && !string.IsNullOrWhiteSpace(b.Url))];

        string Text(string text, int max = ProfileValidator.MaxText)
        {
            var result = TextTemplate.Render(text, data, max);
            // Discord rechaza los textos de un solo carácter, que aquí pueden venir de un dato.
            return result.Trim().Length < ProfileValidator.MinText && TextTemplate.HasTokens(text) ? "" : result;
        }
    }

    public static LiveNeeds GetNeeds(PresenceProfile profile)
    {
        var needs = TextsOf(profile).Aggregate(LiveNeeds.None, (all, text) => all | TextTemplate.GetNeeds(text));
        if (profile.Timestamps.Mode == TimestampMode.Song) needs |= LiveNeeds.Song;
        ProfileImage[] images = [profile.LargeImage, profile.SmallImage];
        if (images.Any(i => i.SongCover)) needs |= LiveNeeds.Song | LiveNeeds.Cover;
        if (images.Any(i => i.PlayerLogo)) needs |= LiveNeeds.Song | LiveNeeds.Player;
        return needs;
    }

    /// <summary>Indica si hay algo que cambia solo, incluidas la hora y la fecha.</summary>
    public static bool HasLiveParts(PresenceProfile profile) =>
        profile.Timestamps.Mode == TimestampMode.Song || profile.LargeImage.IsLive || profile.SmallImage.IsLive || TextsOf(profile).Any(TextTemplate.HasTokens);

    private static IEnumerable<string> TextsOf(PresenceProfile profile) =>
        [profile.DisplayName, profile.Details, profile.State, profile.LargeImage.Text, profile.SmallImage.Text, .. profile.Rotation.Details, .. profile.Rotation.State,
            profile.DetailsUrl, profile.StateUrl, profile.LargeImage.Url, profile.SmallImage.Url, .. profile.Buttons.SelectMany(b => new[] { b.Label, b.Url })];

    public static int GetTurn(ProfileRotation rotation, DateTimeOffset now, DateTimeOffset appliedAt) =>
        now <= appliedAt ? 0 : (int)((now - appliedAt).TotalSeconds / Math.Max(ProfileRotation.MinSeconds, rotation.Seconds));

    /// <summary>Elige entre el valor principal y sus alternativas, sin contar las vacías.</summary>
    public static string Pick(string first, IReadOnlyList<string> others, int turn)
    {
        if (others.Count == 0) return first;
        string[] options = [.. others.Prepend(first).Where(o => !string.IsNullOrWhiteSpace(o))];
        return options.Length == 0 ? "" : options[turn % options.Length];
    }

    private static ProfileTimestamps RenderTime(ProfileTimestamps time, Song? song)
    {
        if (time.Mode != TimestampMode.Song) return time;
        return song is { Start: { } start } && (song.End is null || song.End > start)
            ? new() { Mode = TimestampMode.Custom, Start = start, End = song.End }
            : new();
    }
}
