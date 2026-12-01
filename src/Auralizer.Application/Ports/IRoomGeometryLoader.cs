using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;

namespace Auralizer.Application.Ports;

public interface IRoomGeometryLoader
{
    IReadOnlyList<AcousticMaterial> LoadMaterialCatalog(string materialsGlbPath);

    AcousticRoomGeometry LoadRoomGeometry(string roomGlbPath);
}
