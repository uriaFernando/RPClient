using RPClient.Core;
using RPClient.Core.Profiles;

namespace RPClient.App.ViewModels;

/// <param name="Progress">Entre 0 y 1 si Discord mostraría una barra; si no, null.</param>
public sealed record CardTimeText(string? Text, double? Progress = null);

/// <summary>Imita el texto de tiempo que Discord muestra en la tarjeta.</summary>
public static class CardTime
{
    public static CardTimeText Describe(PresenceProfile profile, DateTimeOffset now, DateTimeOffset? appliedAt, DateTimeOffset? connectedAt)
    {
        var t = profile.Timestamps;
        return t.Mode switch
        {
            TimestampMode.SinceApplied => new(Format(now - (appliedAt ?? now))),
            TimestampMode.SinceConnected => new(Format(now - (connectedAt ?? now))),
            TimestampMode.TimeOfDay => new(Format(now.TimeOfDay)),
            TimestampMode.Custom => DescribeCustom(profile.Type, t.Start, t.End, now),
            _ => new(null),
        };
    }

    private static CardTimeText DescribeCustom(ActivityType type, DateTimeOffset? start, DateTimeOffset? end, DateTimeOffset now)
    {
        if ((type is ActivityType.Listening or ActivityType.Watching) && start is { } from && end is { } to && to > from)
        {
            var total = to - from;
            var elapsed = Clamp(now - from, total);
            return new($"{Format(elapsed)} / {Format(total)}", elapsed / total);
        }
        if (end is not null) return new(string.Format(Texts.TimeLeft, Format(end.Value - now)));
        return new(start is null ? null : Format(now - start.Value));
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan max) =>
        value < TimeSpan.Zero ? TimeSpan.Zero : value > max ? max : value;

    private static string Format(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        var hours = (long)value.TotalHours;
        return hours > 0 ? $"{hours}:{value.Minutes:00}:{value.Seconds:00}" : $"{value.Minutes}:{value.Seconds:00}";
    }
}
