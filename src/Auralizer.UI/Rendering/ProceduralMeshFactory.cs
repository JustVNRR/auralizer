using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.UI.Rendering;

public enum InstrumentArchetype
{
    Generic = 0,
    Strings = 1,
    Brass = 2,
    Woodwind = 3,
    Percussion = 4,
    Voice = 5,
}

public static class ProceduralMeshFactory
{
    public static InstrumentArchetype InferArchetype(
        string? instrumentType,
        string? category,
        string? name)
    {
        string combined = $"{instrumentType} {category} {name}".ToUpperInvariant();

        if (combined.Contains("VOICE", StringComparison.Ordinal) ||
            combined.Contains("VOIX", StringComparison.Ordinal) ||
            combined.Contains("VOCAL", StringComparison.Ordinal) ||
            combined.Contains("SOPRANO", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Voice;
        }

        if (combined.Contains("VIOLIN", StringComparison.Ordinal) ||
            combined.Contains("VIOLON", StringComparison.Ordinal) ||
            combined.Contains("CELLO", StringComparison.Ordinal) ||
            combined.Contains("VIOLA", StringComparison.Ordinal) ||
            combined.Contains("BASS", StringComparison.Ordinal) ||
            combined.Contains("STRING", StringComparison.Ordinal) ||
            combined.Contains("CORDE", StringComparison.Ordinal) ||
            combined.Contains("HARP", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Strings;
        }

        if (combined.Contains("TRUMPET", StringComparison.Ordinal) ||
            combined.Contains("TROMP", StringComparison.Ordinal) ||
            combined.Contains("HORN", StringComparison.Ordinal) ||
            combined.Contains("COR", StringComparison.Ordinal) ||
            combined.Contains("TROMB", StringComparison.Ordinal) ||
            combined.Contains("TUBA", StringComparison.Ordinal) ||
            combined.Contains("BRASS", StringComparison.Ordinal) ||
            combined.Contains("CUIVRE", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Brass;
        }

        if (combined.Contains("FLUTE", StringComparison.Ordinal) ||
            combined.Contains("OBOE", StringComparison.Ordinal) ||
            combined.Contains("HAUTBOIS", StringComparison.Ordinal) ||
            combined.Contains("CLARINET", StringComparison.Ordinal) ||
            combined.Contains("BASSOON", StringComparison.Ordinal) ||
            combined.Contains("WOODWIND", StringComparison.Ordinal) ||
            combined.Contains("BOIS", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Woodwind;
        }

        if (combined.Contains("TIMP", StringComparison.Ordinal) ||
            combined.Contains("PERC", StringComparison.Ordinal) ||
            combined.Contains("DRUM", StringComparison.Ordinal) ||
            combined.Contains("CYMB", StringComparison.Ordinal))
        {
            return InstrumentArchetype.Percussion;
        }

        return InstrumentArchetype.Generic;
    }

    public static VisualMeshData CreateInstrumentMesh(InstrumentArchetype archetype)
    {
        MeshBuilder builder = new();

        switch (archetype)
        {
            case InstrumentArchetype.Strings:
                builder.AddBox(new Vector3(0f, 0.38f, 0f), new Vector3(0.32f, 0.44f, 0.10f), new Vector3(0.76f, 0.43f, 0.19f));
                builder.AddCylinder(new Vector3(0f, 0.60f, 0f), new Vector3(0f, 0.98f, 0f), 0.03f, 0.025f, 10, new Vector3(0.32f, 0.20f, 0.12f));
                builder.AddBox(new Vector3(0f, 0.08f, 0f), new Vector3(0.34f, 0.04f, 0.34f), new Vector3(0.28f, 0.30f, 0.34f));
                break;

            case InstrumentArchetype.Brass:
                builder.AddCylinder(new Vector3(0f, 0.35f, -0.15f), new Vector3(0f, 0.65f, 0.22f), 0.04f, 0.22f, 16, new Vector3(0.90f, 0.72f, 0.24f));
                builder.AddCylinder(new Vector3(0f, 0.22f, -0.05f), new Vector3(0f, 0.46f, -0.05f), 0.13f, 0.13f, 14, new Vector3(0.84f, 0.66f, 0.20f));
                builder.AddBox(new Vector3(0f, 0.04f, 0f), new Vector3(0.34f, 0.05f, 0.34f), new Vector3(0.26f, 0.28f, 0.32f));
                break;

            case InstrumentArchetype.Woodwind:
                builder.AddCylinder(new Vector3(0f, 0.12f, 0f), new Vector3(0f, 0.92f, 0.10f), 0.055f, 0.028f, 14, new Vector3(0.22f, 0.17f, 0.15f));
                builder.AddCylinder(new Vector3(0f, 0.18f, 0f), new Vector3(0f, 0.70f, 0.06f), 0.042f, 0.042f, 12, new Vector3(0.82f, 0.84f, 0.88f));
                builder.AddBox(new Vector3(0f, 0.04f, 0f), new Vector3(0.30f, 0.05f, 0.30f), new Vector3(0.25f, 0.28f, 0.32f));
                break;

            case InstrumentArchetype.Percussion:
                builder.AddCylinder(new Vector3(0f, 0.18f, 0f), new Vector3(0f, 0.62f, 0f), 0.26f, 0.36f, 18, new Vector3(0.76f, 0.46f, 0.24f));
                builder.AddCylinder(new Vector3(0f, 0.62f, 0f), new Vector3(0f, 0.67f, 0f), 0.37f, 0.37f, 18, new Vector3(0.92f, 0.89f, 0.80f));
                builder.AddBox(new Vector3(0f, 0.08f, 0f), new Vector3(0.46f, 0.06f, 0.46f), new Vector3(0.24f, 0.25f, 0.28f));
                break;

            case InstrumentArchetype.Voice:
                builder.AddCylinder(new Vector3(0f, 0.06f, 0f), new Vector3(0f, 0.72f, 0f), 0.025f, 0.025f, 10, new Vector3(0.22f, 0.24f, 0.28f));
                builder.AddCylinder(new Vector3(0f, 0.02f, 0f), new Vector3(0f, 0.06f, 0f), 0.18f, 0.16f, 14, new Vector3(0.26f, 0.28f, 0.32f));
                builder.AddSphere(new Vector3(0f, 0.80f, 0f), 0.11f, 14, 10, new Vector3(0.84f, 0.86f, 0.90f));
                break;

            default:
                builder.AddSphere(new Vector3(0f, 0.36f, 0f), 0.28f, 16, 12, new Vector3(0.32f, 0.66f, 0.92f));
                builder.AddBox(new Vector3(0f, 0.04f, 0f), new Vector3(0.34f, 0.06f, 0.34f), new Vector3(0.22f, 0.26f, 0.34f));
                break;
        }

        return builder.Build($"instrument_{archetype}");
    }

    public static VisualMeshData CreateListenerAvatarMesh()
    {
        MeshBuilder builder = new();
        // Tête binaurale (origine au niveau des oreilles Y = 0)
        builder.AddSphere(Vector3.Zero, 0.14f, 16, 12, new Vector3(0.88f, 0.76f, 0.66f));
        // Oreille gauche (-X) et oreille droite (+X)
        builder.AddSphere(new Vector3(-0.15f, 0f, 0f), 0.06f, 12, 8, new Vector3(0.20f, 0.65f, 0.95f));
        builder.AddSphere(new Vector3(0.15f, 0f, 0f), 0.06f, 12, 8, new Vector3(0.95f, 0.38f, 0.32f));
        // Indicateur avant (-Z = direction regard)
        builder.AddCylinder(new Vector3(0f, 0f, -0.14f), new Vector3(0f, 0f, -0.34f), 0.055f, 0.008f, 10, new Vector3(0.25f, 0.90f, 0.58f));
        // Torse léger en dessous des oreilles
        builder.AddCylinder(new Vector3(0f, -0.55f, 0f), new Vector3(0f, -0.15f, 0f), 0.16f, 0.11f, 12, new Vector3(0.24f, 0.34f, 0.48f));
        return builder.Build("listener_avatar");
    }

    public static float[] BuildMetricGridLines(BoundingBox3D bounds)
    {
        float extent = Math.Clamp(MathF.Ceiling(MathF.Max(bounds.Size.X, bounds.Size.Z) * 0.75f), 10f, 45f);
        int halfCount = (int)extent;
        float floorY = bounds.Size.Length() > 1e-3f ? bounds.Min.Y - 0.005f : 0f;

        List<float> lines = [];

        for (int i = -halfCount; i <= halfCount; i++)
        {
            bool isMajor = i % 5 == 0;
            Vector3 color = isMajor
                ? new Vector3(0.32f, 0.36f, 0.43f)
                : new Vector3(0.20f, 0.23f, 0.28f);

            AddLine(lines, new Vector3(i, floorY, -halfCount), new Vector3(i, floorY, halfCount), color);
            AddLine(lines, new Vector3(-halfCount, floorY, i), new Vector3(halfCount, floorY, i), color);
        }

        // Repère d'origine XYZ (1.5 m)
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(1.5f, floorY + 0.01f, 0f), new Vector3(0.95f, 0.25f, 0.25f));
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(0f, floorY + 1.51f, 0f), new Vector3(0.25f, 0.90f, 0.35f));
        AddLine(lines, new Vector3(0f, floorY + 0.01f, 0f), new Vector3(0f, floorY + 0.01f, 1.5f), new Vector3(0.25f, 0.55f, 0.98f));

        return [.. lines];
    }

    public static float[] BuildGizmoLines(Vector3 origin, float length = 1.25f, GizmoAxis highlightedAxis = GizmoAxis.None)
    {
        List<float> lines = [];

        Vector3 xColor = highlightedAxis == GizmoAxis.X ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.96f, 0.24f, 0.24f);
        Vector3 yColor = highlightedAxis == GizmoAxis.Y ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.22f, 0.92f, 0.36f);
        Vector3 zColor = highlightedAxis == GizmoAxis.Z ? new Vector3(1f, 0.85f, 0.2f) : new Vector3(0.28f, 0.62f, 1.0f);

        Vector3 xEnd = origin + (Vector3.UnitX * length);
        Vector3 yEnd = origin + (Vector3.UnitY * length);
        Vector3 zEnd = origin + (Vector3.UnitZ * length);

        AddLine(lines, origin, xEnd, xColor);
        AddLine(lines, xEnd, xEnd + new Vector3(-0.14f, 0.08f, 0f), xColor);
        AddLine(lines, xEnd, xEnd + new Vector3(-0.14f, -0.08f, 0f), xColor);

        AddLine(lines, origin, yEnd, yColor);
        AddLine(lines, yEnd, yEnd + new Vector3(0.08f, -0.14f, 0f), yColor);
        AddLine(lines, yEnd, yEnd + new Vector3(-0.08f, -0.14f, 0f), yColor);

        AddLine(lines, origin, zEnd, zColor);
        AddLine(lines, zEnd, zEnd + new Vector3(0f, 0.08f, -0.14f), zColor);
        AddLine(lines, zEnd, zEnd + new Vector3(0f, -0.08f, -0.14f), zColor);

        return [.. lines];
    }

    private static void AddLine(List<float> target, Vector3 start, Vector3 end, Vector3 color)
    {
        target.Add(start.X);
        target.Add(start.Y);
        target.Add(start.Z);
        target.Add(color.X);
        target.Add(color.Y);
        target.Add(color.Z);

        target.Add(end.X);
        target.Add(end.Y);
        target.Add(end.Z);
        target.Add(color.X);
        target.Add(color.Y);
        target.Add(color.Z);
    }

    private sealed class MeshBuilder
    {
        private readonly List<float> _vertices = [];
        private readonly List<uint> _indices = [];
        private readonly List<Vector3D> _points = [];

        public void AddBox(Vector3 center, Vector3 size, Vector3 color)
        {
            Vector3 h = size * 0.5f;
            Vector3 p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
            Vector3 p001 = center + new Vector3(-h.X, -h.Y, h.Z);
            Vector3 p010 = center + new Vector3(-h.X, h.Y, -h.Z);
            Vector3 p011 = center + new Vector3(-h.X, h.Y, h.Z);
            Vector3 p100 = center + new Vector3(h.X, -h.Y, -h.Z);
            Vector3 p101 = center + new Vector3(h.X, -h.Y, h.Z);
            Vector3 p110 = center + new Vector3(h.X, h.Y, -h.Z);
            Vector3 p111 = center + new Vector3(h.X, h.Y, h.Z);

            AddQuad(p001, p101, p111, p011, color); // +Z
            AddQuad(p100, p000, p010, p110, color); // -Z
            AddQuad(p101, p100, p110, p111, color); // +X
            AddQuad(p000, p001, p011, p010, color); // -X
            AddQuad(p011, p111, p110, p010, color); // +Y
            AddQuad(p000, p100, p101, p001, color); // -Y
        }

        public void AddCylinder(
            Vector3 start,
            Vector3 end,
            float radiusStart,
            float radiusEnd,
            int slices,
            Vector3 color)
        {
            Vector3 axis = end - start;
            float len = axis.Length();
            if (len < 1e-5f)
            {
                return;
            }

            Vector3 dir = axis / len;
            Vector3 upRef = MathF.Abs(dir.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 tangent = Vector3.Normalize(Vector3.Cross(upRef, dir));
            Vector3 bitangent = Vector3.Cross(dir, tangent);

            List<Vector3> ringStart = new(slices);
            List<Vector3> ringEnd = new(slices);

            for (int i = 0; i < slices; i++)
            {
                float angle = (2f * MathF.PI * i) / slices;
                Vector3 radial = (tangent * MathF.Cos(angle)) + (bitangent * MathF.Sin(angle));
                ringStart.Add(start + (radial * radiusStart));
                ringEnd.Add(end + (radial * radiusEnd));
            }

            for (int i = 0; i < slices; i++)
            {
                int next = (i + 1) % slices;
                AddQuad(ringStart[i], ringStart[next], ringEnd[next], ringEnd[i], color);
                AddTriangle(start, ringStart[next], ringStart[i], color);
                AddTriangle(end, ringEnd[i], ringEnd[next], color);
            }
        }

        public void AddSphere(Vector3 center, float radius, int slices, int stacks, Vector3 color)
        {
            for (int stack = 0; stack < stacks; stack++)
            {
                float phi0 = (MathF.PI * stack) / stacks;
                float phi1 = (MathF.PI * (stack + 1)) / stacks;

                for (int slice = 0; slice < slices; slice++)
                {
                    float theta0 = (2f * MathF.PI * slice) / slices;
                    float theta1 = (2f * MathF.PI * (slice + 1)) / slices;

                    Vector3 p00 = SpherePoint(center, radius, phi0, theta0);
                    Vector3 p10 = SpherePoint(center, radius, phi1, theta0);
                    Vector3 p11 = SpherePoint(center, radius, phi1, theta1);
                    Vector3 p01 = SpherePoint(center, radius, phi0, theta1);

                    if (stack == 0)
                    {
                        AddTriangle(p00, p10, p11, color);
                    }
                    else if (stack == stacks - 1)
                    {
                        AddTriangle(p00, p10, p01, color);
                    }
                    else
                    {
                        AddQuad(p00, p10, p11, p01, color);
                    }
                }
            }
        }

        public VisualMeshData Build(string name)
        {
            VisualSubMesh subMesh = new(
                name,
                _vertices.ToArray(),
                _indices.ToArray(),
                DoubleSided: true);
            BoundingBox3D bounds = BoundingBox3D.FromPoints(_points);
            return new VisualMeshData([subMesh], bounds);
        }

        private static Vector3 SpherePoint(Vector3 center, float radius, float phi, float theta)
        {
            float sinPhi = MathF.Sin(phi);
            return center + new Vector3(
                radius * sinPhi * MathF.Cos(theta),
                radius * MathF.Cos(phi),
                radius * sinPhi * MathF.Sin(theta));
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color)
        {
            AddTriangle(a, b, c, color);
            AddTriangle(a, c, d, color);
        }

        private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 color)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() <= 1e-12f)
            {
                return;
            }

            Vector3 normal = Vector3.Normalize(cross);
            uint baseIndex = (uint)(_vertices.Count / VisualMeshData.VertexStrideFloats);

            AppendVertex(a, normal, color);
            AppendVertex(b, normal, color);
            AppendVertex(c, normal, color);

            _indices.Add(baseIndex);
            _indices.Add(baseIndex + 1u);
            _indices.Add(baseIndex + 2u);
        }

        private void AppendVertex(Vector3 pos, Vector3 normal, Vector3 color)
        {
            _vertices.Add(pos.X);
            _vertices.Add(pos.Y);
            _vertices.Add(pos.Z);
            _vertices.Add(normal.X);
            _vertices.Add(normal.Y);
            _vertices.Add(normal.Z);
            _vertices.Add(color.X);
            _vertices.Add(color.Y);
            _vertices.Add(color.Z);
            _points.Add(new Vector3D(pos.X, pos.Y, pos.Z));
        }
    }
}
