using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCompactMicroReliefTests
{
    [Fact]
    public void CompactChronologicalBandPreservesIndexedFieldAndSignedLocalVariation()
    {
        const ulong seed=104729UL;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var baseline=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,true,true,false,true,2,geologicalHistory:true);
        var candidate=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,true,true,false,true,2,
            geologicalHistory:true,compactMicroRelief:true);
        var full=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,false,true,false,true,2,
            geologicalHistory:true,compactMicroRelief:true);
        var samples=geometry.Cells.Select(c=>c.Center).Concat(geometry.Vertices.Select(v=>v.Position)).Take(400).ToArray();
        var changes=new List<double>();
        foreach(var p in samples)
        {
            double h=candidate(p);
            Assert.Equal(full(p),h);
            Assert.Equal(h,candidate(p));
            Assert.True(double.IsFinite(h));
            changes.Add(h-baseline(p));
        }
        Assert.Contains(changes,h=>h>0d);
        Assert.Contains(changes,h=>h<0d);
        Assert.Throws<ArgumentException>(()=>TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,true,true,false,true,2,
            compactMicroRelief:true));
    }

    [Theory]
    [InlineData(104729UL,48)]
    [InlineData(1618033UL,96)]
    public void CompareActualCompactTerrainWithoutGlobalAmplification(ulong seed,int physical)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        Stats baseline=Measure(SuefPreparedFaultWorld.Prepare(
            SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory),true,calibration).PrepareConservedLakes());
        long baselineMs=clock.ElapsedMilliseconds;
        clock.Restart();
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory,compactMicroRelief:true);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        Stats actual=Measure(world);
        long candidateMs=clock.ElapsedMilliseconds;
        Assert.Equal(100,world.ReliefAmplitudePercent);
        Assert.NotEqual(baseline.Hash,actual.Hash);
        Assert.NotEqual(baseline.Slope90,actual.Slope90);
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
            $"GA_WORLDGEN21B seed={seed} physical={physical} mean_land_height={baseline.Mean:F0}/{actual.Mean:F0} peak={baseline.Peak}/{actual.Peak} slope10={baseline.Slope10:F4}/{actual.Slope10:F4} slope50={baseline.Slope50:F4}/{actual.Slope50:F4} slope90={baseline.Slope90:F4}/{actual.Slope90:F4} steep60={baseline.Steep}/{actual.Steep} land={baseline.Land}/{actual.Land} rivers={baseline.Rivers}/{actual.Rivers} hydro={baseline.Hydro}/{actual.Hydro} cultivable={baseline.Cultivable}/{actual.Cultivable} ms={baselineMs}/{candidateMs} replay=true"));
    }

    private sealed record Stats(string Hash,double Mean,long Peak,double Slope10,double Slope50,double Slope90,
        int Steep,int Land,int Rivers,int Hydro,long Cultivable);
    private static Stats Measure(SuefPreparedFaultWorld world)
    {
        long sea=world.Geography.SeaLevelRaw;
        var land=world.GeometricTerrain.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
        var slopes=land.Select(t=>t.MeanGradient).OrderBy(v=>v).ToArray();
        double Q(int percent)=>slopes[(slopes.Length-1)*percent/100];
        return new(world.Sha256Hex,land.Average(t=>(double)(world.Relief.Center(t.Cell)-sea)),
            land.Max(t=>world.Relief.Center(t.Cell)-sea),Q(10),Q(50),Q(90),
            land.Count(t=>t.MaximumAngleDegrees>60d),land.Length,world.Rivers.Rivers.Count,
            world.NaturalEnergy.Rivers.Count,world.ConservedLakes!.ProductiveArea.Sum(a=>(long)a.CultivableMicro));
    }
}
