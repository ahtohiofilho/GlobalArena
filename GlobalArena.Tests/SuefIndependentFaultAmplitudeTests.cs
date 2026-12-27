using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefIndependentFaultAmplitudeTests
{
    [Theory]
    [InlineData(104729UL,200)]
    [InlineData(1618033UL,300)]
    public void ScaleExistingSignedDisplacementsWithoutChangingFaultEras(ulong seed,int percent)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var shared=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var flat=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,false,geologicalHistory:true);
        var ordinary=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,true,geologicalHistory:true);
        var tall=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,true,geologicalHistory:true,faultAmplitudePercent:percent);
        Assert.Equal(ordinary.RegionalFaultCount,tall.RegionalFaultCount);
        Assert.Equal(ordinary.FaultEras.ToArray(),tall.FaultEras.ToArray());
        long factor=percent/100;
        void Check(long zero,long baseline,long actual)
            =>Assert.InRange(Math.Abs((actual-zero)-factor*(baseline-zero)),0L,factor);
        for(int i=0;i<topology.Cells.Count;i++)
            Check(flat.CenterElevationRaw[i],ordinary.CenterElevationRaw[i],tall.CenterElevationRaw[i]);
        for(int i=0;i<topology.Edges.Count;i++)
        {
            var f=flat.Boundaries[i];var o=ordinary.Boundaries[i];var t=tall.Boundaries[i];
            void Bank(SuefRegionalFaultLab.Bank a,SuefRegionalFaultLab.Bank b,SuefRegionalFaultLab.Bank c)
            {
                Check(a.StartRaw,b.StartRaw,c.StartRaw);
                Check(a.QuarterRaw,b.QuarterRaw,c.QuarterRaw);
                Check(a.MidpointRaw,b.MidpointRaw,c.MidpointRaw);
                Check(a.ThreeQuarterRaw,b.ThreeQuarterRaw,c.ThreeQuarterRaw);
                Check(a.EndRaw,b.EndRaw,c.EndRaw);
            }
            Bank(f.First,o.First,t.First);Bank(f.Second,o.Second,t.Second);
            Assert.InRange(Math.Abs(t.MaximumJumpRaw-factor*o.MaximumJumpRaw),0L,2*factor);
        }
        Assert.True(tall.Boundaries.Max(b=>b.MaximumJumpRaw)>ordinary.Boundaries.Max(b=>b.MaximumJumpRaw));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefRegionalFaultLab.Project(topology,geometry,shared,seed,true,faultAmplitudePercent:percent));
    }

    [Theory]
    [InlineData(104729UL,48,200)]
    [InlineData(1618033UL,96,300)]
    public void CompareIndependentFaultHeightOnCompactTerrain(ulong seed,int physical,int percent)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory,compactMicroRelief:true);
        Stats baseline=Measure(SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes());
        long baselineMs=clock.ElapsedMilliseconds;
        clock.Restart();
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration,faultAmplitudePercent:percent).PrepareConservedLakes();
        Stats actual=Measure(world);
        long candidateMs=clock.ElapsedMilliseconds;
        Assert.Equal(100,world.ReliefAmplitudePercent);
        Assert.NotEqual(baseline.Hash,actual.Hash);
        Assert.Equal(percent,world.FaultAmplitudePercent);
        Assert.True(actual.Wall>baseline.Wall);
        Assert.Same(donor,world.Donor);
        var g=world.Geography;
        Assert.Equal(g.Tiles.Sum(t=>t.LiquidRunoffRaw),g.Balance.InputRaw);
        Assert.Equal(g.Balance.InputRaw,g.Balance.CoastalRaw+g.Balance.LossRaw);
        Assert.Equal(g.Graph.Nodes.Count,g.Drainage.ReachedNodes);
        Assert.All(g.Tiles,t=>Assert.InRange(t.TemperatureRaw,-1_000_000L,1_000_000L));
        Assert.All(g.Tiles.Where(t=>g.Ocean.Contains(t.Cell)),t=>Assert.True(t.ElevationRaw<=g.SeaLevelRaw));
        foreach(var c in world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land))
        {
            var a=world.ConservedLakes!.ProductiveArea[checked((int)c.Id.Value-1)];
            Assert.Equal(1_000_000,a.DryMicro+a.WetMicro);
            Assert.Equal(a.DryMicro,a.CultivableMicro+a.DrySlopeLossMicro);
        }
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        Assert.Empty(consumers.Logistics.UnresolvedCoasts);
        Assert.Empty(consumers.Logistics.ParallelRivers);
        Assert.Equal(world.Topology.Cells.Count,consumers.Production.Count);
        Assert.All(world.NaturalEnergy.Rivers,r=>Assert.InRange(r.PotentialMicro,1,999_999));
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var genesis=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var cycle=config.Rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,config.Rules.Time,provider,config.Rules.Settlement,cycle);
        var second=first.Advance(none);
        Assert.Equal(2UL,second.State.Revision);
        Assert.Equal(second.Hash,first.Advance(none).Hash);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_WORLDGEN21C seed={seed} physical={physical} fault_percent={percent} wall={baseline.Wall}/{actual.Wall} mean_land_height={baseline.Mean:F0}/{actual.Mean:F0} peak={baseline.Peak}/{actual.Peak} slope10={baseline.Slope10:F4}/{actual.Slope10:F4} slope50={baseline.Slope50:F4}/{actual.Slope50:F4} slope90={baseline.Slope90:F4}/{actual.Slope90:F4} steep60={baseline.Steep}/{actual.Steep} land={baseline.Land}/{actual.Land} rivers={baseline.Rivers}/{actual.Rivers} hydro={baseline.Hydro}/{actual.Hydro} cultivable={baseline.Cultivable}/{actual.Cultivable} ms={baselineMs}/{candidateMs} replay=true"));
    }

    private sealed record Stats(string Hash,double Mean,long Peak,double Slope10,double Slope50,double Slope90,long Wall,
        int Steep,int Land,int Rivers,int Hydro,long Cultivable);
    private static Stats Measure(SuefPreparedFaultWorld world)
    {
        long sea=world.Geography.SeaLevelRaw;
        var land=world.GeometricTerrain.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
        var slopes=land.Select(t=>t.MeanGradient).OrderBy(v=>v).ToArray();
        double Q(int percent)=>slopes[(slopes.Length-1)*percent/100];
        long wall=world.Relief.SplitEdges.SelectMany(id=>{
            var e=world.Topology.Edges[checked((int)id.Value-1)];
            return Enumerable.Range(1,3).Select(i=>Math.Abs(world.Relief.Cross(id,e.IncidentCellIds[0],i).JumpRaw));
        }).DefaultIfEmpty().Max();
        return new(world.Sha256Hex,land.Average(t=>(double)(world.Relief.Center(t.Cell)-sea)),
            land.Max(t=>world.Relief.Center(t.Cell)-sea),Q(10),Q(50),Q(90),wall,
            land.Count(t=>t.MaximumAngleDegrees>60d),land.Length,world.Rivers.Rivers.Count,
            world.NaturalEnergy.Rivers.Count,world.ConservedLakes!.ProductiveArea.Sum(a=>(long)a.CultivableMicro));
    }
}
