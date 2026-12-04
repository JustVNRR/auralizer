using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using SharpGLTF.Schema2;

namespace Auralizer.Infrastructure.Assets;

public sealed class SharpGltfRoomGeometryLoader : IRoomGeometryLoader
{
    public IReadOnlyList<AcousticMaterial> LoadMaterialCatalog(string materialsGlbPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(materialsGlbPath);
        if (!File.Exists(materialsGlbPath))
        {
            throw new FileNotFoundException("Catalogue de matériaux introuvable.", materialsGlbPath);
        }

        ModelRoot model = ModelRoot.Load(materialsGlbPath);
        List<AcousticMaterial> results = [];

        foreach (Material material in model.LogicalMaterials)
        {
            JsonObject? extras = material.Extras as JsonObject;
            int materialId = TryGetInt(extras, "material_id") ?? (results.Count + 1);
            if (materialId <= 0)
            {
                continue;
            }

            AcousticSpectrum absorption = TryGetSpectrum(extras, "absorption_amplitude")
                ?? AcousticSpectrum.Uniform(0.15f);
            AcousticSpectrum scattering = TryGetSpectrum(extras, "scattering_coefficient")
                ?? AcousticSpectrum.Uniform(0.10f);

            string name = !string.IsNullOrWhiteSpace(material.Name)
                ? material.Name
                : string.Format(CultureInfo.InvariantCulture, "MAT_{0:D3}", materialId);

            string? colorHex = ExtractColorHex(material);
            results.Add(new AcousticMaterial(
                Guid.NewGuid(),
                materialId,
                name,
                absorption,
                scattering,
                transmission: 0.05f,
                colorHex: colorHex));
        }

        return results;
    }

    public AcousticRoomGeometry LoadRoomGeometry(string roomGlbPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomGlbPath);
        if (!File.Exists(roomGlbPath))
        {
            throw new FileNotFoundException("Fichier GLB de salle introuvable.", roomGlbPath);
        }

        ModelRoot model = ModelRoot.Load(roomGlbPath);

        int? catalogRoomId = null;
        string roomName = Path.GetFileNameWithoutExtension(roomGlbPath);
        List<AcousticSurfaceData> surfaces = [];
        List<Vector3D> allPoints = [];

        float totalArea = 0f;
        double signedVolumeSum = 0d;

        foreach (Node node in model.LogicalNodes)
        {
            JsonObject? extras = node.Extras as JsonObject;
            if (extras is not null)
            {
                if (catalogRoomId is null && TryGetInt(extras, "room_id") is int rid && rid > 0)
                {
                    catalogRoomId = rid;
                }

                if (TryGetString(extras, "room_name") is string rname && !string.IsNullOrWhiteSpace(rname))
                {
                    roomName = rname;
                }
            }

            if (node.Mesh is null)
            {
                continue;
            }

            int surfaceId = TryGetInt(extras, "surface_id") ?? (surfaces.Count + 1);
            int nodeMaterialId = TryGetInt(extras, "material_id") ?? 0;
            Vector3D declaredNormal = TryGetVector3(extras, "normal") ?? Vector3D.UnitY;

            Matrix4x4 worldMatrix = node.WorldMatrix;

            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                var posAccessor = primitive.GetVertexAccessor("POSITION");
                if (posAccessor is null)
                {
                    continue;
                }

                var rawPositions = posAccessor.AsVector3Array();
                if (rawPositions.Count == 0)
                {
                    continue;
                }

                List<Vector3D> vertices = new(rawPositions.Count);
                foreach (Vector3 raw in rawPositions)
                {
                    Vector3 transformed = Vector3.Transform(raw, worldMatrix);
                    Vector3D v = new(transformed.X, transformed.Y, transformed.Z);
                    vertices.Add(v);
                    allPoints.Add(v);
                }

                List<int> indices = [];
                float surfaceArea = 0f;
                foreach ((int a, int b, int c) in primitive.GetTriangleIndices())
                {
                    if (a < 0 || b < 0 || c < 0 ||
                        a >= vertices.Count || b >= vertices.Count || c >= vertices.Count)
                    {
                        continue;
                    }

                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);

                    Vector3D va = vertices[a];
                    Vector3D vb = vertices[b];
                    Vector3D vc = vertices[c];

                    Vector3D cross = Vector3D.Cross(vb - va, vc - va);
                    surfaceArea += 0.5f * cross.Length();
                    signedVolumeSum += Vector3D.Dot(va, Vector3D.Cross(vb, vc)) / 6.0d;
                }

                int materialId = nodeMaterialId > 0
                    ? nodeMaterialId
                    : TryGetInt(primitive.Material?.Extras as JsonObject, "material_id") ?? 1;

                string surfaceName = !string.IsNullOrWhiteSpace(node.Name)
                    ? node.Name
                    : string.Format(CultureInfo.InvariantCulture, "surface_{0}", surfaceId);

                totalArea += surfaceArea;
                surfaces.Add(new AcousticSurfaceData(
                    surfaceId,
                    surfaceName,
                    materialId,
                    declaredNormal,
                    vertices,
                    indices,
                    surfaceArea));
            }
        }

        BoundingBox3D bounds = BoundingBox3D.FromPoints(allPoints);
        float signedVolume = (float)Math.Abs(signedVolumeSum);
        float approximateVolume = signedVolume >= bounds.BoxVolume * 0.40f && signedVolume <= bounds.BoxVolume * 1.15f
            ? signedVolume
            : (bounds.BoxVolume > 1e-2f ? bounds.BoxVolume * 0.75f : signedVolume);

        return new AcousticRoomGeometry(
            catalogRoomId,
            roomName,
            surfaces,
            bounds,
            totalArea,
            approximateVolume);
    }

    private static int? TryGetInt(JsonObject? obj, string key)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out JsonNode? node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value && value.TryGetValue<int>(out int result))
        {
            return result;
        }

        return null;
    }

    private static string? TryGetString(JsonObject? obj, string key)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out JsonNode? node) || node is null)
        {
            return null;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out string? result))
        {
            return result;
        }

        return null;
    }

    private static Vector3D? TryGetVector3(JsonObject? obj, string key)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out JsonNode? node) || node is not JsonArray arr || arr.Count < 3)
        {
            return null;
        }

        if (arr[0] is JsonValue x && x.TryGetValue<float>(out float vx) &&
            arr[1] is JsonValue y && y.TryGetValue<float>(out float vy) &&
            arr[2] is JsonValue z && z.TryGetValue<float>(out float vz))
        {
            return new Vector3D(vx, vy, vz);
        }

        return null;
    }

    private static AcousticSpectrum? TryGetSpectrum(JsonObject? obj, string key)
    {
        if (obj is null || !obj.TryGetPropertyValue(key, out JsonNode? node) ||
            node is not JsonArray arr || arr.Count < AcousticSpectrum.BandCount)
        {
            return null;
        }

        float[] values = new float[AcousticSpectrum.BandCount];
        for (int i = 0; i < AcousticSpectrum.BandCount; i++)
        {
            if (arr[i] is JsonValue v && v.TryGetValue<float>(out float f))
            {
                values[i] = f;
            }
        }

        return AcousticSpectrum.FromValues(values);
    }

    private static string? ExtractColorHex(Material material)
    {
        var channel = material.FindChannel("BaseColor");
        if (channel is null)
        {
            return null;
        }

        Vector4 color = channel.Value.Color;
        byte r = (byte)Math.Clamp((int)MathF.Round(color.X * 255f), 0, 255);
        byte g = (byte)Math.Clamp((int)MathF.Round(color.Y * 255f), 0, 255);
        byte b = (byte)Math.Clamp((int)MathF.Round(color.Z * 255f), 0, 255);
        return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", r, g, b);
    }
}
