using System.Numerics;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.UI.Rendering;

public enum CameraMode
{
    FirstPerson = 0,
    Orbit = 1,
}

public sealed class CameraController
{
    public const float MinPitchRadians = -1.48f;
    public const float MaxPitchRadians = 1.48f;
    public const float MinOrbitDistance = 1.5f;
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

    public void FrameRoom(BoundingBox3D bounds)
    {
        Vector3D size = bounds.Size;
        if (size.Length() <= 1e-3f)
        {
            ListenerPosition = new Vector3(0f, 1.7f, 2f);
            YawRadians = 0f;
            PitchRadians = 0f;
            OrbitTarget = new Vector3(0f, 1.2f, 0f);
            OrbitDistance = 10f;
            OrbitYawRadians = 0.45f;
            OrbitPitchRadians = -0.35f;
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

        OrbitTarget = center;
        OrbitDistance = Math.Clamp(size.Length() * 0.9f, 4f, MaxOrbitDistance);
        OrbitYawRadians = 0.55f;
        OrbitPitchRadians = -0.42f;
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
            OrbitTarget += new Vector3(delta.X, 0f, delta.Z);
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

    public bool ZoomOrAdjustHeight(float wheelDelta)
    {
        if (MathF.Abs(wheelDelta) < 1e-4f)
        {
            return false;
        }

        if (Mode == CameraMode.Orbit)
        {
            float factor = MathF.Pow(0.88f, wheelDelta);
            OrbitDistance = Math.Clamp(OrbitDistance * factor, MinOrbitDistance, MaxOrbitDistance);
        }
        else
        {
            ListenerPosition = new Vector3(
                ListenerPosition.X,
                Math.Clamp(ListenerPosition.Y + (wheelDelta * 0.15f), -10f, 30f),
                ListenerPosition.Z);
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
}
