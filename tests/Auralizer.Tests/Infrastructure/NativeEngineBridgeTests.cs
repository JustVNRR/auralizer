using Auralizer.Infrastructure.Audio;
using Xunit;

namespace Auralizer.Tests.Infrastructure;

public sealed class NativeEngineBridgeTests
{
    [Fact]
    public void NativeEngineExposesExpectedMetadata()
    {
        NativeEngineBridge bridge = new();

        Assert.Equal(1u, bridge.GetApiVersion());
        Assert.Equal(1u, bridge.GetReverbAbiVersion());
        Assert.Equal("AuralizerEngine", bridge.GetEngineName());
    }
}
