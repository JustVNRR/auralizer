using System.Numerics;
using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Application.Services;

/// <summary>
/// Résout la zone de scène (plateau d'orchestre) et le point d'écoute dans le public
/// pour les salles connues comme pour tout modèle .glb importé.
/// </summary>
public static class RoomStageResolver
{
    public static bool IsKnownSeededHall(string? roomName)
        => !string.IsNullOrWhiteSpace(roomName) &&
           TryGetKnownHallStage(roomName.Trim(), out _);

    public static RoomStageZone ResolveStage(
        string? roomName,
        BoundingBox3D roomBounds,
        AcousticRoomGeometry? geometry = null,
        IReadOnlyList<AcousticMaterial>? materials = null)
    {
        if (!string.IsNullOrWhiteSpace(roomName) &&
            TryGetKnownHallStage(roomName.Trim(), out RoomStageZone knownStage))
        {
            return knownStage;
        }

        if (geometry is not null &&
            TryDetectStageFromGeometry(geometry, materials) is { IsValid: true } detected)
        {
            return detected;
        }

        return InferDefaultStageFromBounds(roomBounds);
    }

    public static float SampleStageFloorY(VisualMeshData? mesh, float x, float z, float fallbackY)
    {
        if (mesh is null || mesh.SubMeshes.Count == 0)
        {
            return fallbackY;
        }

        float minY = fallbackY - 0.5f;
        float maxY = fallbackY + 1.85f;
        float bestY = float.NegativeInfinity;
        bool found = false;

        foreach (VisualSubMesh subMesh in mesh.SubMeshes)
        {
            ReadOnlySpan<float> verts = subMesh.InterleavedVertices.Span;
            ReadOnlySpan<uint> indices = subMesh.Indices.Span;
            int stride = VisualMeshData.VertexStrideFloats;
            int vertexCount = verts.Length / stride;

            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int i0 = (int)indices[i];
                int i1 = (int)indices[i + 1];
                int i2 = (int)indices[i + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 ||
                    i0 >= vertexCount || i1 >= vertexCount || i2 >= vertexCount)
                {
                    continue;
                }

                int o0 = i0 * stride;
                int o1 = i1 * stride;
                int o2 = i2 * stride;

                float x0 = verts[o0], y0 = verts[o0 + 1], z0 = verts[o0 + 2];
                float x1 = verts[o1], y1 = verts[o1 + 1], z1 = verts[o1 + 2];
                float x2 = verts[o2], y2 = verts[o2 + 1], z2 = verts[o2 + 2];

                float triMaxY = MathF.Max(y0, MathF.Max(y1, y2));
                float triMinY = MathF.Min(y0, MathF.Min(y1, y2));
                if (triMaxY < minY || triMinY > maxY)
                {
                    continue;
                }

                Vector3 e1 = new(x1 - x0, y1 - y0, z1 - z0);
                Vector3 e2 = new(x2 - x0, y2 - y0, z2 - z0);
                Vector3 cross = Vector3.Cross(e1, e2);
                float lenSq = cross.LengthSquared();
                if (lenSq <= 1e-10f)
                {
                    continue;
                }

                float ny = MathF.Abs(cross.Y) / MathF.Sqrt(lenSq);
                if (ny <= 0.35f)
                {
                    continue;
                }

                if (!TryComputeBarycentric2D(x, z, x0, z0, x1, z1, x2, z2, out float w, out float u, out float v))
                {
                    continue;
                }

                float hitY = (w * y0) + (u * y1) + (v * y2);
                if (hitY >= minY && hitY <= maxY && (!found || hitY > bestY))
                {
                    bestY = hitY;
                    found = true;
                }
            }
        }

        return found ? MathF.Round(bestY, 3) : fallbackY;
    }

    private static bool TryGetKnownHallStage(string name, out RoomStageZone stage)
    {
        if (string.Equals(name, "Musikverein", StringComparison.OrdinalIgnoreCase))
        {
            stage = new RoomStageZone(
                Center: new Vector3D(9.4f, 1.25f, -8.85f),
                WidthMeters: 12.4f,
                DepthMeters: 7.2f,
                ForwardToAudience: new Vector3D(1f, 0f, 0f),
                DefaultListenerPosition: new Vector3D(22.0f, 1.7f, -8.85f));
            return true;
        }

        if (string.Equals(name, "Pleyel", StringComparison.OrdinalIgnoreCase))
        {
            stage = new RoomStageZone(
                Center: new Vector3D(9.5f, 1.91f, 0f),
                WidthMeters: 15.0f,
                DepthMeters: 10.0f,
                ForwardToAudience: new Vector3D(1f, 0f, 0f),
                DefaultListenerPosition: new Vector3D(26.0f, 2.3f, 0f));
            return true;
        }

        if (string.Equals(name, "BeauxArts", StringComparison.OrdinalIgnoreCase))
        {
            stage = new RoomStageZone(
                Center: new Vector3D(10.5f, 0.95f, 0f),
                WidthMeters: 15.0f,
                DepthMeters: 8.0f,
                ForwardToAudience: new Vector3D(1f, 0f, 0f),
                DefaultListenerPosition: new Vector3D(24.0f, 1.6f, 0f));
            return true;
        }

        if (string.Equals(name, "Elmia", StringComparison.OrdinalIgnoreCase))
        {
            stage = new RoomStageZone(
                Center: new Vector3D(0f, 1.50f, -5.5f),
                WidthMeters: 16.0f,
                DepthMeters: 8.4f,
                ForwardToAudience: new Vector3D(0f, 0f, -1f),
                DefaultListenerPosition: new Vector3D(0f, 3.6f, -20.0f));
            return true;
        }

        if (string.Equals(name, "Amphitheater", StringComparison.OrdinalIgnoreCase))
        {
            stage = new RoomStageZone(
                Center: new Vector3D(0f, 0.00f, -1.75f),
                WidthMeters: 9.2f,
                DepthMeters: 2.8f,
                ForwardToAudience: new Vector3D(0f, 0f, -1f),
                DefaultListenerPosition: new Vector3D(0f, 2.5f, -8.5f));
            return true;
        }

        stage = default;
        return false;
    }

    private static RoomStageZone? TryDetectStageFromGeometry(
        AcousticRoomGeometry geometry,
        IReadOnlyList<AcousticMaterial>? materials)
    {
        BoundingBox3D bounds = geometry.Bounds;
        Vector3D size = bounds.Size;
        if (size.X < 3f || size.Y < 1.5f || size.Z < 3f)
        {
            return null;
        }

        Dictionary<int, float> absorptionById = [];
        if (materials is not null)
        {
            foreach (AcousticMaterial material in materials)
            {
                (float low, float mid, float high) = material.Absorption.ToThreeBandAbsorption();
                absorptionById[material.CatalogMaterialId] = (low + mid + high) / 3f;
            }
        }

        bool useXAxis = size.X > size.Z * 1.15f;
        float minAxis = useXAxis ? bounds.Min.X : bounds.Min.Z;
        float maxAxis = useXAxis ? bounds.Max.X : bounds.Max.Z;
        float axisLength = maxAxis - minAxis;
        float midAxis = 0.5f * (minAxis + maxAxis);
        float maxCandidateY = bounds.Min.Y + (size.Y * 0.40f);
        float baseFloorY = bounds.Min.Y < 0f && bounds.Max.Y > 3f ? 0f : bounds.Min.Y;

        EndScore lowEnd = new();
        EndScore highEnd = new();

        foreach (AcousticSurfaceData surface in geometry.Surfaces)
        {
            if (surface.AreaM2 < 12f || surface.Vertices.Count == 0 || MathF.Abs(surface.Normal.Y) < 0.80f)
            {
                continue;
            }

            BoundingBox3D sBounds = BoundingBox3D.FromPoints(surface.Vertices);
            float avgY = sBounds.Center.Y;
            if (avgY > maxCandidateY || avgY < baseFloorY - 0.35f)
            {
                continue;
            }

            // Écarter les sols enveloppants couvrant presque toute la longueur de la salle.
            float sAxisSpan = useXAxis ? sBounds.Size.X : sBounds.Size.Z;
            if (sAxisSpan > axisLength * 0.65f)
            {
                continue;
            }

            float pos = useXAxis ? sBounds.Center.X : sBounds.Center.Z;
            EndScore? target = pos < midAxis - (axisLength * 0.10f)
                ? lowEnd
                : pos > midAxis + (axisLength * 0.10f)
                    ? highEnd
                    : null;

            if (target is null)
            {
                continue;
            }

            float meanAlpha = absorptionById.TryGetValue(surface.CatalogMaterialId, out float a) ? a : 0.15f;
            float weight = surface.AreaM2;
            if (meanAlpha < 0.25f)
            {
                weight *= 1.5f;
            }
            else if (meanAlpha > 0.50f)
            {
                weight *= 0.25f;
            }

            float relHeight = avgY - baseFloorY;
            if (relHeight >= 0.2f && relHeight <= 2.5f)
            {
                weight *= 1.35f;
            }

            target.Add(weight, sBounds, useXAxis);
        }

        if (lowEnd.TotalWeight <= 0f && highEnd.TotalWeight <= 0f)
        {
            return null;
        }

        bool chooseLowEnd = lowEnd.TotalWeight >= highEnd.TotalWeight;
        EndScore winner = chooseLowEnd ? lowEnd : highEnd;

        Vector3D forwardToAudience = useXAxis
            ? new Vector3D(chooseLowEnd ? 1f : -1f, 0f, 0f)
            : new Vector3D(0f, 0f, chooseLowEnd ? 1f : -1f);

        float crossSpan = useXAxis ? size.Z : size.X;
        float depth = Math.Clamp(winner.AxisSpan, 2.2f, MathF.Min(11f, axisLength * 0.34f));
        float width = Math.Clamp(winner.CrossSpan, 3.0f, MathF.Min(18f, crossSpan * 0.85f));
        float stageCenterAxis = Math.Clamp(winner.WeightedAxisPos, minAxis + (depth * 0.5f) + 0.5f, maxAxis - (depth * 0.5f) - 0.5f);
        float stageY = winner.WeightedY;
        float stageCenterCross = useXAxis ? bounds.Center.Z : bounds.Center.X;

        Vector3D stageCenter = useXAxis
            ? new Vector3D(stageCenterAxis, stageY, stageCenterCross)
            : new Vector3D(stageCenterCross, stageY, stageCenterAxis);

        float audienceDist = MathF.Max(depth * 0.9f, axisLength * 0.32f);
        Vector3D listenerRaw = stageCenter + (forwardToAudience * audienceDist);
        float clampedListenerAxis = useXAxis
            ? Math.Clamp(listenerRaw.X, bounds.Min.X + 1.2f, bounds.Max.X - 1.2f)
            : Math.Clamp(listenerRaw.Z, bounds.Min.Z + 1.2f, bounds.Max.Z - 1.2f);
        float earY = Math.Clamp(baseFloorY + (size.Y > 8f ? 2.2f : 1.7f), bounds.Min.Y + 0.5f, bounds.Max.Y - 0.3f);

        Vector3D defaultListener = useXAxis
            ? new Vector3D(clampedListenerAxis, earY, stageCenterCross)
            : new Vector3D(stageCenterCross, earY, clampedListenerAxis);

        return new RoomStageZone(stageCenter, width, depth, forwardToAudience, defaultListener);
    }

    private static RoomStageZone InferDefaultStageFromBounds(BoundingBox3D bounds)
    {
        Vector3D size = bounds.Size;
        if (size.Length() <= 1e-3f)
        {
            return new RoomStageZone(
                Center: new Vector3D(0f, 0f, -4f),
                WidthMeters: 10f,
                DepthMeters: 5f,
                ForwardToAudience: new Vector3D(0f, 0f, 1f),
                DefaultListenerPosition: new Vector3D(0f, 1.7f, 2f));
        }

        float floorY = bounds.Min.Y < 0f && bounds.Max.Y > 3f ? 0f : bounds.Min.Y;
        bool useXAxis = size.X > size.Z * 1.15f;
        float axisLength = useXAxis ? size.X : size.Z;
        float crossSpan = useXAxis ? size.Z : size.X;

        float depth = Math.Clamp(axisLength * 0.28f, 2.2f, 9.5f);
        float width = Math.Clamp(crossSpan * 0.78f, 2.5f, 16.0f);

        // Par défaut, scène au bout "négatif/faible" de l'axe principal, tournée vers le centre.
        Vector3D forwardToAudience = useXAxis ? new Vector3D(1f, 0f, 0f) : new Vector3D(0f, 0f, 1f);
        float stageAxis = useXAxis
            ? bounds.Min.X + MathF.Min(axisLength * 0.22f, (depth * 0.5f) + 1.2f)
            : bounds.Min.Z + MathF.Min(axisLength * 0.22f, (depth * 0.5f) + 1.2f);
        float stageCross = useXAxis ? bounds.Center.Z : bounds.Center.X;

        Vector3D center = useXAxis
            ? new Vector3D(stageAxis, floorY, stageCross)
            : new Vector3D(stageCross, floorY, stageAxis);

        float listenerAxis = useXAxis
            ? Math.Clamp(bounds.Center.X + (axisLength * 0.15f), bounds.Min.X + 0.8f, bounds.Max.X - 0.8f)
            : Math.Clamp(bounds.Center.Z + (axisLength * 0.15f), bounds.Min.Z + 0.8f, bounds.Max.Z - 0.8f);
        float earY = Math.Clamp(floorY + (size.Y > 8f ? 2.2f : 1.7f), bounds.Min.Y + 0.4f, bounds.Max.Y - 0.3f);

        Vector3D defaultListener = useXAxis
            ? new Vector3D(listenerAxis, earY, stageCross)
            : new Vector3D(stageCross, earY, listenerAxis);

        return new RoomStageZone(center, width, depth, forwardToAudience, defaultListener);
    }

    private static bool TryComputeBarycentric2D(
        float px,
        float pz,
        float ax,
        float az,
        float bx,
        float bz,
        float cx,
        float cz,
        out float w,
        out float u,
        out float v)
    {
        float v0x = bx - ax;
        float v0z = bz - az;
        float v1x = cx - ax;
        float v1z = cz - az;
        float v2x = px - ax;
        float v2z = pz - az;

        float denom = (v0x * v1z) - (v1x * v0z);
        if (MathF.Abs(denom) <= 1e-8f)
        {
            w = u = v = 0f;
            return false;
        }

        float invDenom = 1f / denom;
        u = ((v2x * v1z) - (v1x * v2z)) * invDenom;
        v = ((v0x * v2z) - (v2x * v0z)) * invDenom;
        w = 1f - u - v;
        return u >= -1e-4f && v >= -1e-4f && w >= -1e-4f;
    }

    private sealed class EndScore
    {
        private float _weightedAxisSum;
        private float _weightedYSum;
        private float _weightedAxisSpanSum;
        private float _weightedCrossSpanSum;

        public float TotalWeight { get; private set; }

        public float WeightedAxisPos => TotalWeight > 0f ? _weightedAxisSum / TotalWeight : 0f;

        public float WeightedY => TotalWeight > 0f ? _weightedYSum / TotalWeight : 0f;

        public float AxisSpan => TotalWeight > 0f ? _weightedAxisSpanSum / TotalWeight : 0f;

        public float CrossSpan => TotalWeight > 0f ? _weightedCrossSpanSum / TotalWeight : 0f;

        public void Add(float weight, BoundingBox3D sBounds, bool useXAxis)
        {
            TotalWeight += weight;
            _weightedAxisSum += weight * (useXAxis ? sBounds.Center.X : sBounds.Center.Z);
            _weightedYSum += weight * sBounds.Center.Y;
            _weightedAxisSpanSum += weight * (useXAxis ? sBounds.Size.X : sBounds.Size.Z);
            _weightedCrossSpanSum += weight * (useXAxis ? sBounds.Size.Z : sBounds.Size.X);
        }
    }
}
