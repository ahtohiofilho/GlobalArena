using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultCrossingLogisticsLabTests
{
    [Fact]
    public void EqualCentersStillHaveWallWorkAndCoastUsesWaterSurfaceNotBed()
    {
        var high=new SuefFaultBankRelief.Profile(100,100,100,100,100);
        var low=new SuefFaultBankRelief.Profile(-100,-100,-100,-100,-100);
        var land=SuefFaultCrossingLogisticsLab.Ground(high,low,0,0);
        Assert.Equal(400L,land.VariationRaw);
        Assert.Equal(200L,land.WithoutWallVariationRaw);
        Assert.Equal(200L,land.MinimumWallRaw);
        Assert.Equal(land,SuefFaultCrossingLogisticsLab.Ground(low,high,0,0));
        var coast=SuefFaultCrossingLogisticsLab.Coast(high,low,100,0);
        Assert.NotNull(coast);Assert.Equal(100L,coast.ApproachRaw);
        Assert.Equal(0L,coast.DryBankApproachRaw);Assert.Equal(100L,coast.WallToWaterRaw);
        Assert.Null(SuefFaultCrossingLogisticsLab.Coast(high,high,100,0));
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    [InlineData(20261013UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(20261014UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    [InlineData(314159265UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void ExistingRatesExposeFaultResistanceWithoutNewBalanceParameters(ulong seed,
        SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var surface=prepared.Surface;var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var policy=config.Rules.Logistics;
        var native=new SuefBoundNaturalLogistics(prepared,policy);
        Assert.True(policy.Operating.SampledCrossingRelief);
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,prepared.PhysicalGeometry,field,seed,true));
        var ocean=topology.Cells.Where(c=>world.Tiles[checked((int)c.Id.Value-1)].SurfaceCandidate!=
            FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToHashSet();
        var sampledOcean=SuefFaultOceanContactLab.Read(topology,faulted,world.SeaLevelRaw).Sampled.OceanTiles;
        var rivers=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        int ground=0,coasts=0,unknownCoasts=0,outOfRange=0,groundRaised=0,groundLowered=0,coastRaised=0,coastLowered=0;
        int changedConstruction=0,groundRiver=0,maskConflict=0,nonGroundOrOpenCoast=0;
        double maxGroundRatio=1,maxCoastRatio=1,maxEffortRatio=1,maxCapitalRatio=1;
        long maxWall=0,maxGroundVariation=0,maxCoastWall=0;
        int I(ulong id)=>checked((int)id-1);
        foreach(var eid in faulted.SplitEdges)
        {
            var e=topology.Edges[I(eid.Value)];var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var sa=surface.SurfaceAt(a);var sb=surface.SurfaceAt(b);
            if(ocean.Contains(a)!=sampledOcean.Contains(a)||ocean.Contains(b)!=sampledOcean.Contains(b))maskConflict++;
            var ta=world.Tiles[I(a.Value)];var tb=world.Tiles[I(b.Value)];
            var old=field.Boundaries[I(eid.Value)];
            var pa=faulted.Bank(eid,a);var pb=faulted.Bank(eid,b);
            var id=new PhysicalTacticalEdgeId(topology.Parameters,eid);
            if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)
            {
                ground++;
                var measure=SuefFaultCrossingLogisticsLab.Ground(pa,pb,faulted.Center(a),faulted.Center(b));
                Assert.Equal(faulted.MinimumCrossingVariation(eid,a),measure.VariationRaw);
                Assert.True(measure.VariationRaw>=measure.WithoutWallVariationRaw);
                Assert.True(measure.VariationRaw>=Math.Abs(faulted.Center(a)-faulted.Center(b)));
                maxWall=Math.Max(maxWall,measure.MinimumWallRaw);maxGroundVariation=Math.Max(maxGroundVariation,measure.VariationRaw);
                long flow=rivers.GetValueOrDefault(eid);if(flow>0)groundRiver++;
                // Respect the existing validated domain. Do not clip or
                // silently extrapolate the operating law for a new terrain.
                if(measure.VariationRaw>4_000_000L){outOfRange++;continue;}
                ulong Cost(long variation,long q)=>policy.Operating.Ground(ta.TemperatureRaw,surface.EffectiveMoistureAt(a),
                    tb.TemperatureRaw,surface.EffectiveMoistureAt(b),variation,q);
                ulong before=Cost(old.MinimumSampledVariationRaw,flow),after=Cost(measure.VariationRaw,flow);
                Assert.Equal(native.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit,before);
                if(after>before)groundRaised++;else if(after<before)groundLowered++;
                maxGroundRatio=Math.Max(maxGroundRatio,after/(double)before);
                ulong channel=policy.FlowDependentCrossingEffort?
                    SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(policy.Operating.Transverse(flow),policy.Operating.LandBaseMicro):
                    flow>0?1_000_000UL:0UL;
                ulong Effort(long variation)=>SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(
                    Cost(variation,0),policy.Operating.LandBaseMicro,FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),
                    FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),channel);
                ulong effortBefore=Effort(old.MinimumSampledVariationRaw),effortAfter=Effort(measure.VariationRaw);
                Assert.Equal(native.PhysicalGroundEffortMicro(id),effortBefore);
                maxEffortRatio=Math.Max(maxEffortRatio,effortAfter/(double)effortBefore);
                if(policy.Construction.SampledLandRelief)
                {
                    ulong capitalBefore=policy.Construction.LandCapitalReferenceMoneyMicro(old.MinimumSampledVariationRaw,flow);
                    ulong capitalAfter=policy.Construction.LandCapitalReferenceMoneyMicro(measure.VariationRaw,flow);
                    Assert.Equal(native.NaturalStock(id).NaturalConstructionCostMoneyMicro!.Value,capitalBefore);
                    if(capitalAfter!=capitalBefore)changedConstruction++;
                    maxCapitalRatio=Math.Max(maxCapitalRatio,capitalAfter/(double)capitalBefore);
                }
            }
            else if((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                coasts++;
                var dry=sa==FoundationFineSurfaceKind.Land?a:b;var wet=dry==a?b:a;
                // Original open-water land/lake contacts are not all
                // ocean shorelines. Restrict this witness to actual ocean.
                if(!ocean.Contains(wet)){unknownCoasts++;continue;}
                var measure=SuefFaultCrossingLogisticsLab.Coast(faulted.Bank(eid,dry),faulted.Bank(eid,wet),
                    faulted.Center(dry),world.SeaLevelRaw);
                if(measure is null){unknownCoasts++;continue;}
                maxCoastWall=Math.Max(maxCoastWall,measure.WallToWaterRaw);
                if(measure.ApproachRaw>4_000_000L){outOfRange++;continue;}
                var tile=world.Tiles[I(dry.Value)];
                ulong Cost(long variation)=>policy.Operating.Access(tile.TemperatureRaw,surface.EffectiveMoistureAt(dry),variation);
                ulong before=Cost(old.MinimumSampledApproachRaw(dry)),after=Cost(measure.ApproachRaw);
                Assert.Equal(native.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit,before);
                if(after>before)coastRaised++;else if(after<before)coastLowered++;
                maxCoastRatio=Math.Max(maxCoastRatio,after/(double)before);
            }
            else nonGroundOrOpenCoast++;
        }
        Assert.Equal(faulted.SplitEdgeCount,ground+coasts+nonGroundOrOpenCoast);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_LOGISTICS seed={seed} model={model} split_edges={faulted.SplitEdgeCount} ground={ground} ground_river={groundRiver} coast={coasts} unresolved_coast={unknownCoasts} mask_conflict={maskConflict} excluded_domain={outOfRange} ground_raised={groundRaised} ground_lowered={groundLowered} coast_raised={coastRaised} coast_lowered={coastLowered} max_ground_ratio={maxGroundRatio:F4} max_effort_ratio={maxEffortRatio:F4} changed_construction={changedConstruction} max_capital_ratio={maxCapitalRatio:F4} max_coast_ratio={maxCoastRatio:F4} max_min_wall_raw={maxWall} max_ground_variation_raw={maxGroundVariation} max_coast_wall_raw={maxCoastWall}"));
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
    }
}
