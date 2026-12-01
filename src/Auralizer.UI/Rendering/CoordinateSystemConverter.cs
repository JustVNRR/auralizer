using System.Numerics;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.UI.Rendering;

/// <summary>
/// Conversions de repères entre glTF 2.0 (Y-up droite), Blender (Z-up droite) et Steam Audio (Y-up droite).
/// </summary>
public static class CoordinateSystemConverter
{
    public static Transform3D ToSteamAudioTransform(Vector3 position, Vector3 forward, Vector3 up)
    {
        Vector3 safeForward = forward.LengthSquared() > 1e-8f
            ? Vector3.Normalize(forward)
            : new Vector3(0f, 0f, -1f);

        Vector3 right = Vector3.Cross(safeForward, up);
        if (right.LengthSquared() <= 1e-8f)
        {
            Vector3 fallbackUp = MathF.Abs(safeForward.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;
            right = Vector3.Cross(safeForward, fallbackUp);
        }

        right = Vector3.Normalize(right);
        Vector3 orthoUp = Vector3.Normalize(Vector3.Cross(right, safeForward));

        return new Transform3D(
            new Vector3D(position.X, position.Y, position.Z),
            new Vector3D(safeForward.X, safeForward.Y, safeForward.Z),
            new Vector3D(orthoUp.X, orthoUp.Y, orthoUp.Z));
    }

    public static Vector3D FromBlenderZUp(Vector3D blenderPoint)
        => new(blenderPoint.X, blenderPoint.Z, -blenderPoint.Y);

    public static Vector3D ToBlenderZUp(Vector3D scenePoint)
        => new(scenePoint.X, -scenePoint.Z, scenePoint.Y);

    public static (Vector3 Forward, Vector3 Right, Vector3 Up) ComputeBasisFromYawPitch(
        float yawRadians,
        float pitchRadians)
    {
        float clampedPitch = Math.Clamp(pitchRadians, -1.52f, 1.52f);
        float cosPitch = MathF.Cos(clampedPitch);
        float sinPitch = MathF.Sin(clampedPitch);
        float sinYaw = MathF.Sin(yawRadians);
        float cosYaw = MathF.Cos(yawRadians);

        Vector3 forward = Vector3.Normalize(new Vector3(
            -sinYaw * cosPitch,
            sinPitch,
            -cosYaw * cosPitch));

        Vector3 right = Vector3.Cross(forward, Vector3.UnitY);
        if (right.LengthSquared() <= 1e-8f)
        {
            right = Vector3.UnitX;
        }
        else
        {
            right = Vector3.Normalize(right);
        }

        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));
        return (forward, right, up);
    }
}
