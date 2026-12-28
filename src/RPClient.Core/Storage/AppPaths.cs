namespace RPClient.Core.Storage;

public sealed record AppPaths(string Root)
{
    public string Profiles => Path.Combine(Root, "profiles");
    public string Settings => Path.Combine(Root, "settings.json");

    /// <summary>Con la variable <c>RPCLIENT_DATA</c> se usa otra carpeta, para probar sin tocar los datos propios.</summary>
    public static AppPaths Default { get; } = new(Environment.GetEnvironmentVariable("RPCLIENT_DATA") is { Length: > 0 } folder
        ? Path.GetFullPath(folder)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RPClient"));
}
