using System.Numerics;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.UI.Rendering;

public enum CameraMode
{
    FirstPerson = 0,
    Orbit = 1,
}

/// <summary>
/// Gère les caméras 1re personne (aux oreilles de l'auditeur) et Orbite (surplomb 3e personne borné dans la salle), ainsi que le ray casting écran.
/// </summary>
public sealed class CameraController
{
    public const float MinPitchRadians = -1.48f;
    public const float MaxPitchRadians = 1.48f;
    public const float MinOrbitDistance = 0.5f;
    public const float MaxOrbitDistance = 180f;

    public CameraMode Mode { get; set; } = CameraMode.FirstPerson;

    public Vector3 ListenerPosition { get; set; } = new(0f, 1.7f, 3f);

    public float YawRadians { get; set; }

    public float PitchRadians { get; set; }

    public Vector3 OrbitTarget { get; set; } = new(0f, 1.2f, 0f);

    public float OrbitDistance { get; set; } = 12f;

    public float OrbitYawRadians { get; set; } = 0.45f;

    public float OrbitPitchRadians { get; set; } = -0.35f;

    public float MoveSpeedMetersPerSecond { get; set; } = 4.5f;

    public float TurnSpeedRadiansPerSecond { get; set; } = 1.6f;

    public float FieldOfViewRadians { get; set; } = MathF.PI / 3f;

    public float NearPlane { get; set; } = 0.1f;

    public float FarPlane { get; set; } = 400f;

    public void FrameRoom(BoundingBox3D bounds, RoomStageZone? stage = null)
    {
        if (stage is { IsValid: true } s)
        {
            ListenerPosition = new Vector3(
                s.DefaultListenerPosition.X,
                s.DefaultListenerPosition.Y,
                s.DefaultListenerPosition.Z);
            Vector3D look = s.NormalizedForward * -1f;
            YawRadians = MathF.Atan2(-look.X, -look.Z);
            PitchRadians = 0f;
            FrameOrbitOverListener(bounds);
            return;
        }

        Vector3D size = bounds.Size;
        if (size.Length() <= 1e-3f)
        {
            ListenerPosition = new Vector3(0f, 1.7f, 2f);
            YawRadians = 0f;
            PitchRadians = 0f;
            FrameOrbitOverListener(bounds);
            return;
        }

        Vector3 center = new(bounds.Center.X, bounds.Center.Y, bounds.Center.Z);
        float floorY = bounds.Min.Y < 0f && bounds.Max.Y > 3.0f ? 0f : bounds.Min.Y;
        float defaultEarOffset = size.Y > 8.0f ? 2.5f : 1.7f;
        float maxY = bounds.Max.Y > floorY + 0.5f ? bounds.Max.Y - 0.25f : floorY + 1.7f;
        float earY = Math.Clamp(floorY + defaultEarOffset, floorY + 0.3f, maxY);
        float backOffset = Math.Clamp(size.Z * 0.22f, 0.5f, 6f);
        Vector3 listenerStart = new(center.X, earY, Math.Clamp(center.Z + backOffset, bounds.Min.Z + 0.4f, bounds.Max.Z - 0.4f));

        ListenerPosition = listenerStart;
        YawRadians = 0f;
        PitchRadians = 0f;
        FrameOrbitOverListener(bounds);
    }

    public void FrameOrbitOverListener(BoundingBox3D bounds)
    {
        OrbitTarget = ListenerPosition;
        OrbitYawRadians = YawRadians;

        Vector3D size = bounds.Size;
        if (size.Length() <= 1e-3f)
        {
            OrbitPitchRadians = -0.35f;
            OrbitDistance = 6f;
            return;
        }

        Vector3 min = new(bounds.Min.X, bounds.Min.Y, bounds.Min.Z);
        Vector3 max = new(bounds.Max.X, bounds.Max.Y, bounds.Max.Z);

        Vector3 innerMargins = new(
            MathF.Min(size.X * 0.35f, Math.Clamp(size.X * 0.05f, 0.25f, 1.0f)),
            MathF.Min(size.Y * 0.35f, Math.Clamp(size.Y * 0.06f, 0.25f, 1.0f)),
            MathF.Min(size.Z * 0.35f, Math.Clamp(size.Z * 0.05f, 0.25f, 1.0f)));
        Vector3 innerMin = min + innerMargins;
        Vector3 innerMax = max - innerMargins;

        Vector3 hardMargins = new(
            MathF.Min(size.X * 0.25f, 0.15f),
            MathF.Min(size.Y * 0.25f, 0.15f),
            MathF.Min(size.Z * 0.25f, 0.15f));
        Vector3 hardMin = min + hardMargins;
        Vector3 hardMax = max - hardMargins;

        bool insideInner = ListenerPosition.X >= innerMin.X && ListenerPosition.X <= innerMax.X
            && ListenerPosition.Y >= innerMin.Y && ListenerPosition.Y <= innerMax.Y
            && ListenerPosition.Z >= innerMin.Z && ListenerPosition.Z <= innerMax.Z;

        Vector3 exitMin = insideInner ? innerMin : hardMin;
        Vector3 exitMax = insideInner ? innerMax : hardMax;
        Vector3 origin = Vector3.Clamp(ListenerPosition, exitMin, exitMax);

        (Vector3 forwardHoriz, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(YawRadians, 0f);
        Vector3 backHoriz = -forwardHoriz;

        float tHoriz = ComputeHorizontalRayExitDistance(origin, backHoriz, exitMin, exitMax);
        float maxBack = MathF.Min(tHoriz, MaxOrbitDistance);
        float headroom = MathF.Max(0f, exitMax.Y - origin.Y);

        float desiredUp = maxBack * MathF.Tan(0.35f);
        float minOverlookUp = maxBack < 2.0f
            ? MathF.Min(headroom, 2.5f)
            : MathF.Min(headroom, 0.35f);
        float verticalUp = Math.Clamp(desiredUp, MathF.Min(minOverlookUp, headroom), headroom);

        Vector3 offset = (backHoriz * maxBack) + (Vector3.UnitY * verticalUp);
        float distance = offset.Length();
        if (distance <= 1e-3f)
        {
            OrbitPitchRadians = -0.35f;
            OrbitDistance = Math.Clamp(size.Length() * 0.25f, MinOrbitDistance, MaxOrbitDistance);
            return;
        }

        const float defaultOrbitZoomFactor = 0.8f;
        OrbitPitchRadians = Math.Clamp(-MathF.Atan2(verticalUp, MathF.Max(maxBack, 1e-4f)), MinPitchRadians, -0.05f);
        (Vector3 orbitForward, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(OrbitYawRadians, OrbitPitchRadians);
        float exactExit = ComputeRayBoxExitDistance(origin, -orbitForward, exitMin, exitMax);
        OrbitDistance = Math.Clamp(MathF.Min(distance, exactExit) * defaultOrbitZoomFactor, 0.3f, MaxOrbitDistance);
    }

    public bool ApplyKeyboardMovement(
        float forwardInput,
        float rightInput,
        float verticalInput,
        float deltaSeconds,
        bool fastSprint = false)
    {
        if (deltaSeconds <= 0f ||
            (MathF.Abs(forwardInput) < 1e-4f && MathF.Abs(rightInput) < 1e-4f && MathF.Abs(verticalInput) < 1e-4f))
        {
            return false;
        }

        float activeYaw = Mode == CameraMode.FirstPerson ? YawRadians : OrbitYawRadians;
        (Vector3 forward, Vector3 right, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(activeYaw, 0f);

        Vector3 horizontalMove = (forward * forwardInput) + (right * rightInput);
        if (horizontalMove.LengthSquared() > 1f)
        {
            horizontalMove = Vector3.Normalize(horizontalMove);
        }

        Vector3 totalMove = horizontalMove + (Vector3.UnitY * verticalInput);
        float speed = MoveSpeedMetersPerSecond * (fastSprint ? 2.5f : 1f);
        Vector3 delta = totalMove * (speed * deltaSeconds);

        ListenerPosition += delta;
        if (Mode == CameraMode.Orbit)
        {
            OrbitTarget += delta;
        }

        return true;
    }

    public bool ApplyKeyboardRotation(float turnRightInput, float pitchUpInput, float deltaSeconds)
    {
        if (deltaSeconds <= 0f ||
            (MathF.Abs(turnRightInput) < 1e-4f && MathF.Abs(pitchUpInput) < 1e-4f))
        {
            return false;
        }

        float yawDelta = turnRightInput * TurnSpeedRadiansPerSecond * deltaSeconds;
        float pitchDelta = pitchUpInput * TurnSpeedRadiansPerSecond * deltaSeconds;

        if (Mode == CameraMode.FirstPerson)
        {
            YawRadians -= yawDelta;
            PitchRadians = Math.Clamp(PitchRadians + pitchDelta, MinPitchRadians, MaxPitchRadians);
        }
        else
        {
            OrbitYawRadians -= yawDelta;
            OrbitPitchRadians = Math.Clamp(OrbitPitchRadians + pitchDelta, MinPitchRadians, MaxPitchRadians);
        }

        return true;
    }

    public void RotateLook(float deltaPixelsX, float deltaPixelsY, float sensitivity = 0.0055f)
    {
        if (Mode == CameraMode.FirstPerson)
        {
            YawRadians -= deltaPixelsX * sensitivity;
            PitchRadians = Math.Clamp(PitchRadians - (deltaPixelsY * sensitivity), MinPitchRadians, MaxPitchRadians);
        }
        else
        {
            OrbitYawRadians -= deltaPixelsX * sensitivity;
            OrbitPitchRadians = Math.Clamp(
                OrbitPitchRadians - (deltaPixelsY * sensitivity),
                MinPitchRadians,
                MaxPitchRadians);
        }
    }

    public void PanOrbitTarget(float deltaPixelsX, float deltaPixelsY)
    {
        (Vector3 forward, Vector3 right, Vector3 up) =
            CoordinateSystemConverter.ComputeBasisFromYawPitch(OrbitYawRadians, OrbitPitchRadians);

        float scale = OrbitDistance * 0.0018f;
        Vector3 offset = (-right * deltaPixelsX + up * deltaPixelsY) * scale;
        OrbitTarget += offset;
        _ = forward;
    }

    public bool ZoomOrAdjustHeight(float wheelDelta, bool adjustHeight = false)
    {
        if (MathF.Abs(wheelDelta) < 1e-4f)
        {
            return false;
        }

        if (adjustHeight)
        {
            float newY = Math.Clamp(ListenerPosition.Y + (wheelDelta * 0.2f), -10f, 30f);
            float deltaY = newY - ListenerPosition.Y;
            ListenerPosition = new Vector3(ListenerPosition.X, newY, ListenerPosition.Z);
            if (Mode == CameraMode.Orbit)
            {
                OrbitTarget = new Vector3(OrbitTarget.X, OrbitTarget.Y + deltaY, OrbitTarget.Z);
            }

            return true;
        }

        if (Mode == CameraMode.Orbit)
        {
            float factor = MathF.Pow(0.88f, wheelDelta);
            OrbitDistance = Math.Clamp(OrbitDistance * factor, MinOrbitDistance, MaxOrbitDistance);
        }
        else
        {
            (Vector3 forward, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(YawRadians, 0f);
            ListenerPosition += forward * (wheelDelta * 0.6f);
        }

        return true;
    }

    public Transform3D GetListenerTransform()
    {
        (Vector3 forward, _, Vector3 up) =
            CoordinateSystemConverter.ComputeBasisFromYawPitch(YawRadians, PitchRadians);
        return CoordinateSystemConverter.ToSteamAudioTransform(ListenerPosition, forward, up);
    }

    public Vector3 GetCameraPosition()
    {
        if (Mode == CameraMode.FirstPerson)
        {
            return ListenerPosition;
        }

        (Vector3 forward, _, _) =
            CoordinateSystemConverter.ComputeBasisFromYawPitch(OrbitYawRadians, OrbitPitchRadians);
        return OrbitTarget - (forward * OrbitDistance);
    }

    public Matrix4x4 GetViewMatrix()
    {
        if (Mode == CameraMode.FirstPerson)
        {
            (Vector3 forward, _, Vector3 up) =
                CoordinateSystemConverter.ComputeBasisFromYawPitch(YawRadians, PitchRadians);
            return Matrix4x4.CreateLookAt(ListenerPosition, ListenerPosition + forward, up);
        }

        (Vector3 orbitForward, _, Vector3 orbitUp) =
            CoordinateSystemConverter.ComputeBasisFromYawPitch(OrbitYawRadians, OrbitPitchRadians);
        Vector3 eye = OrbitTarget - (orbitForward * OrbitDistance);
        return Matrix4x4.CreateLookAt(eye, OrbitTarget, orbitUp);
    }

    public Matrix4x4 GetProjectionMatrix(float aspectRatio)
    {
        float safeAspect = Math.Clamp(aspectRatio, 0.05f, 20f);
        float yScale = 1f / MathF.Tan(FieldOfViewRadians * 0.5f);
        float xScale = yScale / safeAspect;
        float depthRange = FarPlane - NearPlane;

        return new Matrix4x4(
            xScale, 0f, 0f, 0f,
            0f, yScale, 0f, 0f,
            0f, 0f, -(FarPlane + NearPlane) / depthRange, -1f,
            0f, 0f, -(2f * FarPlane * NearPlane) / depthRange, 0f);
    }

    public Ray3D ScreenPointToRay(float screenX, float screenY, float viewportWidth, float viewportHeight)
    {
        float safeW = MathF.Max(1f, viewportWidth);
        float safeH = MathF.Max(1f, viewportHeight);

        float ndcX = (2f * screenX / safeW) - 1f;
        float ndcY = 1f - (2f * screenY / safeH);

        Matrix4x4 viewProj = GetViewMatrix() * GetProjectionMatrix(safeW / safeH);
        if (!Matrix4x4.Invert(viewProj, out Matrix4x4 invViewProj))
        {
            (Vector3 fwd, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(YawRadians, PitchRadians);
            return new Ray3D(GetCameraPosition(), fwd);
        }

        Vector4 nearClip = Vector4.Transform(new Vector4(ndcX, ndcY, -1f, 1f), invViewProj);
        Vector4 farClip = Vector4.Transform(new Vector4(ndcX, ndcY, 1f, 1f), invViewProj);

        Vector3 nearWorld = MathF.Abs(nearClip.W) > 1e-6f
            ? new Vector3(nearClip.X, nearClip.Y, nearClip.Z) / nearClip.W
            : GetCameraPosition();
        Vector3 farWorld = MathF.Abs(farClip.W) > 1e-6f
            ? new Vector3(farClip.X, farClip.Y, farClip.Z) / farClip.W
            : nearWorld + Vector3.UnitZ;

        Vector3 direction = Vector3.Normalize(farWorld - nearWorld);
        return new Ray3D(nearWorld, direction);
    }

    public bool TryProjectWorldToScreen(
        Vector3 worldPos,
        float viewportWidth,
        float viewportHeight,
        out Vector2 screenPos,
        out float linearDepth)
    {
        screenPos = Vector2.Zero;
        linearDepth = 0f;

        float safeW = MathF.Max(1f, viewportWidth);
        float safeH = MathF.Max(1f, viewportHeight);
        Matrix4x4 viewProj = GetViewMatrix() * GetProjectionMatrix(safeW / safeH);
        Vector4 clip = Vector4.Transform(new Vector4(worldPos, 1f), viewProj);

        if (clip.W <= 1e-4f)
        {
            return false;
        }

        float invW = 1f / clip.W;
        float ndcX = clip.X * invW;
        float ndcY = clip.Y * invW;
        float ndcZ = clip.Z * invW;

        if (ndcZ < -1f || ndcZ > 1f ||
            ndcX < -1.15f || ndcX > 1.15f ||
            ndcY < -1.15f || ndcY > 1.15f)
        {
            return false;
        }

        screenPos = new Vector2(
            (ndcX + 1f) * 0.5f * safeW,
            (1f - ndcY) * 0.5f * safeH);
        linearDepth = clip.W;
        return true;
    }

    private static float ComputeHorizontalRayExitDistance(
        Vector3 origin,
        Vector3 horizontalDirection,
        Vector3 boxMin,
        Vector3 boxMax)
    {
        float maxT = float.PositiveInfinity;
        AccumulateAxisExit(origin.X, horizontalDirection.X, boxMin.X, boxMax.X, ref maxT);
        AccumulateAxisExit(origin.Z, horizontalDirection.Z, boxMin.Z, boxMax.Z, ref maxT);
        return float.IsFinite(maxT) ? maxT : 0f;
    }

    private static float ComputeRayBoxExitDistance(
        Vector3 origin,
        Vector3 direction,
        Vector3 boxMin,
        Vector3 boxMax)
    {
        float maxT = float.PositiveInfinity;
        AccumulateAxisExit(origin.X, direction.X, boxMin.X, boxMax.X, ref maxT);
        AccumulateAxisExit(origin.Y, direction.Y, boxMin.Y, boxMax.Y, ref maxT);
        AccumulateAxisExit(origin.Z, direction.Z, boxMin.Z, boxMax.Z, ref maxT);
        return float.IsFinite(maxT) ? maxT : 0f;
    }

    private static void AccumulateAxisExit(
        float originComponent,
        float dirComponent,
        float minBound,
        float maxBound,
        ref float maxT)
    {
        if (dirComponent > 1e-5f)
        {
            maxT = MathF.Min(maxT, MathF.Max(0f, (maxBound - originComponent) / dirComponent));
        }
        else if (dirComponent < -1e-5f)
        {
            maxT = MathF.Min(maxT, MathF.Max(0f, (minBound - originComponent) / dirComponent));
        }
    }
}
