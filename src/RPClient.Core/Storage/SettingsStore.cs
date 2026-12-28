using System.Text.Json;

namespace RPClient.Core.Storage;

/// <param name="BackupPath">Copia del archivo anterior, si estaba dañado y se han usado los valores por defecto.</param>
public sealed record SettingsLoadResult(AppSettings Settings, string? BackupPath);

public sealed class SettingsStore(string path)
{
    public SettingsLoadResult Load()
    {
        if (!File.Exists(path)) return new(new AppSettings(), null);
        try
        {
            var settings = JsonFile.Read<AppSettings>(path);
            if (settings.Applications.Any(a => a is null) || settings.PipeNumber is < 0 or > 9
                || settings.Rules.Any(r => r is null) || settings.HiddenPrograms.Any(p => p is null))
                throw new JsonException("La configuración contiene valores no válidos.");
            return new(settings, null);
        }
        catch (JsonException)
        {
            var backup = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            File.Copy(path, backup, overwrite: true);
            return new(new AppSettings(), backup);
        }
    }

    public void Save(AppSettings settings) => JsonFile.Write(path, settings);
}
