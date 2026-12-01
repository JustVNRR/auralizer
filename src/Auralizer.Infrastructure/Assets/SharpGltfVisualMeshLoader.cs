using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;
using SharpGLTF.Memory;
using SharpGLTF.Schema2;

namespace Auralizer.Infrastructure.Assets;

public sealed class SharpGltfVisualMeshLoader : IVisualMeshLoader
{
    private static readonly Vector3[] ArchitecturalPalette =
    [
        new(0.66f, 0.70f, 0.76f),
        new(0.75f, 0.67f, 0.56f),
        new(0.54f, 0.63f, 0.72f),
        new(0.70f, 0.60f, 0.52f),
        new(0.58f, 0.66f, 0.60f),
        new(0.68f, 0.64f, 0.74f),
    ];

    public VisualMeshData LoadMesh(
        string glbPath,
        IReadOnlyDictionary<int, string>? materialColorHexById = null,
        bool normalizeToUnitHeight = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(glbPath);
        if (!File.Exists(glbPath))
        {
            throw new FileNotFoundException("Fichier GLB visuel introuvable.", glbPath);
        }

        ModelRoot model = ModelRoot.Load(glbPath);
        List<RawSubMesh> rawSubMeshes = [];
        List<Vector3D> allPoints = [];

        int colorPaletteCursor = 0;

        foreach (Node node in model.LogicalNodes)
        {
            if (node.Mesh is null)
            {
                continue;
            }

            JsonObject? nodeExtras = node.Extras as JsonObject;
            int nodeMaterialId = TryGetInt(nodeExtras, "material_id") ?? 0;

            Matrix4x4 worldMatrix = node.WorldMatrix;
            Matrix4x4 normalMatrix = Matrix4x4.Invert(worldMatrix, out Matrix4x4 inverted)
                ? Matrix4x4.Transpose(inverted)
                : Matrix4x4.Identity;

            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                Accessor? posAccessor = primitive.GetVertexAccessor("POSITION");
                if (posAccessor is null)
                {
                    continue;
                }

                IList<Vector3> rawPositions = posAccessor.AsVector3Array();
                if (rawPositions.Count == 0)
                {
                    continue;
                }

                Accessor? normalAccessor = primitive.GetVertexAccessor("NORMAL");
                IList<Vector3>? rawNormals = normalAccessor?.AsVector3Array();

                Vector3 color = ResolveColor(
                    nodeMaterialId,
                    primitive.Material,
                    materialColorHexById,
                    ref colorPaletteCursor);

                bool doubleSided = primitive.Material?.DoubleSided ?? true;
                string subMeshName = !string.IsNullOrWhiteSpace(node.Name)
                    ? node.Name
                    : $"mesh_{rawSubMeshes.Count + 1}";

                if (rawNormals is not null && rawNormals.Count == rawPositions.Count)
                {
                    float[] vertices = new float[rawPositions.Count * VisualMeshData.VertexStrideFloats];
                    for (int i = 0; i < rawPositions.Count; i++)
                    {
                        Vector3 pos = Vector3.Transform(rawPositions[i], worldMatrix);
                        Vector3 nrm = Vector3.TransformNormal(rawNormals[i], normalMatrix);
                        if (nrm.LengthSquared() > 1e-8f)
                        {
                            nrm = Vector3.Normalize(nrm);
                        }
                        else
                        {
                            nrm = Vector3.UnitY;
                        }

                        WriteVertex(vertices, i, pos, nrm, color);
                        allPoints.Add(new Vector3D(pos.X, pos.Y, pos.Z));
                    }

                    List<uint> indices = [];
                    foreach ((int a, int b, int c) in primitive.GetTriangleIndices())
                    {
                        if (a >= 0 && b >= 0 && c >= 0 &&
                            a < rawPositions.Count && b < rawPositions.Count && c < rawPositions.Count)
                        {
                            indices.Add((uint)a);
                            indices.Add((uint)b);
                            indices.Add((uint)c);
                        }
                    }

                    if (indices.Count >= 3)
                    {
                        rawSubMeshes.Add(new RawSubMesh(subMeshName, vertices, [.. indices], doubleSided));
                    }
                }
                else
                {
                    List<float> vertices = [];
                    List<uint> indices = [];

                    foreach ((int a, int b, int c) in primitive.GetTriangleIndices())
                    {
                        if (a < 0 || b < 0 || c < 0 ||
                            a >= rawPositions.Count || b >= rawPositions.Count || c >= rawPositions.Count)
                        {
                            continue;
                        }

                        Vector3 pa = Vector3.Transform(rawPositions[a], worldMatrix);
                        Vector3 pb = Vector3.Transform(rawPositions[b], worldMatrix);
                        Vector3 pc = Vector3.Transform(rawPositions[c], worldMatrix);

                        Vector3 edge1 = pb - pa;
                        Vector3 edge2 = pc - pa;
                        Vector3 cross = Vector3.Cross(edge1, edge2);
                        Vector3 faceNormal = cross.LengthSquared() > 1e-10f
                            ? Vector3.Normalize(cross)
                            : Vector3.UnitY;

                        uint baseIdx = (uint)(vertices.Count / VisualMeshData.VertexStrideFloats);
                        AppendVertex(vertices, pa, faceNormal, color);
                        AppendVertex(vertices, pb, faceNormal, color);
                        AppendVertex(vertices, pc, faceNormal, color);

                        indices.Add(baseIdx);
                        indices.Add(baseIdx + 1u);
                        indices.Add(baseIdx + 2u);

                        allPoints.Add(new Vector3D(pa.X, pa.Y, pa.Z));
                        allPoints.Add(new Vector3D(pb.X, pb.Y, pb.Z));
                        allPoints.Add(new Vector3D(pc.X, pc.Y, pc.Z));
                    }

                    if (indices.Count >= 3)
                    {
                        rawSubMeshes.Add(new RawSubMesh(subMeshName, [.. vertices], [.. indices], doubleSided));
                    }
                }
            }
        }

        BoundingBox3D bounds = BoundingBox3D.FromPoints(allPoints);

        if (normalizeToUnitHeight && rawSubMeshes.Count > 0 && allPoints.Count > 0)
        {
            const float targetHeightMeters = 0.9f;
            float currentHeight = bounds.Size.Y;
            float maxExtent = MathF.Max(bounds.Size.X, MathF.Max(bounds.Size.Y, bounds.Size.Z));
            float referenceExtent = currentHeight > 1e-4f ? currentHeight : maxExtent;
            float scale = referenceExtent > 1e-4f ? targetHeightMeters / referenceExtent : 1f;

            float centerX = bounds.Center.X;
            float minY = bounds.Min.Y;
            float centerZ = bounds.Center.Z;

            List<Vector3D> normalizedPoints = new(allPoints.Count);
            foreach (RawSubMesh subMesh in rawSubMeshes)
            {
                float[] v = subMesh.Vertices;
                for (int i = 0; i < v.Length; i += VisualMeshData.VertexStrideFloats)
                {
                    float nx = (v[i] - centerX) * scale;
                    float ny = (v[i + 1] - minY) * scale;
                    float nz = (v[i + 2] - centerZ) * scale;
                    v[i] = nx;
                    v[i + 1] = ny;
                    v[i + 2] = nz;
                    normalizedPoints.Add(new Vector3D(nx, ny, nz));
                }
            }

            bounds = BoundingBox3D.FromPoints(normalizedPoints);
        }

        List<VisualSubMesh> subMeshes = new(rawSubMeshes.Count);
        foreach (RawSubMesh raw in rawSubMeshes)
        {
            subMeshes.Add(new VisualSubMesh(raw.Name, raw.Vertices, raw.Indices, raw.DoubleSided));
        }

        return new VisualMeshData(subMeshes, bounds);
    }

    private static Vector3 ResolveColor(
        int nodeMaterialId,
        Material? material,
        IReadOnlyDictionary<int, string>? materialColorHexById,
        ref int paletteCursor)
    {
        int effectiveMaterialId = nodeMaterialId > 0
            ? nodeMaterialId
            : TryGetInt(material?.Extras as JsonObject, "material_id") ?? 0;

        if (effectiveMaterialId > 0 &&
            materialColorHexById is not null &&
            materialColorHexById.TryGetValue(effectiveMaterialId, out string? hex) &&
            TryParseHexColor(hex, out Vector3 catalogRgb))
        {
            return catalogRgb;
        }

        MaterialChannel? channel = material?.FindChannel("BaseColor");
        if (channel is not null)
        {
            Vector4 c = channel.Value.Color;
            bool isDefaultPureWhite = c.X > 0.99f && c.Y > 0.99f && c.Z > 0.99f;
            if (!isDefaultPureWhite)
            {
                return new Vector3(
                    Math.Clamp(c.X, 0.05f, 0.98f),
                    Math.Clamp(c.Y, 0.05f, 0.98f),
                    Math.Clamp(c.Z, 0.05f, 0.98f));
            }
        }

        Vector3 paletteColor = ArchitecturalPalette[paletteCursor % ArchitecturalPalette.Length];
        paletteCursor++;
        return paletteColor;
    }

    private static bool TryParseHexColor(string? hex, out Vector3 rgb)
    {
        rgb = Vector3.Zero;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.StartsWith('#'))
        {
            span = span[1..];
        }

        if (span.Length != 6)
        {
            return false;
        }

        if (byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(span.Slice(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(span.Slice(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            rgb = new Vector3(r / 255f, g / 255f, b / 255f);
            return true;
        }

        return false;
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

    private static void WriteVertex(float[] target, int vertexIndex, Vector3 pos, Vector3 normal, Vector3 color)
    {
        int offset = vertexIndex * VisualMeshData.VertexStrideFloats;
        target[offset] = pos.X;
        target[offset + 1] = pos.Y;
        target[offset + 2] = pos.Z;
        target[offset + 3] = normal.X;
        target[offset + 4] = normal.Y;
        target[offset + 5] = normal.Z;
        target[offset + 6] = color.X;
        target[offset + 7] = color.Y;
        target[offset + 8] = color.Z;
    }

    private static void AppendVertex(List<float> target, Vector3 pos, Vector3 normal, Vector3 color)
    {
        target.Add(pos.X);
        target.Add(pos.Y);
        target.Add(pos.Z);
        target.Add(normal.X);
        target.Add(normal.Y);
        target.Add(normal.Z);
        target.Add(color.X);
        target.Add(color.Y);
        target.Add(color.Z);
    }

    private sealed record RawSubMesh(string Name, float[] Vertices, uint[] Indices, bool DoubleSided);
}
