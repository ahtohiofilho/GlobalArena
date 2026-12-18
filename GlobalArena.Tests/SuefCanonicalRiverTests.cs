using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCanonicalRiverTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void GameplayMaskPreservesPhysicalWaterAndBindsNativeConsumers(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var source=surface.Source;
        var topology=source.World.PhysicalTopology;
        long cutoff=surface.GameplayRiverCutoffRaw!.Value;
        Assert.Equal(2_000_000L,cutoff);
        Assert.Equal(8_000_000L,surface.GameplayMouthCutoffRaw);
        Assert.Equal(2_000_000L,surface.GameplayTributaryCutoffRaw);
        var old=SuefRetentionIntegratedCandidate.Generate(source,config.World.Retention,config.World.RetentionLossRaw,overflowAtSpill:true);
        Assert.Null(old.GameplayRiverCutoffRaw);
        Assert.Equal(old.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(old.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(old.Loss.Flow.CoastalRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(old.Loss.Flow.TotalAppliedLossRaw,surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),geography.PhysicalIdentity);
        Assert.Equal(surface.MaterializedRivers(cutoff).Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=8_000_000L&&surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=2_000_000L).ToArray(),surface.GameplayRivers.ToArray());
        Assert.Equal(cutoff,surface.ResolveRiverCutoff(1L));
        Assert.Equal(cutoff,surface.ResolveRiverCutoff(4_000_000L));
        var noncanonical=old.GameplayRivers.Where(r=>!surface.HasGameplayRiver(r.Residual.Edge)).ToArray();
        Assert.NotEmpty(noncanonical);
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        var admission=new SuefKnownAquaticAdmission(surface,config.Rules.Logistics.SeaRate);
        var provider=new SuefBoundNaturalLogistics(geography,config.Rules.Logistics);
        var world=source.World;
        int I(ulong id)=>checked((int)id-1);
        var witness=noncanonical.First(r=>topology.Edges[I(r.Residual.Edge.Value)].IncidentCellIds
            .All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land));
        var witnessEdge=topology.Edges[I(witness.Residual.Edge.Value)];
        var a=witnessEdge.IncidentCellIds[0];var b=witnessEdge.IncidentCellIds[1];
        var id=new PhysicalTacticalEdgeId(topology.Parameters,witnessEdge.Id);
        var ta=world.Tiles[I(a.Value)];var tb=world.Tiles[I(b.Value)];
        ulong noRiver=config.Rules.Logistics.Operating.Ground(ta.TemperatureRaw,ta.MoistureRaw,
            tb.TemperatureRaw,tb.MoistureRaw,source.SharedRelief!.Boundaries[I(witnessEdge.Id.Value)].MinimumSampledVariationRaw,0L);
        Assert.Equal(noRiver,provider.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit);
        Assert.False(provider.HasNavigableRiverBank(id,a));
        Assert.Null(admission.RiverBankResource(new FoundationAquaticBankAccess(a,FoundationAquaticLocation.River(witnessEdge.Id))));
        Assert.Null(freight.QuoteReach(witnessEdge.Id));
        Assert.Null(geography.NaturalEnergy.RiverAt(id));
        var scout=new SuefMovementExplorationCandidate(surface,new PhysicalTacticalTileId(topology.Parameters,a),4_000_000L);
        Assert.Equal(cutoff,scout.RiverCutoffRaw);
        Assert.All(noncanonical,r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
        Assert.All(geography.NaturalEnergy.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge)));
        var admitted=surface.GameplayRivers.First(r=>freight.QuoteReach(r.Residual.Edge).HasValue);
        Assert.True(surface.HasGameplayRiver(admitted.Residual.Edge));
        Console.WriteLine(FormattableString.Invariant($"GA_RIVERCANON seed={seed} physical_positive={old.GameplayRivers.Count} canonical={surface.GameplayRivers.Count} excluded={noncanonical.Length} hydro_sites={geography.NaturalEnergy.Rivers.Count} runoff={source.TotalLiquidRunoffRaw}"));
    }
}
