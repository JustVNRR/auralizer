using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Xunit;

namespace Auralizer.Tests.Domain;

public sealed class AcousticSceneTests
{
    [Fact]
    public void SceneManagesSourcesAndListenerMovement()
    {
        AcousticScene scene = new(Guid.NewGuid(), "Concert Test", Guid.NewGuid(), Guid.NewGuid());
        Guid audioSourceId = Guid.NewGuid();

        SceneSourcePlacement placement = scene.AddSource(audioSourceId, "Violon 1", new Vector3D(-2f, 1.2f, -4f));
        Assert.Single(scene.Sources);

        scene.MoveSource(placement.Id, new Vector3D(-1.5f, 1.2f, -3.5f));
        scene.SetSourceGain(placement.Id, -3.5f);
        scene.MoveListener(new Transform3D(new Vector3D(0f, 1.7f, 5f), new Vector3D(0f, 0f, -2f), Vector3D.UnitY));

        Assert.Equal(new Vector3D(-1.5f, 1.2f, -3.5f), scene.Sources[0].Position);
        Assert.Equal(-3.5f, scene.Sources[0].GainDb);
        Assert.Equal(new Vector3D(0f, 0f, -1f), scene.ListenerTransform.Forward);

        Assert.True(scene.RemoveSource(placement.Id));
        Assert.Empty(scene.Sources);
    }
}
