using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefShoreBedrockTests
{
    [Theory]
    [InlineData(0d,0d)]
    [InlineData(0.125d,0d)]
    [InlineData(0.25d,0.5d)]
    [InlineData(0.375d,1d)]
    [InlineData(0.8d,1d)]
    [InlineData(-0.25d,0.5d)]
    public void ContinuousCoverageUsesActualSlope(double slope,double expected)
    {
        double first=SuefExposedShoreMaterial.RockCoverage(10,0,0,0,10,1,0,slope,10,0,1,0);
        double rotated=SuefExposedShoreMaterial.RockCoverage(0,0,10,1,0,1,10,1+slope,1,0,10,1);
        Assert.Equal(expected,first,10);
        Assert.Equal(first,rotated,10);
    }

    [Fact]
    public void SharedFanSamplesUseOneContinuousWeightRatherThanFaceIdentity()
    {
        var blend=new SuefExposedShoreMaterial.VertexBlend<(ulong,ulong,double)>();
        var center=(0UL,0UL,0d);var corner=(5UL,0UL,0d);var edge=(0UL,3UL,0.25d);
        blend.Add(center,0);blend.Add(corner,0);
        blend.Add(center,1);blend.Add(corner,1);blend.Add(edge,1);
        Assert.Equal(0.5f,blend.Read(center));
        Assert.Equal(0.5f,blend.Read(corner));
        Assert.Equal(1f,blend.Read(edge));
    }
}
