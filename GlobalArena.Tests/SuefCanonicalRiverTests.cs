using GlobalArena.Runtime;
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

        // The individual nautical burden and the commercial resource use
        // precisely the same canonical water reach, directional rate and
        // flow-derived capacity, without a hard maximum ship load.
        var logistics=config.Rules.Logistics;
        Assert.All(noncanonical,r=>Assert.Null(freight.QuoteNauticalReach(r.Residual.Edge,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)));
        var nautical=freight.QuoteNauticalReach(admitted.Residual.Edge,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)!;
        Assert.Equal(admitted.Residual.FlowRaw,nautical.FlowRaw);
        Assert.Equal(admitted.Residual.From,nautical.From);
        Assert.Equal(admitted.Residual.To,nautical.To);
        Assert.Equal(freight.QuoteReach(admitted.Residual.Edge)!.Value,nautical.FreeRate);
        Assert.Equal(FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(admitted.Residual.FlowRaw,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo),nautical.ReferenceCargoMicro);
        const uint sensitivity=50_000U;
        var light=nautical.RateForLoad(nautical.ReferenceCargoMicro,sensitivity);
        var heavy=nautical.RateForLoad(checked(2UL*nautical.ReferenceCargoMicro),sensitivity);
        Assert.True(heavy.DownstreamUnitCostMicro>light.DownstreamUnitCostMicro);
        Assert.True(heavy.UpstreamUnitCostMicro>light.UpstreamUnitCostMicro);
        Assert.True(heavy.UpstreamUnitCostMicro>=heavy.DownstreamUnitCostMicro);
        Assert.Equal(nautical.FreeRate,nautical.RateForLoad(nautical.ReferenceCargoMicro,0U));
        Assert.Throws<ArgumentOutOfRangeException>(()=>nautical.RateForLoad(0UL,sensitivity));
        var riverIds=surface.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        var pair=(from river in surface.GameplayRivers
            from endpoint in topology.Edges[I(river.Residual.Edge.Value)].IncidentVertexIds
            from neighbor in topology.Vertices[I(endpoint.Value)].IncidentEdgeIds
            where neighbor!=river.Residual.Edge && riverIds.Contains(neighbor)
            let first=FoundationAquaticLocation.River(river.Residual.Edge)
            let second=FoundationAquaticLocation.River(neighbor)
            where freight.QuoteWaterLink(first,second) is not null
            select new SuefAdmittedWaterLink(first,second)).First();
        var seller=new CivilizationId(1UL);
        var scope=new SuefAquaticResourceScope(freight,Array.Empty<FoundationAquaticPortQuote>(),new[]{pair},
            logistics.Sensitivity,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo,logistics.SeaLearningCargo,seller:seller);
        var shared=new SuefAquaticResourceScope.Shared(new Dictionary<CivilizationId,SuefAquaticResourceScope>{{seller,scope}});
        var halves=freight.ObserveJoin(pair.A,pair.B)!.RiverHalves;
        Assert.Equal(2,halves.Count);
        foreach(var half in halves)
        {
            var reach=freight.QuoteNauticalReach(half.Edge,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)!;
            var profile=reach.Profile(half,logistics.Sensitivity.RiverMicro);
            Assert.Equal(profile,Assert.Single(shared.ReadProfiles(),p=>p.Resource==profile.Resource));
        }
        Console.WriteLine($"GA_NAUTICAL_REACH seed={seed} flow={nautical.FlowRaw} capacity={nautical.ReferenceCargoMicro} light_down={light.DownstreamUnitCostMicro} heavy_down={heavy.DownstreamUnitCostMicro} heavy_up={heavy.UpstreamUnitCostMicro}");
        Console.WriteLine(FormattableString.Invariant($"GA_RIVERCANON seed={seed} physical_positive={old.GameplayRivers.Count} canonical={surface.GameplayRivers.Count} excluded={noncanonical.Length} hydro_sites={geography.NaturalEnergy.Rivers.Count} runoff={source.TotalLiquidRunoffRaw}"));
    }
}
