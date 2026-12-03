using System.Numerics;
using Auralizer.Application.Services;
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
        BoundingBox3D roomBox = new(new Vector3D(0f, 0f, -10f), new Vector3D(8f, 6f, 0f));
        camera.FrameRoom(roomBox);
        Assert.Equal(camera.ListenerPosition.X, camera.OrbitTarget.X, precision: 3);
        Assert.Equal(camera.ListenerPosition.Y, camera.OrbitTarget.Y, precision: 3);
        Assert.Equal(camera.ListenerPosition.Z, camera.OrbitTarget.Z, precision: 3);
        Assert.Equal(camera.YawRadians, camera.OrbitYawRadians, precision: 3);
        Assert.True(camera.OrbitPitchRadians < 0f);

        Vector3 eye = camera.GetCameraPosition();
        Assert.InRange(eye.X, roomBox.Min.X, roomBox.Max.X);
        Assert.InRange(eye.Y, roomBox.Min.Y, roomBox.Max.Y);
        Assert.InRange(eye.Z, roomBox.Min.Z, roomBox.Max.Z);
        Assert.True(eye.Y > camera.ListenerPosition.Y);
        Assert.True(eye.Z > camera.ListenerPosition.Z);

        float beforeZoom = camera.OrbitDistance;
        Assert.True(camera.ZoomOrAdjustHeight(2f));
        Assert.True(camera.OrbitDistance < beforeZoom);
    }

    [Fact]
    public void FrameOrbitOverListenerPlacesCameraBehindAndAboveInsideRoomBounds()
    {
        // 1. Grande salle de concert avec scène
        BoundingBox3D musikvereinBounds = new(new Vector3D(0f, 0f, -17.7f), new Vector3D(47.5f, 16.25f, 0f));
        RoomStageZone mvStage = RoomStageResolver.ResolveStage("Musikverein", musikvereinBounds);
        CameraController camera = new() { Mode = CameraMode.Orbit };
        camera.FrameRoom(musikvereinBounds, mvStage);

        Vector3 hallEye = camera.GetCameraPosition();
        Assert.InRange(hallEye.X, musikvereinBounds.Min.X + 0.05f, musikvereinBounds.Max.X - 0.05f);
        Assert.InRange(hallEye.Y, musikvereinBounds.Min.Y + 0.05f, musikvereinBounds.Max.Y - 0.05f);
        Assert.InRange(hallEye.Z, musikvereinBounds.Min.Z + 0.05f, musikvereinBounds.Max.Z - 0.05f);
        Assert.Equal(camera.ListenerPosition.X, camera.OrbitTarget.X, precision: 3);
        Assert.Equal(camera.ListenerPosition.Y, camera.OrbitTarget.Y, precision: 3);
        Assert.Equal(camera.ListenerPosition.Z, camera.OrbitTarget.Z, precision: 3);
        Assert.Equal(camera.YawRadians, camera.OrbitYawRadians, precision: 3);
        Assert.True(hallEye.Y > camera.ListenerPosition.Y);
        (Vector3 listenerFwd, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(camera.YawRadians, 0f);
        Assert.True(Vector3.Dot(hallEye - camera.ListenerPosition, listenerFwd) < 0f);

        // 2. Studio bas de plafond : reste strictement sous le plafond tout en reculant
        BoundingBox3D lowCeiling = new(new Vector3D(0f, 0f, -15f), new Vector3D(20f, 3f, 0f));
        camera.ListenerPosition = new Vector3(10f, 1.7f, -10f);
        camera.YawRadians = 0f;
        camera.FrameOrbitOverListener(lowCeiling);
        Vector3 studioEye = camera.GetCameraPosition();
        Assert.True(studioEye.Y < 3f);
        Assert.True(studioEye.Y > camera.ListenerPosition.Y);
        Assert.True(studioEye.Z < 0f && studioEye.Z > -5f);

        // 3. Auditeur collé au mur du fond : reste dans la salle et surplombe par le haut
        camera.ListenerPosition = new Vector3(10f, 1.7f, -0.3f);
        camera.YawRadians = 0f;
        camera.FrameOrbitOverListener(new BoundingBox3D(new Vector3D(0f, 0f, -15f), new Vector3D(20f, 6f, 0f)));
        Vector3 wallEye = camera.GetCameraPosition();
        Assert.InRange(wallEye.Z, -15f, 0f);
        Assert.InRange(wallEye.Y, 0f, 6f);
        Assert.True(wallEye.Y > camera.ListenerPosition.Y);
    }

    [Fact]
    public void MouseWheelMovesForwardBackwardAndRightClickWheelAdjustsHeight()
    {
        CameraController camera = new()
        {
            Mode = CameraMode.FirstPerson,
            ListenerPosition = new Vector3(1f, 1.7f, 2f),
            YawRadians = MathF.PI / 2f,
            PitchRadians = 0.25f,
        };

        (Vector3 forwardHoriz, _, _) = CoordinateSystemConverter.ComputeBasisFromYawPitch(camera.YawRadians, 0f);
        Vector3 start = camera.ListenerPosition;

        Assert.True(camera.ZoomOrAdjustHeight(1f));
        Vector3 afterForward = camera.ListenerPosition;
        Assert.Equal(start.Y, afterForward.Y, precision: 4);
        Assert.Equal(start.X + (forwardHoriz.X * 0.6f), afterForward.X, precision: 4);
        Assert.Equal(start.Z + (forwardHoriz.Z * 0.6f), afterForward.Z, precision: 4);

        Assert.True(camera.ZoomOrAdjustHeight(-1f));
        Assert.Equal(start.X, camera.ListenerPosition.X, precision: 4);
        Assert.Equal(start.Z, camera.ListenerPosition.Z, precision: 4);

        Assert.True(camera.ZoomOrAdjustHeight(2f, adjustHeight: true));
        Assert.Equal(start.X, camera.ListenerPosition.X, precision: 4);
        Assert.Equal(start.Z, camera.ListenerPosition.Z, precision: 4);
        Assert.Equal(start.Y + 0.4f, camera.ListenerPosition.Y, precision: 4);

        camera.Mode = CameraMode.Orbit;
        camera.OrbitTarget = camera.ListenerPosition;
        float orbitStartY = camera.ListenerPosition.Y;
        Assert.True(camera.ZoomOrAdjustHeight(1f, adjustHeight: true));
        Assert.Equal(orbitStartY + 0.2f, camera.ListenerPosition.Y, precision: 4);
        Assert.Equal(orbitStartY + 0.2f, camera.OrbitTarget.Y, precision: 4);
    }

    [Fact]
    public void FrameRoomWithStageOrientsListenerInAudienceFacingStage()
    {
        CameraController camera = new() { Mode = CameraMode.FirstPerson };

        BoundingBox3D musikvereinBounds = new(new Vector3D(0f, 0f, -17.7f), new Vector3D(47.5f, 16.25f, 0f));
        RoomStageZone mvStage = RoomStageResolver.ResolveStage("Musikverein", musikvereinBounds);
        camera.FrameRoom(musikvereinBounds, mvStage);

        Transform3D mvListener = camera.GetListenerTransform();
        Assert.Equal(mvStage.DefaultListenerPosition.X, mvListener.Position.X, precision: 3);
        Assert.Equal(mvStage.DefaultListenerPosition.Y, mvListener.Position.Y, precision: 3);
        Assert.Equal(mvStage.DefaultListenerPosition.Z, mvListener.Position.Z, precision: 3);
        Vector3D toMvStage = (mvStage.Center - mvListener.Position) with { Y = 0f };
        Assert.True(Vector3D.Dot(mvListener.Forward, toMvStage.Normalize()) > 0.98f);

        BoundingBox3D elmiaBounds = new(new Vector3D(-15f, 0.9f, -42f), new Vector3D(15f, 17.18f, 0f));
        RoomStageZone elmiaStage = RoomStageResolver.ResolveStage("Elmia", elmiaBounds);
        camera.FrameRoom(elmiaBounds, elmiaStage);

        Transform3D elmiaListener = camera.GetListenerTransform();
        Vector3D toElmiaStage = (elmiaStage.Center - elmiaListener.Position) with { Y = 0f };
        Assert.True(Vector3D.Dot(elmiaListener.Forward, toElmiaStage.Normalize()) > 0.98f);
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
