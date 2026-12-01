using Auralizer.Application.Scenes;

namespace Auralizer.Application.Ports;

public interface ISceneFileStore
{
    Task SaveAsync(string filePath, SceneDocument document, CancellationToken cancellationToken = default);

    Task<SceneDocument> LoadAsync(string filePath, CancellationToken cancellationToken = default);
}
