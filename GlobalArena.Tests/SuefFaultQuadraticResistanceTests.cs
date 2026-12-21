using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultQuadraticResistanceTests
{
    [Theory]
    [InlineData(0L,0L)]
    [InlineData(10_000L,1_000L)]
    [InlineData(100_000L,100_000L)]
    [InlineData(200_000L,400_000L)]
    [InlineData(800_000L,6_400_000L)]
    public void OnlyTheWallHasQuadraticExtra(long wall,long extra)
        =>Assert.Equal(extra,SuefFaultQuadraticResistance.Extra(wall,100_000));

    [Fact]
    public void LeastResistanceIsSelectedAfterQuadraticWorkAndIsSymmetric()
    {
        var a=new SuefFaultBankRelief.Profile(100,100,250,250,250);
        var b=new SuefFaultBankRelief.Profile(-100,-100,250,250,250);
        var linear=SuefFaultCrossingLogisticsLab.Ground(a,b,0,0);
        Assert.Equal(400L,linear.VariationRaw);
        var q=SuefFaultQuadraticResistance.Ground(a,b,0,0,100);
        Assert.Equal(2,q.Sample);Assert.Equal(500L,q.ResistanceRaw);
        Assert.Equal(0L,q.QuadraticExtraRaw);
        Assert.Equal(q,SuefFaultQuadraticResistance.Ground(b,a,0,0,100));
        var plain=SuefFaultQuadraticResistance.Ground(a,a,0,0,100);
        Assert.Equal(SuefFaultCrossingLogisticsLab.Ground(a,a,0,0).VariationRaw,plain.ResistanceRaw);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefFaultQuadraticResistance.Ground(a,b,0,0,0));
    }

    [Fact]
    public void HighWallIsFiniteAndCoastMeasuresExposedHeightNotBathymetry()
    {
        var high=new SuefFaultBankRelief.Profile(800_000,800_000,800_000,800_000,800_000);
        var low=new SuefFaultBankRelief.Profile(-800_000,-800_000,-800_000,-800_000,-800_000);
        var deeper=new SuefFaultBankRelief.Profile(-900_000,-900_000,-900_000,-900_000,-900_000);
        var land=SuefFaultQuadraticResistance.Ground(high,low,800_000,-800_000,100_000);
        Assert.Equal(27_200_000L,land.ResistanceRaw);
        var coast=SuefFaultQuadraticResistance.Coast(high,low,800_000,0,100_000);
        Assert.True(coast.HasValue);
        Assert.Equal(7_200_000L,coast.Value.ResistanceRaw);
        Assert.Equal(coast,SuefFaultQuadraticResistance.Coast(high,deeper,800_000,0,100_000));
        Assert.Null(SuefFaultQuadraticResistance.Coast(high,high,800_000,0,100_000));
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    [InlineData(20261013UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(20261014UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    [InlineData(314159265UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void PreparedFaultsCompareReferenceScalesWithoutChangingExistingRules(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var surface=prepared.Surface;var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var policy=config.Rules.Logistics;
        Assert.True(policy.Operating.SampledCrossingRelief);Assert.True(policy.Construction.SampledLandRelief);
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,prepared.PhysicalGeometry,field,seed,true));
        var ocean=topology.Cells.Where(c=>world.Tiles[checked((int)c.Id.Value-1)].SurfaceCandidate!=
            FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToHashSet();
        var sampled=SuefFaultOceanContactLab.Read(topology,faulted,world.SeaLevelRaw).Sampled.OceanTiles;
        var rivers=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        int I(ulong id)=>checked((int)id-1);
        var refs=new long[]{200_000,100_000,50_000};
        foreach(long reference in refs)
        {
            int ground=0,coast=0,unknown=0,conflicts=0,outside=0,rerouted=0;
            long maxResistance=0,maxExtra=0;
            double freight=1,effort=1,construction=1,access=1;
            double adaptedFreight=1,adaptedCapital=1,adaptedInvested=1,adaptedCoast=1;
            int quoted=0;
            foreach(var eid in faulted.SplitEdges)
            {
                var edge=topology.Edges[I(eid.Value)];var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
                var pa=faulted.Bank(eid,a);var pb=faulted.Bank(eid,b);
                var sa=surface.SurfaceAt(a);var sb=surface.SurfaceAt(b);
                if(ocean.Contains(a)!=sampled.Contains(a)||ocean.Contains(b)!=sampled.Contains(b))conflicts++;
                if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)
                {
                    ground++;
                    var linear=SuefFaultCrossingLogisticsLab.Ground(pa,pb,faulted.Center(a),faulted.Center(b));
                    var q=SuefFaultQuadraticResistance.Ground(pa,pb,faulted.Center(a),faulted.Center(b),reference);
                    Assert.True(q.ResistanceRaw>=linear.VariationRaw);
                    Assert.Equal(q,SuefFaultQuadraticResistance.Ground(pb,pa,faulted.Center(b),faulted.Center(a),reference));
                    if(q.LinearRaw>linear.VariationRaw)rerouted++;
                    maxResistance=Math.Max(maxResistance,q.ResistanceRaw);maxExtra=Math.Max(maxExtra,q.QuadraticExtraRaw);
                    var ta=world.Tiles[I(a.Value)];var tb=world.Tiles[I(b.Value)];
                    long flow=rivers.GetValueOrDefault(eid);
                    var quote=SuefFaultLogisticsQuoteLab.Ground(policy.Operating,policy.Construction,q,
                        ta.TemperatureRaw,surface.EffectiveMoistureAt(a),tb.TemperatureRaw,surface.EffectiveMoistureAt(b),flow);
                    ulong linearRate=policy.Operating.Ground(ta.TemperatureRaw,surface.EffectiveMoistureAt(a),
                        tb.TemperatureRaw,surface.EffectiveMoistureAt(b),linear.VariationRaw,flow);
                    ulong linearCapital=policy.Construction.LandCapitalReferenceMoneyMicro(linear.VariationRaw,flow);
                    Assert.True(quote.Rate>=linearRate&&quote.CapitalReference>=linearCapital);
                    adaptedFreight=Math.Max(adaptedFreight,quote.Rate/(double)linearRate);
                    adaptedCapital=Math.Max(adaptedCapital,quote.CapitalReference/(double)linearCapital);
                    // Same absolute investment: one linear construction
                    // reference. Compare the resulting existing rates.
                    ulong invested=FoundationInfrastructureCapitalResponse.ProjectUnitCost(quote.Rate,linearCapital,quote.CapitalReference);
                    ulong control=FoundationInfrastructureCapitalResponse.ProjectUnitCost(linearRate,linearCapital,linearCapital);
                    Assert.True(invested<=quote.Rate);
                    adaptedInvested=Math.Max(adaptedInvested,invested/(double)control);
                    quoted++;
                    // Retain the earlier direct-substitution comparison
                    // only within its original geometric input domain.
                    if(q.ResistanceRaw>4_000_000L||linear.VariationRaw>4_000_000L){outside++;continue;}
                    ulong Rate(long r,long f)=>policy.Operating.Ground(ta.TemperatureRaw,surface.EffectiveMoistureAt(a),
                        tb.TemperatureRaw,surface.EffectiveMoistureAt(b),r,f);
                    ulong channel=policy.FlowDependentCrossingEffort?
                        SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(policy.Operating.Transverse(flow),policy.Operating.LandBaseMicro):
                        flow>0?1_000_000UL:0UL;
                    ulong Effort(long r)=>SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(Rate(r,0),
                        policy.Operating.LandBaseMicro,FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),
                        FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),channel);
                    ulong Capital(long r)=>policy.Construction.LandCapitalReferenceMoneyMicro(r,flow);
                    long l=linear.VariationRaw,h=q.ResistanceRaw;
                    Assert.True(Rate(h,flow)>=Rate(l,flow));Assert.True(Effort(h)>=Effort(l));Assert.True(Capital(h)>=Capital(l));
                    Assert.Equal(Rate(h,flow),quote.Rate);
                    Assert.Equal(Capital(q.LinearRaw),quote.CapitalReference);
                    Assert.True(quote.CapitalReference<=Capital(h));
                    freight=Math.Max(freight,Rate(h,flow)/(double)Rate(l,flow));
                    effort=Math.Max(effort,Effort(h)/(double)Effort(l));
                    construction=Math.Max(construction,Capital(h)/(double)Capital(l));
                }
                else if((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                    (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))
                {
                    var dry=sa==FoundationFineSurfaceKind.Land?a:b;var wet=dry==a?b:a;
                    if(!ocean.Contains(wet)){unknown++;continue;}
                    var p=faulted.Bank(eid,dry);var w=faulted.Bank(eid,wet);
                    var linear=SuefFaultCrossingLogisticsLab.Coast(p,w,faulted.Center(dry),world.SeaLevelRaw);
                    var q=SuefFaultQuadraticResistance.Coast(p,w,faulted.Center(dry),world.SeaLevelRaw,reference);
                    if(linear is null||q is null){unknown++;continue;}
                    coast++;Assert.True(q.Value.ResistanceRaw>=linear.ApproachRaw);
                    maxResistance=Math.Max(maxResistance,q.Value.ResistanceRaw);maxExtra=Math.Max(maxExtra,q.Value.QuadraticExtraRaw);
                    ulong Rate(long r)=>policy.Operating.Access(world.Tiles[I(dry.Value)].TemperatureRaw,surface.EffectiveMoistureAt(dry),r);
                    ulong quote=SuefFaultLogisticsQuoteLab.Coast(policy.Operating,q.Value,
                        world.Tiles[I(dry.Value)].TemperatureRaw,surface.EffectiveMoistureAt(dry));
                    adaptedCoast=Math.Max(adaptedCoast,quote/(double)Rate(linear.ApproachRaw));
                    if(q.Value.ResistanceRaw>4_000_000L||linear.ApproachRaw>4_000_000L){outside++;continue;}
                    Assert.Equal(Rate(q.Value.ResistanceRaw),quote);
                    Assert.True(Rate(q.Value.ResistanceRaw)>=Rate(linear.ApproachRaw));
                    access=Math.Max(access,Rate(q.Value.ResistanceRaw)/(double)Rate(linear.ApproachRaw));
                }
            }
            Console.WriteLine(FormattableString.Invariant(
                $"GA_FAULT_QUADRATIC seed={seed} model={model} reference={reference} ground={ground} coast={coast} unresolved_coast={unknown} mask_conflicts={conflicts} outside_quote_domain={outside} path_changed={rerouted} max_resistance={maxResistance} max_quadratic_extra={maxExtra} freight_vs_linear={freight:F4} effort_vs_linear={effort:F4} capital_vs_linear={construction:F4} coast_vs_linear={access:F4}"));
            Assert.Equal(ground,quoted);
            Console.WriteLine(FormattableString.Invariant(
                $"GA_FAULT_QUOTE seed={seed} model={model} reference={reference} quoted_ground={quoted} freight_vs_linear={adaptedFreight:F4} capital_vs_linear={adaptedCapital:F4} invested_freight_vs_linear={adaptedInvested:F4} coast_vs_linear={adaptedCoast:F4}"));
        }
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
    }
}
