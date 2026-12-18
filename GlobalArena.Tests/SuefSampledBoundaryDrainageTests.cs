using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSampledBoundaryDrainageTests
{
    [Fact]
    public void SharedSillsUseActualFieldAndKeepLegacyControl()
    {
        const ulong seed=20261013UL;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var world=SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,smoothRange:true,broadMacro:true);
        var field=SuefPhysicalReliefProjection.GenerateForAudit(topology,seed);
        var legacy=SuefEdgeDrainageCandidate.Generate(world);
        var a=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world);
        var b=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world);
        Assert.False(legacy.UsesSampledBoundaries);
        Assert.True(a.UsesSampledBoundaries);
        Assert.Equal(legacy.TotalLiquidRunoffRaw,a.TotalLiquidRunoffRaw);
        Assert.Equal(a.TotalLiquidRunoffRaw,a.CoastalRunoffRaw);
        Assert.True(a.Edges.SequenceEqual(b.Edges));
        Assert.True(a.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value).SequenceEqual(b.SpillLevelsSumRaw.OrderBy(x=>x.Key.Value)));
        foreach(var e in topology.Edges)
        {
            int i=checked((int)e.Id.Value-1);
            Assert.Equal(2L*field.Boundaries[i].MaximumSampleRaw,a.SillSumRaw(e.Id));
            Assert.Equal(e.IncidentCellIds.Sum(c=>world.Tiles[checked((int)c.Value-1)].ElevationRaw),legacy.SillSumRaw(e.Id));
        }
        var original=SuefFineTerrainCandidate.Generate(topology,seed);
        Assert.Throws<ArgumentException>(()=>SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(original));
    }
}
