using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefDenseMicroReliefTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void DenserMicroFieldRetainsContinuousSamplingAndDeterminism(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var baseline=SuefHistoricalTerrainAudit.Generate(topology,seed,SuefHistoricalTerrainAudit.Mode.DiffuseDepressions);
        var dense=SuefHistoricalTerrainAudit.Generate(topology,seed,SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var replay=SuefHistoricalTerrainAudit.Generate(topology,seed,SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        Assert.False(baseline.World.Tiles.Select(t=>t.ElevationRaw).SequenceEqual(dense.World.Tiles.Select(t=>t.ElevationRaw)));
        Assert.True(dense.World.Tiles.SequenceEqual(replay.World.Tiles));
        Assert.True(dense.SharedRelief!.Boundaries.SequenceEqual(replay.SharedRelief!.Boundaries));
        Assert.True(dense.SharedRelief.VertexElevationRaw.SequenceEqual(replay.SharedRelief.VertexElevationRaw));
        Assert.True(dense.Edges.SequenceEqual(replay.Edges));
        Assert.Equal(dense.TotalLiquidRunoffRaw,dense.CoastalRunoffRaw);
        Assert.Equal(dense.TotalLiquidRunoffRaw,dense.VertexLocalRunoffRaw.Sum());
        Assert.All(dense.SharedRelief.Boundaries,e=>Assert.Equal(2L*e.MaximumSampleRaw,dense.SillSumRaw(e.Id)));
    }
}
