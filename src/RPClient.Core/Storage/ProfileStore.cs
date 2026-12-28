using System.Text.Json;
using RPClient.Core.Profiles;

namespace RPClient.Core.Storage;

public sealed record ProfileLoadProblem(string Path, string Message);

public sealed record ProfileLoadResult(IReadOnlyList<PresenceProfile> Profiles, IReadOnlyList<ProfileLoadProblem> Problems);

/// <summary>Guarda cada perfil en su propio archivo JSON, con el mismo formato que se usa para exportar.</summary>
public sealed class ProfileStore(string directory)
{
    private const int CurrentSchema = 1;

    private sealed record ProfileFile(int SchemaVersion, PresenceProfile Profile);

    /// <summary>Carga todos los perfiles. Los archivos dañados se notifican y se dejan intactos.</summary>
    public ProfileLoadResult LoadAll()
    {
        var profiles = new Dictionary<Guid, PresenceProfile>();
        var problems = new List<ProfileLoadProblem>();
        if (!Directory.Exists(directory)) return new([], []);

        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var profile = ReadProfile(path);
                // Guardar escribe siempre en <id>.json, así que otro nombre indica una copia hecha a mano.
                if (!Path.GetFullPath(path).Equals(Path.GetFullPath(PathFor(profile.Id)), StringComparison.OrdinalIgnoreCase))
                    problems.Add(new(path, "El nombre del archivo no coincide con su perfil. Usa Importar para añadirlo."));
                else
                    profiles.Add(profile.Id, profile);
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problems.Add(new(path, e.Message));
            }
        }

        return new([.. profiles.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)], problems);
    }

    public void Save(PresenceProfile profile) => Export(profile, PathFor(profile.Id));

    public void Delete(Guid id)
    {
        if (Directory.Exists(directory)) File.Delete(PathFor(id));
    }

    public void Export(PresenceProfile profile, string path) =>
        JsonFile.Write(path, new ProfileFile(CurrentSchema, profile));

    /// <summary>Importa un perfil con un identificador nuevo, para no sobrescribir nunca uno existente.</summary>
    public PresenceProfile Import(string path)
    {
        var profile = ReadProfile(path) with { Id = Guid.NewGuid() };
        Save(profile);
        return profile;
    }

    private static PresenceProfile ReadProfile(string path)
    {
        var file = JsonFile.Read<ProfileFile>(path);
        if (file.SchemaVersion is < 1 or > CurrentSchema)
            throw new InvalidDataException($"Versión de perfil no compatible: {file.SchemaVersion}.");
        // RespectNullableAnnotations no comprueba los elementos de las listas.
        if (file.Profile.Buttons.Any(b => b is null))
            throw new JsonException("El perfil contiene un botón vacío.");
        var rotation = file.Profile.Rotation;
        if (rotation.Details.Concat(rotation.State).Concat(rotation.Images).Any(t => t is null))
            throw new JsonException("El perfil contiene una alternativa vacía.");
        return file.Profile;
    }

    private string PathFor(Guid id) => Path.Combine(directory, $"{id:N}.json");
}
