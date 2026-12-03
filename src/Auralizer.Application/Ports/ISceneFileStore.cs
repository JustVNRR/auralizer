using Auralizer.Application.Scenes;

namespace Auralizer.Application.Ports;

/// <summary>
/// Port de sérialisation et rechargement de scènes complètes au format .auralscene.json.
/// </summary>
public interface ISceneFileStore
{
    Task SaveAsync(string filePath, SceneDocument document, CancellationToken cancellationToken = default);

    Task<SceneDocument> LoadAsync(string filePath, CancellationToken cancellationToken = default);
}
