using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefDepressionProfileTests
{
    [Theory]
    [InlineData(0.024)]
    [InlineData(0.11)]
    [InlineData(0.9)]
    public void UpliftUnchangedAndNegativeFootprintDistributed(double radius)
    {
        Assert.Equal((0.75,radius),SuefDepressionProfile.Distribute(0.75,radius));
        var (amplitude,expanded)=SuefDepressionProfile.Distribute(-0.75,radius);
        Assert.Equal(1.5*radius,expanded);
        Assert.InRange(amplitude,-0.75,0.0);
        Assert.True(amplitude>-0.75&&amplitude<0);
        Assert.Equal(-0.75*Math.Pow(Math.Sin(radius/2),2),
            amplitude*Math.Pow(Math.Sin(expanded/2),2),12);
    }

    [Fact]
    public void DiffuseFieldIsDeterministicAndDistinct()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var old=SuefHistoricalTerrainAudit.Generate(topology,20261013UL,SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail);
        var a=SuefHistoricalTerrainAudit.Generate(topology,20261013UL,SuefHistoricalTerrainAudit.Mode.DiffuseDepressions);
        var b=SuefHistoricalTerrainAudit.Generate(topology,20261013UL,SuefHistoricalTerrainAudit.Mode.DiffuseDepressions);
        Assert.False(old.World.Tiles.Select(t=>t.ElevationRaw).SequenceEqual(a.World.Tiles.Select(t=>t.ElevationRaw)));
        Assert.True(a.World.Tiles.SequenceEqual(b.World.Tiles));
        Assert.True(a.SharedRelief!.Boundaries.SequenceEqual(b.SharedRelief!.Boundaries));
        Assert.True(a.Edges.SequenceEqual(b.Edges));
    }
}
