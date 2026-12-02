using System.Numerics;
using Auralizer.Domain.ValueObjects;
using Auralizer.UI.Rendering;
using Xunit;

namespace Auralizer.Tests.Rendering;

public sealed class Scene3DMathTests
{
    [Fact]
    public void CoordinateConverterPreservesOrthonormalBasisAndBlenderRoundTrip()
    {
        Vector3D blenderPoint = new(2.5f, 4.0f, 1.7f);
        Vector3D scenePoint = CoordinateSystemConverter.FromBlenderZUp(blenderPoint);
        Assert.Equal(2.5f, scenePoint.X, precision: 5);
        Assert.Equal(1.7f, scenePoint.Y, precision: 5);
        Assert.Equal(-4.0f, scenePoint.Z, precision: 5);

        Vector3D roundTrip = CoordinateSystemConverter.ToBlenderZUp(scenePoint);
        Assert.Equal(blenderPoint.X, roundTrip.X, precision: 5);
        Assert.Equal(blenderPoint.Y, roundTrip.Y, precision: 5);
        Assert.Equal(blenderPoint.Z, roundTrip.Z, precision: 5);

        (Vector3 fwd, Vector3 right, Vector3 up) = CoordinateSystemConverter.ComputeBasisFromYawPitch(0f, 0f);
        Assert.Equal(0f, fwd.X, precision: 5);
        Assert.Equal(0f, fwd.Y, precision: 5);
        Assert.Equal(-1f, fwd.Z, precision: 5);
        Assert.Equal(1f, right.X, precision: 5);
        Assert.Equal(1f, up.Y, precision: 5);

        Transform3D transform = CoordinateSystemConverter.ToSteamAudioTransform(
            new Vector3(1f, 1.7f, 2f),
            new Vector3(0f, 0f, -2f),
            new Vector3(0.1f, 1f, -0.3f));

        Assert.Equal(1f, transform.Forward.Length(), precision: 4);
        Assert.Equal(1f, transform.Up.Length(), precision: 4);
        Assert.Equal(0f, Vector3D.Dot(transform.Forward, transform.Up), precision: 4);
    }

    [Fact]
    public void CameraControllerMovesClampsPitchGeneratesMatricesAndCenterRay()
    {
        CameraController camera = new()
        {
            Mode = CameraMode.FirstPerson,
            ListenerPosition = new Vector3(0f, 1.7f, 5f),
            YawRadians = 0f,
            PitchRadians = 0f,
        };

        bool moved = camera.ApplyKeyboardMovement(forwardInput: 1f, rightInput: 0f, verticalInput: 0.5f, deltaSeconds: 1f, fastSprint: false);
        Assert.True(moved);
        Assert.Equal(0f, camera.ListenerPosition.X, precision: 4);
        Assert.True(camera.ListenerPosition.Z < 5f);
        Assert.True(camera.ListenerPosition.Y > 1.7f);

        camera.RotateLook(deltaPixelsX: 0f, deltaPixelsY: -10000f);
        Assert.Equal(CameraController.MaxPitchRadians, camera.PitchRadians, precision: 4);

        camera.YawRadians = 0f;
        camera.PitchRadians = 0f;
        Assert.True(camera.ApplyKeyboardRotation(turnRightInput: 1f, pitchUpInput: 0f, deltaSeconds: 0.5f));
        Assert.True(camera.YawRadians < 0f);
        Assert.True(camera.GetListenerTransform().Forward.X > 0f);

        Assert.True(camera.ApplyKeyboardRotation(turnRightInput: 0f, pitchUpInput: 1f, deltaSeconds: 0.5f));
        Assert.True(camera.PitchRadians > 0f);
        Assert.True(camera.GetListenerTransform().Forward.Y > 0f);

        camera.ApplyKeyboardRotation(turnRightInput: 0f, pitchUpInput: 1f, deltaSeconds: 10f);
        Assert.Equal(CameraController.MaxPitchRadians, camera.PitchRadians, precision: 4);

        camera.PitchRadians = 0f;
        Ray3D centerRay = camera.ScreenPointToRay(400f, 300f, 800f, 600f);
        Transform3D listener = camera.GetListenerTransform();
        Assert.Equal(listener.Forward.X, centerRay.Direction.X, precision: 3);
        Assert.Equal(listener.Forward.Y, centerRay.Direction.Y, precision: 3);
        Assert.Equal(listener.Forward.Z, centerRay.Direction.Z, precision: 3);

        Matrix4x4 view = camera.GetViewMatrix();
        Matrix4x4 proj = camera.GetProjectionMatrix(16f / 9f);
        Assert.True(MathF.Abs(view.GetDeterminant()) > 1e-4f);
        Assert.True(MathF.Abs(proj.GetDeterminant()) > 1e-6f);

        camera.Mode = CameraMode.Orbit;
        camera.FrameRoom(new BoundingBox3D(new Vector3D(0f, 0f, -10f), new Vector3D(8f, 6f, 0f)));
        Assert.Equal(4f, camera.OrbitTarget.X, precision: 3);
        Assert.Equal(3f, camera.OrbitTarget.Y, precision: 3);
        Assert.Equal(-5f, camera.OrbitTarget.Z, precision: 3);

        float beforeZoom = camera.OrbitDistance;
        Assert.True(camera.ZoomOrAdjustHeight(2f));
        Assert.True(camera.OrbitDistance < beforeZoom);
    }

    [Fact]
    public void RayPickingIntersectsSpheresAabbFloorPlaneAndGizmoAxes()
    {
        Ray3D forwardRay = new(new Vector3(0f, 1f, 5f), new Vector3(0f, 0f, -1f));

        Assert.True(RayPicking.IntersectSphere(forwardRay, new Vector3(0f, 1f, 0f), 0.6f, out float sphereDist));
        Assert.Equal(4.4f, sphereDist, precision: 3);
        Assert.False(RayPicking.IntersectSphere(forwardRay, new Vector3(3f, 1f, 0f), 0.5f, out _));

        Assert.True(RayPicking.IntersectAabb(forwardRay, new Vector3(-1f, 0f, -1f), new Vector3(1f, 2f, 1f), out float aabbDist));
        Assert.Equal(4.0f, aabbDist, precision: 3);
        Assert.False(RayPicking.IntersectAabb(forwardRay, new Vector3(5f, 0f, -1f), new Vector3(6f, 2f, 1f), out _));

        Guid nearId = Guid.NewGuid();
        Guid farId = Guid.NewGuid();
        Guid? picked = RayPicking.PickSource(
            forwardRay,
            [
                new PickableSource(farId, new Vector3(0f, 1f, -4f), 0.6f),
                new PickableSource(nearId, new Vector3(0f, 1f, 1f), 0.6f),
            ]);
        Assert.Equal(nearId, picked);

        Ray3D downwardRay = new(new Vector3(2f, 4f, -3f), Vector3.Normalize(new Vector3(0f, -1f, 0f)));
        Assert.True(RayPicking.IntersectPlaneY(downwardRay, 1.0f, out Vector3 floorHit));
        Assert.Equal(2f, floorHit.X, precision: 4);
        Assert.Equal(1f, floorHit.Y, precision: 4);
        Assert.Equal(-3f, floorHit.Z, precision: 4);

        Vector3 gizmoOrigin = new(1f, 1f, 0f);
        Ray3D hitX = new(new Vector3(1.6f, 1.02f, 4f), new Vector3(0f, 0f, -1f));
        Assert.Equal(GizmoAxis.X, RayPicking.PickGizmoAxis(hitX, gizmoOrigin));
        Assert.True(RayPicking.ProjectRayOntoAxis(hitX, gizmoOrigin, Vector3.UnitX, out float xCoord));
        Assert.Equal(0.6f, xCoord, precision: 3);

        Ray3D hitY = new(new Vector3(1.01f, 1.75f, 4f), new Vector3(0f, 0f, -1f));
        Assert.Equal(GizmoAxis.Y, RayPicking.PickGizmoAxis(hitY, gizmoOrigin));

        Ray3D hitZ = new(new Vector3(1.01f, 5f, 0.7f), new Vector3(0f, -1f, 0f));
        Assert.Equal(GizmoAxis.Z, RayPicking.PickGizmoAxis(hitZ, gizmoOrigin));

        Ray3D miss = new(new Vector3(10f, 10f, 4f), new Vector3(0f, 0f, -1f));
        Assert.Equal(GizmoAxis.None, RayPicking.PickGizmoAxis(miss, gizmoOrigin));
    }
}
