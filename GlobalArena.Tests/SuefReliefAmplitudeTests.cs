using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefReliefAmplitudeTests
{
    [Theory]
    [InlineData(150)]
    [InlineData(200)]
    public void SameDatumScalesEveryPhysicalBankWithoutInventingFaults(int percent)
    {
        const ulong seed=271828UL;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var shared=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var projection=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,true,geologicalHistory:true);
        const long datum=100_000L;
        var original=SuefFaultBankRelief.FromProjection(topology,shared,projection);
        var candidate=SuefFaultBankRelief.FromProjection(topology,shared,projection,percent,datum);
        long Expected(long h)=>checked(datum+(long)Math.Round((h-datum)*percent/100d,MidpointRounding.AwayFromZero));
        Assert.Equal(original.SplitEdges.ToArray(),candidate.SplitEdges.ToArray());
        Assert.Equal(original.ChangedCenterCount,candidate.ChangedCenterCount);
        Assert.Equal(original.CommonOverrideCount,candidate.CommonOverrideCount);
        foreach(var c in topology.Cells)Assert.Equal(Expected(original.Center(c.Id)),candidate.Center(c.Id));
        foreach(var edge in topology.Edges)
        {
            foreach(var c in edge.IncidentCellIds)
            {
                var a=original.Bank(edge.Id,c);var b=candidate.Bank(edge.Id,c);
                for(int i=0;i<5;i++)
                {
                    Assert.Equal(Expected(a.At(i)),b.At(i));
                    Assert.Equal(Math.Sign(a.At(i)-datum),Math.Sign(b.At(i)-datum));
                }
            }
            for(int i=1;i<=3;i++)
            {
                var a=original.Cross(edge.Id,edge.IncidentCellIds[0],i);
                var b=candidate.Cross(edge.Id,edge.IncidentCellIds[0],i);
                Assert.InRange(Math.Abs(b.JumpRaw-a.JumpRaw*percent/100d),0d,1d);
            }
        }
    }

    [Theory]
    [InlineData(1618033UL,96,150)]
    [InlineData(104729UL,48,200)]
    public void RecomposeActualAggressiveWorldAndExerciseConsumers(ulong seed,int physical,int percent)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true},
            SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var baseline=Measure(SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes());
        long baselineMs=clock.ElapsedMilliseconds;
        clock.Restart();
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration,percent).PrepareConservedLakes();
        var actual=Measure(world);
        long candidateMs=clock.ElapsedMilliseconds;
        Assert.Equal(percent,world.ReliefAmplitudePercent);
        Assert.Equal(baseline.Sea,actual.Sea);
        Assert.NotEqual(baseline.Hash,actual.Hash);
        Assert.True(actual.Peak>baseline.Peak);
        Assert.True(actual.MaxWall>baseline.MaxWall);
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
            $"GA_WORLDGEN21A seed={seed} physical={physical} amplitude={percent} peak={baseline.Peak}/{actual.Peak} wall={baseline.MaxWall}/{actual.MaxWall} steep60={baseline.Steep}/{actual.Steep} land={baseline.Land}/{actual.Land} rivers={baseline.Rivers}/{actual.Rivers} hydro={baseline.Hydro}/{actual.Hydro} cultivable={baseline.Cultivable}/{actual.Cultivable} ms={baselineMs}/{candidateMs} replay=true"));
    }

    private sealed record Stats(string Hash,long Sea,long Peak,long MaxWall,int Steep,int Land,int Rivers,int Hydro,long Cultivable);
    private static Stats Measure(SuefPreparedFaultWorld world)
    {
        long sea=world.Geography.SeaLevelRaw;
        long wall=world.Relief.SplitEdges.SelectMany(id=>{
            var e=world.Topology.Edges[checked((int)id.Value-1)];
            return Enumerable.Range(1,3).Select(i=>Math.Abs(world.Relief.Cross(id,e.IncidentCellIds[0],i).JumpRaw));
        }).DefaultIfEmpty().Max();
        return new(world.Sha256Hex,sea,world.Geography.Tiles.Max(t=>t.ElevationRaw)-sea,wall,
            world.GeometricTerrain.Count(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land&&t.MaximumAngleDegrees>60d),
            world.Topology.Cells.Count(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land),world.Rivers.Rivers.Count,
            world.NaturalEnergy.Rivers.Count,world.ConservedLakes!.ProductiveArea.Sum(a=>(long)a.CultivableMicro));
    }
}
