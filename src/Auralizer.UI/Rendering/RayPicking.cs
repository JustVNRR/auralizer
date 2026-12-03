using System.Numerics;

namespace Auralizer.UI.Rendering;

public readonly record struct Ray3D(Vector3 Origin, Vector3 Direction);

public enum GizmoAxis
{
    None = 0,
    X = 1,
    Y = 2,
    Z = 3,
}

public readonly record struct PickableSource(Guid PlacementId, Vector3 Position, float Radius);

/// <summary>
/// Calculs géométriques de sélection par lancer de rayon (sources, plancher et axes du gizmo XYZ).
/// </summary>
public static class RayPicking
{
    public static bool IntersectSphere(Ray3D ray, Vector3 center, float radius, out float distance)
    {
        distance = 0f;
        if (radius <= 0f)
        {
            return false;
        }

        Vector3 dir = ray.Direction.LengthSquared() > 1e-8f
            ? Vector3.Normalize(ray.Direction)
            : Vector3.UnitZ;

        Vector3 oc = ray.Origin - center;
        float b = Vector3.Dot(oc, dir);
        float c = Vector3.Dot(oc, oc) - (radius * radius);
        float discriminant = (b * b) - c;
        if (discriminant < 0f)
        {
            return false;
        }

        float sqrtDisc = MathF.Sqrt(discriminant);
        float tNear = -b - sqrtDisc;
        float tFar = -b + sqrtDisc;
        if (tFar < 0f)
        {
            return false;
        }

        distance = tNear >= 0f ? tNear : 0f;
        return true;
    }

    public static bool IntersectAabb(Ray3D ray, Vector3 min, Vector3 max, out float distance)
    {
        distance = 0f;
        Vector3 dir = ray.Direction;

        float tMin = 0f;
        float tMax = float.PositiveInfinity;

        for (int axis = 0; axis < 3; axis++)
        {
            float originComp = GetAxis(ray.Origin, axis);
            float dirComp = GetAxis(dir, axis);
            float minComp = GetAxis(min, axis);
            float maxComp = GetAxis(max, axis);

            if (MathF.Abs(dirComp) < 1e-7f)
            {
                if (originComp < minComp || originComp > maxComp)
                {
                    return false;
                }
            }
            else
            {
                float invD = 1f / dirComp;
                float t1 = (minComp - originComp) * invD;
                float t2 = (maxComp - originComp) * invD;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                }

                tMin = MathF.Max(tMin, t1);
                tMax = MathF.Min(tMax, t2);
                if (tMin > tMax)
                {
                    return false;
                }
            }
        }

        distance = tMin;
        return true;
    }

    public static bool IntersectPlaneY(Ray3D ray, float planeY, out Vector3 hitPoint)
    {
        hitPoint = Vector3.Zero;
        if (MathF.Abs(ray.Direction.Y) < 1e-6f)
        {
            return false;
        }

        float t = (planeY - ray.Origin.Y) / ray.Direction.Y;
        if (t < 0f || t > 500f)
        {
            return false;
        }

        hitPoint = ray.Origin + (ray.Direction * t);
        return true;
    }

    public static bool ProjectRayOntoAxis(
        Ray3D ray,
        Vector3 axisOrigin,
        Vector3 axisDirection,
        out float axisCoordinate)
    {
        return ProjectRayOntoAxisCore(ray, axisOrigin, axisDirection, out axisCoordinate, out _, out _);
    }

    public static Guid? PickSource(Ray3D ray, IEnumerable<PickableSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        Guid? closestId = null;
        float bestDistance = float.PositiveInfinity;

        foreach (PickableSource source in sources)
        {
            if (IntersectSphere(ray, source.Position, source.Radius, out float dist) && dist < bestDistance)
            {
                bestDistance = dist;
                closestId = source.PlacementId;
            }
        }

        return closestId;
    }

    public static GizmoAxis PickGizmoAxis(
        Ray3D ray,
        Vector3 gizmoOrigin,
        float axisLength = 1.25f,
        float hitRadius = 0.18f)
    {
        GizmoAxis bestAxis = GizmoAxis.None;
        float bestPerpDist = hitRadius;

        EvaluateAxis(ray, gizmoOrigin, Vector3.UnitX, GizmoAxis.X, axisLength, ref bestAxis, ref bestPerpDist);
        EvaluateAxis(ray, gizmoOrigin, Vector3.UnitY, GizmoAxis.Y, axisLength, ref bestAxis, ref bestPerpDist);
        EvaluateAxis(ray, gizmoOrigin, Vector3.UnitZ, GizmoAxis.Z, axisLength, ref bestAxis, ref bestPerpDist);

        return bestAxis;
    }

    private static void EvaluateAxis(
        Ray3D ray,
        Vector3 gizmoOrigin,
        Vector3 axisDirection,
        GizmoAxis candidateAxis,
        float axisLength,
        ref GizmoAxis bestAxis,
        ref float bestPerpDist)
    {
        if (!ProjectRayOntoAxisCore(
                ray,
                gizmoOrigin,
                axisDirection,
                out float axisCoord,
                out float rayT,
                out float perpDist))
        {
            return;
        }

        if (rayT >= 0f && axisCoord >= 0.08f && axisCoord <= axisLength + 0.15f && perpDist < bestPerpDist)
        {
            bestPerpDist = perpDist;
            bestAxis = candidateAxis;
        }
    }

    private static bool ProjectRayOntoAxisCore(
        Ray3D ray,
        Vector3 axisOrigin,
        Vector3 axisDirection,
        out float axisCoordinate,
        out float rayT,
        out float perpDistance)
    {
        axisCoordinate = 0f;
        rayT = 0f;
        perpDistance = float.PositiveInfinity;

        Vector3 u = axisDirection.LengthSquared() > 1e-8f
            ? Vector3.Normalize(axisDirection)
            : Vector3.UnitX;
        Vector3 v = ray.Direction.LengthSquared() > 1e-8f
            ? Vector3.Normalize(ray.Direction)
            : Vector3.UnitZ;

        Vector3 w0 = axisOrigin - ray.Origin;
        float a = Vector3.Dot(u, u);
        float b = Vector3.Dot(u, v);
        float c = Vector3.Dot(v, v);
        float d = Vector3.Dot(u, w0);
        float e = Vector3.Dot(v, w0);

        float denom = (a * c) - (b * b);
        if (denom < 1e-5f)
        {
            return false;
        }

        axisCoordinate = ((b * e) - (c * d)) / denom;
        rayT = ((a * e) - (b * d)) / denom;
        if (rayT < 0f)
        {
            return false;
        }

        Vector3 pAxis = axisOrigin + (u * axisCoordinate);
        Vector3 pRay = ray.Origin + (v * rayT);
        perpDistance = Vector3.Distance(pAxis, pRay);
        return true;
    }

    private static float GetAxis(Vector3 v, int axis) => axis switch
    {
        0 => v.X,
        1 => v.Y,
        _ => v.Z,
    };
}
