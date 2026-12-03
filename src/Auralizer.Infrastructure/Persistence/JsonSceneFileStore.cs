using System.Text.Json;
using System.Text.Json.Serialization;
using Auralizer.Application.Ports;
using Auralizer.Application.Scenes;

namespace Auralizer.Infrastructure.Persistence;

/// <summary>
/// Adaptateur JSON assurant l'enregistrement et le rechargement des documents <see cref="SceneDocument"/>.
/// </summary>
public sealed class JsonSceneFileStore : ISceneFileStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public async Task SaveAsync(
        string filePath,
        SceneDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(document);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using FileStream stream = File.Create(filePath);
        await JsonSerializer.SerializeAsync(stream, document, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SceneDocument> LoadAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Fichier de scène introuvable.", filePath);
        }

        await using FileStream stream = File.OpenRead(filePath);
        SceneDocument? document = await JsonSerializer
            .DeserializeAsync<SceneDocument>(stream, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        if (document is null || document.SchemaVersion < 1 || document.Sources is null)
        {
            throw new InvalidDataException("Le fichier .auralscene.json est invalide ou incomplet.");
        }

        return document;
    }
}
