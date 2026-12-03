using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

/// <summary>
/// Port d'extraction de géométrie acoustique et de catalogue matériaux depuis les fichiers glTF 2.0 (.glb).
/// </summary>
public interface IRoomGeometryLoader
{
    IReadOnlyList<AcousticMaterial> LoadMaterialCatalog(string materialsGlbPath);

    AcousticRoomGeometry LoadRoomGeometry(string roomGlbPath);
}
