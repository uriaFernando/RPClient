namespace RPClient.Core.Storage;

public sealed record AppPaths(string Root)
{
    public string Profiles => Path.Combine(Root, "profiles");
    public string Settings => Path.Combine(Root, "settings.json");

    public static AppPaths Default { get; } =
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RPClient"));
}
