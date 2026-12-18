using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTighterRiverCutTests
{
    [Theory]
    [InlineData(20261013UL,2948)]
    [InlineData(20261014UL,1839)]
    public void RequestedCutChangesOnlyCanonicalNetworkAndNativeConsumers(ulong seed,int previousCount)
    {
        var oldConfig=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefTighterRivers);
        var old=SuefNewGame.Prepare(oldConfig.World);
        var game=config.Start();
        var surface=game.Geography.Surface;
        Assert.Equal(3_000_000L,surface.GameplayRiverCutoffRaw);
        Assert.Equal(12_000_000L,surface.GameplayMouthCutoffRaw);
        Assert.Equal(6_000_000L,surface.GameplayTributaryCutoffRaw);
        Assert.Equal(previousCount,old.Surface.GameplayRivers.Count);
        Assert.Equal(old.Surface.Source.World.Tiles.ToArray(),surface.Source.World.Tiles.ToArray());
        Assert.Equal(old.Surface.Source.SharedRelief!.VertexElevationRaw.ToArray(),
            surface.Source.SharedRelief!.VertexElevationRaw.ToArray());
        Assert.Equal(old.Surface.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(old.Surface.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(old.Surface.ChangedTerrain.OrderBy(p=>p.Key.Value),surface.ChangedTerrain.OrderBy(p=>p.Key.Value));
        Assert.Equal(old.Surface.Loss.Flow.Vertices.ToArray(),surface.Loss.Flow.Vertices.ToArray());
        Assert.NotEqual(old.PhysicalIdentity,game.Geography.PhysicalIdentity);
        var local=surface.MaterializedRivers(3_000_000L);
        var two=local.Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=12_000_000L).ToArray();
        var three=two.Where(r=>surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=6_000_000L).ToArray();
        Assert.Equal(three,surface.GameplayRivers.ToArray());
        Assert.InRange(three.Length,1,previousCount-1);
        var removed=old.Surface.GameplayRivers.Where(r=>!surface.HasGameplayRiver(r.Residual.Edge)).ToArray();
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        Assert.All(removed,r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
        Assert.All(game.Geography.NaturalEnergy.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge)));
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        Assert.Equal(three.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.All(normal.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge.FineStrategicEdgeId)));
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        game.Player.Advance();
        Assert.Equal(1UL,game.Player.Snapshot().Turn);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13A seed={seed} previous={previousCount} local={local.Count} two_cuts={two.Length} final={three.Length} tributary_removed={two.Length-three.Length} total_removed={removed.Length}"));
    }
}
