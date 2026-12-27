using System.Text.Json.Nodes;
using RPClient.Core.Activities;

namespace RPClient.Discord;

/// <summary>Traduce una actividad al formato de SET_ACTIVITY, omitiendo todo lo que esté vacío.</summary>
public static class ActivityJson
{
    public static JsonObject Create(Activity activity)
    {
        var json = new JsonObject
        {
            ["type"] = (int)activity.Type,
            ["status_display_type"] = (int)activity.StatusDisplay,
            ["instance"] = false,
        };
        Add(json, "name", activity.Name);
        Add(json, "details", activity.Details);
        Add(json, "details_url", activity.DetailsUrl);
        Add(json, "state", activity.State);
        Add(json, "state_url", activity.StateUrl);

        var timestamps = new JsonObject();
        if (activity.Start is { } start) timestamps["start"] = start.ToUnixTimeMilliseconds();
        if (activity.End is { } end) timestamps["end"] = end.ToUnixTimeMilliseconds();
        AddIfAny(json, "timestamps", timestamps);

        var assets = new JsonObject();
        AddImage(assets, "large", activity.LargeImage);
        AddImage(assets, "small", activity.SmallImage);
        AddIfAny(json, "assets", assets);

        if (activity.Party is { } party)
            json["party"] = new JsonObject { ["id"] = activity.PartyId, ["size"] = new JsonArray(party.Size, party.Max) };

        if (activity.Buttons.Count > 0)
            json["buttons"] = new JsonArray([.. activity.Buttons.Select(b => new JsonObject { ["label"] = b.Label, ["url"] = b.Url })]);

        return json;
    }

    private static void AddImage(JsonObject assets, string size, ActivityImage? image)
    {
        if (image is null) return;
        assets[$"{size}_image"] = image.Source;
        Add(assets, $"{size}_text", image.Text);
        Add(assets, $"{size}_url", image.Url);
    }

    private static void Add(JsonObject json, string key, string? value)
    {
        if (value is not null) json[key] = value;
    }

    private static void AddIfAny(JsonObject json, string key, JsonObject value)
    {
        if (value.Count > 0) json[key] = value;
    }
}
