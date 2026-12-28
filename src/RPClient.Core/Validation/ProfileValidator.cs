using RPClient.Core.Live;
using RPClient.Core.Profiles;

namespace RPClient.Core.Validation;

public enum IssueSeverity { Warning, Error }

/// <param name="Field">Ruta del campo afectado, por ejemplo <c>Buttons[0].Url</c>.</param>
public sealed record ValidationIssue(string Field, IssueSeverity Severity, string Message);

public sealed class ProfileValidationException(IReadOnlyList<ValidationIssue> issues)
    : Exception(string.Join(" ", issues.Select(i => i.Message)))
{
    public IReadOnlyList<ValidationIssue> Issues { get; } = issues;
}

public static class ProfileValidator
{
    // Límites de las clases Activity y ActivityAssets del Social SDK, salvo que se indique otra cosa.
    public const int MinText = 2;
    public const int MaxText = 128;
    public const int MaxLinkUrl = 256;
    public const int MaxImageSource = 300;
    // Documentación del objeto Activity (gateway).
    public const int MaxButtons = 2;
    public const int MaxButtonLabel = 32;
    public const int MaxButtonUrl = 512;
    // Discord no documenta el límite del nombre; es el que aplica discord-rpc-csharp.
    public const int MaxDisplayName = 256;

    public static IReadOnlyList<ValidationIssue> Validate(PresenceProfile profile) => new Checker(profile).Run();

    public static bool IsApplicationId(string value) =>
        value.Trim() is { Length: >= 17 and <= 20 } id && id.All(char.IsAsciiDigit);

    private sealed class Checker(PresenceProfile profile)
    {
        private readonly List<ValidationIssue> _issues = [];

        public List<ValidationIssue> Run()
        {
            CheckActivity();
            CheckTexts();
            CheckStatusDisplay();
            CheckImage(nameof(profile.LargeImage), Texts.ValidLarge, profile.LargeImage);
            CheckImage(nameof(profile.SmallImage), Texts.ValidSmall, profile.SmallImage);
            CheckTimestamps();
            CheckParty();
            CheckButtons();
            return _issues;
        }

        private void Error(string field, string message) => _issues.Add(new(field, IssueSeverity.Error, message));
        private void Warn(string field, string message) => _issues.Add(new(field, IssueSeverity.Warning, message));

        private void CheckActivity()
        {
            if (string.IsNullOrWhiteSpace(profile.Name))
                Error(nameof(profile.Name), Texts.ValidName);
            if (!IsApplicationId(profile.ApplicationId))
                Error(nameof(profile.ApplicationId), Texts.ValidApplicationId);
            if (!Enum.IsDefined(profile.Type))
                Error(nameof(profile.Type), Texts.ValidType);
            if (!Enum.IsDefined(profile.StatusDisplay))
                Error(nameof(profile.StatusDisplay), Texts.ValidListInvalid);
            if (profile.DisplayName.Trim().Length > MaxDisplayName)
                Error(nameof(profile.DisplayName), string.Format(Texts.ValidDisplayName, MaxDisplayName));
        }

        private void CheckTexts()
        {
            CheckText(nameof(profile.Details), Texts.Details, profile.Details);
            CheckText(nameof(profile.State), Texts.PartState, profile.State);
            CheckData(nameof(profile.DisplayName), profile.DisplayName);
            CheckRotation();
            CheckLinkedText(nameof(profile.DetailsUrl), Texts.ValidLinkOfDetails, profile.DetailsUrl, profile.Details);
            CheckLinkedText(nameof(profile.StateUrl), Texts.ValidLinkOfState, profile.StateUrl, profile.State);
        }

        private void CheckStatusDisplay()
        {
            if (profile.StatusDisplay == StatusDisplay.Details && IsBlank(profile.Details))
                Warn(nameof(profile.StatusDisplay), Texts.ValidListDetails);
            if (profile.StatusDisplay == StatusDisplay.State && IsBlank(profile.State))
                Warn(nameof(profile.StatusDisplay), Texts.ValidListState);
        }

        private void CheckText(string field, string label, string value)
        {
            var length = value.Trim().Length;
            if (length != 0 && length is (< MinText or > MaxText))
                Error(field, string.Format(Texts.ValidTextLength, label, MinText, MaxText));
            CheckData(field, value);
        }

        private void CheckData(string field, string value)
        {
            if (TextTemplate.HasBadDate(value))
                Error(field, string.Format(Texts.ValidCountdown, TextTemplate.GetCountdown(DateTimeOffset.Now)));
            else if (TextTemplate.FindUnknown(value) is { } unknown)
                Warn(field, string.Format(Texts.ValidUnknownData, unknown));
        }

        private void CheckRotation()
        {
            var rotation = profile.Rotation;
            if (rotation.IsUsed && rotation.Seconds < ProfileRotation.MinSeconds)
                Error(nameof(profile.Rotation), string.Format(Texts.ValidRotation, ProfileRotation.MinSeconds));
            for (var i = 0; i < rotation.Details.Count; i++) CheckText($"{nameof(profile.Details)}.Rotation[{i}]", Texts.Details, rotation.Details[i]);
            for (var i = 0; i < rotation.State.Count; i++) CheckText($"{nameof(profile.State)}.Rotation[{i}]", Texts.PartState, rotation.State[i]);
            for (var i = 0; i < rotation.Images.Count; i++) CheckSource($"{nameof(profile.LargeImage)}.Rotation[{i}]", Texts.ValidLarge, rotation.Images[i].Trim());
        }

        private void CheckSource(string field, string label, string source)
        {
            if (source.Length > MaxImageSource)
                Error(field, string.Format(Texts.ValidImageLength, label, MaxImageSource));
            if (source.Contains("://") && !IsWebUrl(source))
                Error(field, string.Format(Texts.ValidImageUrl, label));
            else if (IsExpiringDiscordUrl(source))
                Warn(field, Texts.ValidImageExpires);
        }

        private void CheckUrl(string field, string label, string value, int max)
        {
            CheckData(field, value);
            if (TextTemplate.HasBadUrl(value))
            {
                Error(field, string.Format(Texts.ValidLinkWhole, TextTemplate.LinkTokens[0].Text, label));
                return;
            }
            var url = TextTemplate.GetSampleUrl(value.Trim());
            if (url.Length > max)
                Error(field, string.Format(Texts.ValidLinkLength, label, max));
            else if (!IsWebUrl(url))
                Error(field, url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? string.Format(Texts.ValidLinkComplete, label)
                    : string.Format(Texts.ValidLinkStart, label));
        }

        private void CheckLinkedText(string field, string label, string url, string text)
        {
            if (IsBlank(url)) return;
            CheckUrl(field, label, url, MaxLinkUrl);
            if (IsBlank(text))
                Warn(field, string.Format(Texts.ValidLinkNoText, label));
        }

        private void CheckImage(string field, string label, ProfileImage image)
        {
            var source = image.Source.Trim();
            CheckText($"{field}.Text", string.Format(Texts.ValidImageText, label), image.Text);
            if (!IsBlank(image.Url))
                CheckUrl($"{field}.Url", string.Format(Texts.ValidLinkOfImage, label), image.Url, MaxLinkUrl);

            if (source.Length == 0)
            {
                if (!image.IsLive && (!IsBlank(image.Text) || !IsBlank(image.Url)))
                    Warn($"{field}.Source", string.Format(Texts.ValidImageMissing, label));
                return;
            }

            CheckSource($"{field}.Source", label, source);
        }

        private void CheckTimestamps()
        {
            var t = profile.Timestamps;
            if (!Enum.IsDefined(t.Mode))
                Error(nameof(profile.Timestamps), Texts.ValidTimeMode);
            if (t.Mode == TimestampMode.Custom)
            {
                if (t.Start is null && t.End is null)
                    Error(nameof(profile.Timestamps), Texts.ValidDatesMissing);
                if (t.Start <= DateTimeOffset.UnixEpoch || t.End <= DateTimeOffset.UnixEpoch)
                    Error(nameof(profile.Timestamps), Texts.ValidDatesEpoch);
                if (t.Start >= t.End)
                    Error(nameof(profile.Timestamps), Texts.ValidDatesOrder);
            }
            if (t.Mode == TimestampMode.Song && profile.Type is not (ActivityType.Listening or ActivityType.Watching))
                Warn(nameof(profile.Timestamps), Texts.ValidTimeSong);
            else if (t.Mode != TimestampMode.Automatic && profile.Type == ActivityType.Competing)
                Warn(nameof(profile.Timestamps), Texts.ValidTimeCompeting);
        }

        private void CheckParty()
        {
            if (profile.Party is not { } party) return;
            if (party.Size < 1 || party.Max < party.Size)
                Error(nameof(profile.Party), Texts.ValidPartySize);
            if (profile.Type != ActivityType.Playing)
                Warn(nameof(profile.Party), Texts.ValidPartyType);
        }

        private void CheckButtons()
        {
            var buttons = profile.Buttons;
            if (buttons.Count > MaxButtons)
                Error(nameof(PresenceProfile.Buttons), string.Format(Texts.ValidButtonCount, MaxButtons));
            for (var i = 0; i < buttons.Count; i++)
            {
                var field = $"{nameof(PresenceProfile.Buttons)}[{i}]";
                CheckData($"{field}.Label", buttons[i].Label);
                // Con datos en vivo no se sabe cuánto ocupará; si no cabe, se recorta.
                if (buttons[i].Label.Trim().Length < 1 || buttons[i].Label.Trim().Length > MaxButtonLabel && !TextTemplate.HasTokens(buttons[i].Label))
                    Error($"{field}.Label", string.Format(Texts.ValidButtonText, i + 1, MaxButtonLabel));
                CheckUrl($"{field}.Url", string.Format(Texts.ValidLinkOfButton, i + 1), buttons[i].Url, MaxButtonUrl);
            }
        }

        private static bool IsBlank(string value) => string.IsNullOrWhiteSpace(value);

        private static bool IsWebUrl(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        private static bool IsExpiringDiscordUrl(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Host is ("cdn.discordapp.com" or "media.discordapp.net")
            && uri.AbsolutePath.Contains("attachments/", StringComparison.Ordinal);
    }
}
