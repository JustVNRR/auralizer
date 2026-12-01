using Auralizer.Domain.ValueObjects;
using Xunit;

namespace Auralizer.Tests.Domain;

public sealed class Vector3DTests
{
    [Fact]
    public void LengthReturnsEuclideanNorm()
    {
        Vector3D vector = new(3f, 4f, 0f);

        Assert.Equal(5f, vector.Length(), precision: 5);
    }

    [Fact]
    public void DistanceToReturnsExpectedDistance()
    {
        Vector3D a = new(1f, 2f, 3f);
        Vector3D b = new(4f, 6f, 3f);

        Assert.Equal(5f, a.DistanceTo(b), precision: 5);
    }

    [Fact]
    public void NormalizeProducesUnitVector()
    {
        Vector3D normalized = new Vector3D(0f, 3f, 4f).Normalize();

        Assert.Equal(1f, normalized.Length(), precision: 5);
        Assert.Equal(0f, normalized.X, precision: 5);
        Assert.Equal(0.6f, normalized.Y, precision: 5);
        Assert.Equal(0.8f, normalized.Z, precision: 5);
    }

    [Fact]
    public void NormalizeZeroVectorReturnsZero()
    {
        Assert.Equal(Vector3D.Zero, Vector3D.Zero.Normalize());
    }
}
