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

    public static IReadOnlyList<ValidationIssue> Validate(PresenceProfile profile)
    {
        var issues = new List<ValidationIssue>();
        void Error(string field, string message) => issues.Add(new(field, IssueSeverity.Error, message));
        void Warn(string field, string message) => issues.Add(new(field, IssueSeverity.Warning, message));

        if (string.IsNullOrWhiteSpace(profile.Name))
            Error(nameof(profile.Name), "El perfil necesita un nombre.");

        if (!IsApplicationId(profile.ApplicationId))
            Error(nameof(profile.ApplicationId), "El Application ID debe tener entre 17 y 20 cifras.");

        if (!Enum.IsDefined(profile.Type))
            Error(nameof(profile.Type), "Discord no admite este tipo de actividad.");
        if (!Enum.IsDefined(profile.StatusDisplay))
            Error(nameof(profile.StatusDisplay), "El texto elegido para la lista de miembros no es válido.");

        if (profile.DisplayName.Trim().Length > MaxDisplayName)
            Error(nameof(profile.DisplayName), $"El nombre visible admite como máximo {MaxDisplayName} caracteres.");

        CheckText(nameof(profile.Details), "Detalles", profile.Details);
        CheckText(nameof(profile.State), "Estado", profile.State);
        CheckData(nameof(profile.DisplayName), profile.DisplayName);
        CheckRotation(profile.Rotation);
        CheckLinkedText(nameof(profile.DetailsUrl), "de los detalles", profile.DetailsUrl, profile.Details);
        CheckLinkedText(nameof(profile.StateUrl), "del estado", profile.StateUrl, profile.State);

        if (profile.StatusDisplay == StatusDisplay.Details && IsBlank(profile.Details))
            Warn(nameof(profile.StatusDisplay), "La lista de miembros usa los detalles, pero están vacíos.");
        if (profile.StatusDisplay == StatusDisplay.State && IsBlank(profile.State))
            Warn(nameof(profile.StatusDisplay), "La lista de miembros usa el estado, pero está vacío.");

        CheckImage(nameof(profile.LargeImage), "grande", profile.LargeImage);
        CheckImage(nameof(profile.SmallImage), "pequeña", profile.SmallImage);
        CheckTimestamps(profile);
        CheckParty(profile);
        CheckButtons(profile.Buttons);
        return issues;

        void CheckText(string field, string label, string value)
        {
            var length = value.Trim().Length;
            if (length != 0 && length is (< MinText or > MaxText))
                Error(field, $"{label}: debe tener entre {MinText} y {MaxText} caracteres.");
            CheckData(field, value);
        }

        void CheckData(string field, string value)
        {
            if (TextTemplate.HasBadDate(value))
                Error(field, $"Escribe la fecha así: {{dias_hasta:31/12/{DateTime.Now.Year}}}.");
            else if (TextTemplate.FindUnknown(value) is { } unknown)
                Warn(field, $"{unknown} no es un dato conocido y se mostrará tal cual.");
        }

        void CheckRotation(ProfileRotation rotation)
        {
            if (rotation.IsUsed && rotation.Seconds < ProfileRotation.MinSeconds)
                Error(nameof(profile.Rotation), $"El cambio debe durar al menos {ProfileRotation.MinSeconds} segundos.");
            for (var i = 0; i < rotation.Details.Count; i++) CheckText($"{nameof(profile.Details)}.Rotation[{i}]", "Detalles", rotation.Details[i]);
            for (var i = 0; i < rotation.State.Count; i++) CheckText($"{nameof(profile.State)}.Rotation[{i}]", "Estado", rotation.State[i]);
            for (var i = 0; i < rotation.Images.Count; i++) CheckSource($"{nameof(profile.LargeImage)}.Rotation[{i}]", "grande", rotation.Images[i].Trim());
        }

        void CheckSource(string field, string label, string source)
        {
            if (source.Length > MaxImageSource)
                Error(field, $"La imagen {label} admite como máximo {MaxImageSource} caracteres.");
            if (source.Contains("://") && !IsWebUrl(source))
                Error(field, $"La URL de la imagen {label} debe empezar por http:// o https://.");
            else if (IsExpiringDiscordUrl(source))
                Warn(field, "Los enlaces a adjuntos de Discord caducan; usa otro alojamiento o súbela al portal.");
        }

        void CheckUrl(string field, string label, string value, int max)
        {
            CheckData(field, value);
            if (TextTemplate.HasBadUrl(value))
            {
                Error(field, $"Deja solo {TextTemplate.LinkTokens[0].Text} en el enlace {label}: ya es una dirección completa.");
                return;
            }
            var url = TextTemplate.GetSampleUrl(value.Trim());
            if (url.Length > max)
                Error(field, $"El enlace {label} admite como máximo {max} caracteres.");
            else if (!IsWebUrl(url))
                Error(field, url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? $"Completa el enlace {label}."
                    : $"El enlace {label} debe empezar por http:// o https://.");
        }

        void CheckLinkedText(string field, string label, string url, string text)
        {
            if (IsBlank(url)) return;
            CheckUrl(field, label, url, MaxLinkUrl);
            if (IsBlank(text))
                Warn(field, $"El enlace {label} no se verá porque el texto está vacío.");
        }

        void CheckImage(string field, string label, ProfileImage image)
        {
            var source = image.Source.Trim();
            CheckText($"{field}.Text", $"Texto de la imagen {label}", image.Text);
            if (!IsBlank(image.Url))
                CheckUrl($"{field}.Url", $"de la imagen {label}", image.Url, MaxLinkUrl);

            if (source.Length == 0)
            {
                if (!image.IsLive && (!IsBlank(image.Text) || !IsBlank(image.Url)))
                    Warn($"{field}.Source", $"El texto y el enlace no se verán sin una imagen {label}.");
                return;
            }

            CheckSource($"{field}.Source", label, source);
        }

        void CheckTimestamps(PresenceProfile p)
        {
            var t = p.Timestamps;
            if (!Enum.IsDefined(t.Mode))
                Error(nameof(p.Timestamps), "El modo de tiempo no es válido.");
            if (t.Mode == TimestampMode.Custom)
            {
                if (t.Start is null && t.End is null)
                    Error(nameof(p.Timestamps), "Indica una fecha de inicio, de fin o ambas.");
                if (t.Start <= DateTimeOffset.UnixEpoch || t.End <= DateTimeOffset.UnixEpoch)
                    Error(nameof(p.Timestamps), "Las fechas deben ser posteriores al 1 de enero de 1970.");
                if (t.Start >= t.End)
                    Error(nameof(p.Timestamps), "La fecha de fin debe ser posterior a la de inicio.");
            }
            if (t.Mode == TimestampMode.Song && p.Type is not (ActivityType.Listening or ActivityType.Watching))
                Warn(nameof(p.Timestamps), "Elige «Escuchando» en la actividad para que se vea como una barra de progreso.");
            else if (t.Mode != TimestampMode.Automatic && p.Type == ActivityType.Competing)
                Warn(nameof(p.Timestamps), "Es posible que Discord no muestre el tiempo con el tipo Compitiendo.");
        }

        void CheckParty(PresenceProfile p)
        {
            if (p.Party is not { } party) return;
            if (party.Size < 1 || party.Max < party.Size)
                Error(nameof(p.Party), "El grupo necesita al menos 1 persona y un máximo igual o mayor.");
            if (p.Type != ActivityType.Playing)
                Warn(nameof(p.Party), "Es posible que Discord solo muestre el grupo con el tipo Jugando.");
        }

        void CheckButtons(IReadOnlyList<ProfileButton> buttons)
        {
            if (buttons.Count > MaxButtons)
                Error(nameof(PresenceProfile.Buttons), $"Discord admite como máximo {MaxButtons} botones.");
            for (var i = 0; i < buttons.Count; i++)
            {
                var field = $"{nameof(PresenceProfile.Buttons)}[{i}]";
                CheckData($"{field}.Label", buttons[i].Label);
                // Con datos en vivo no se sabe cuánto ocupará; si no cabe, se recorta.
                if (buttons[i].Label.Trim().Length < 1 || buttons[i].Label.Trim().Length > MaxButtonLabel && !TextTemplate.HasTokens(buttons[i].Label))
                    Error($"{field}.Label", $"El texto del botón {i + 1} debe tener entre 1 y {MaxButtonLabel} caracteres.");
                CheckUrl($"{field}.Url", $"del botón {i + 1}", buttons[i].Url, MaxButtonUrl);
            }
        }
    }

    public static bool IsApplicationId(string value) =>
        value.Trim() is { Length: >= 17 and <= 20 } id && id.All(char.IsAsciiDigit);

    private static bool IsBlank(string value) => string.IsNullOrWhiteSpace(value);

    private static bool IsWebUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool IsExpiringDiscordUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Host is ("cdn.discordapp.com" or "media.discordapp.net")
        && uri.AbsolutePath.Contains("attachments/", StringComparison.Ordinal);
}
