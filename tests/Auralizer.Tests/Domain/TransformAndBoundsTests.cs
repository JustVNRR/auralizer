using Auralizer.Domain.ValueObjects;
using Xunit;

namespace Auralizer.Tests.Domain;

public sealed class TransformAndBoundsTests
{
    [Fact]
    public void BoundingBoxComputesExpectedSizeCenterAndVolume()
    {
        BoundingBox3D bounds = BoundingBox3D.FromPoints(
        [
            new Vector3D(-2f, 0f, -5f),
            new Vector3D(4f, 3f, 5f),
            new Vector3D(1f, 1.5f, 0f),
        ]);

        Assert.Equal(new Vector3D(6f, 3f, 10f), bounds.Size);
        Assert.Equal(new Vector3D(1f, 1.5f, 0f), bounds.Center);
        Assert.Equal(180f, bounds.BoxVolume, precision: 4);
    }

    [Fact]
    public void TransformNormalizedNormalizesDirectionVectors()
    {
        Transform3D transform = new(
            new Vector3D(1f, 1.7f, 2f),
            new Vector3D(0f, 0f, -5f),
            new Vector3D(0f, 3f, 0f));

        Transform3D normalized = transform.Normalized();

        Assert.Equal(new Vector3D(1f, 1.7f, 2f), normalized.Position);
        Assert.Equal(new Vector3D(0f, 0f, -1f), normalized.Forward);
        Assert.Equal(new Vector3D(0f, 1f, 0f), normalized.Up);
    }
}
