using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRegionalRoughnessTests
{
    [Fact]
    public void AllMorphologiesKeepIdentityForNeutralGainAndUseSeededContinuousGain()
    {
        const ulong seed=104729;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var gain=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        var replay=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        var gains=geometry.Cells.Select(c=>gain(c.Center)).ToArray();
        Assert.All(gains,g=>Assert.InRange(g,0.25d,4d));
        Assert.Equal(gains,geometry.Cells.Select(c=>replay(c.Center)).ToArray());
        Assert.Contains(gains,g=>g!=1d);
        Assert.Contains(gains,g=>g==1d);
        foreach(var model in Enum.GetValues<SuefPlanetMorphologyLab.Model>())
        {
            var parent=SuefPlanetMorphologyLab.CreateSampler(seed,model);
            var neutral=SuefRegionalMaturityLab.CreateRoughnessSampler(seed,model,enabled:false);
            var candidate=SuefRegionalMaturityLab.CreateRoughnessSampler(seed,model);
            int changed=0;
            foreach(var cell in geometry.Cells)
            {
                var p=cell.Center;
                double a=parent(p),b=candidate(p);
                Assert.Equal(a,neutral(p));
                Assert.True(double.IsFinite(b));
                if(gain(p)==1d)Assert.Equal(a,b);
                if(a!=b)changed++;
            }
            Assert.True(changed>0);
            Console.WriteLine(FormattableString.Invariant($"GA_ROUGHNESS_FIELD model={model} seed={seed} gain_min={gains.Min():F6} gain_max={gains.Max():F6} changed={changed}"));
        }
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(314159UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void ComparePreparedRegionalReliefOnMatchedWorlds(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var ordinary=SuefPreparedFaultWorld.Prepare(SuefNewGame.PrepareMorphologyAudit(config.World,model),true,calibration);
        long baseMs=clock.ElapsedMilliseconds;clock.Restart();
        var varied=SuefPreparedFaultWorld.Prepare(SuefNewGame.PrepareMorphologyAudit(config.World,model,regionalRoughness:true),true,calibration);
        long variedMs=clock.ElapsedMilliseconds;
        Assert.NotEqual(ordinary.Sha256Hex,varied.Sha256Hex);
        Assert.Equal(ordinary.Topology.Parameters,varied.Topology.Parameters);
        var gain=SuefRegionalMaturityLab.CreateRoughnessGain(seed);
        foreach(var (world,label,ms) in new[]{(ordinary,"control",baseMs),(varied,"regional",variedMs)})
        {
            Assert.Equal(world.Geography.Balance.InputRaw,world.Retention.Balance.InputRaw);
            Assert.Equal(world.Retention.Balance.InputRaw,world.Retention.Balance.CoastalRaw+world.Retention.Balance.LossRaw);
            Assert.Equal(world.Geography.Graph.Nodes.Count,world.Geography.Drainage.ReachedNodes);
            var land=world.GeometricTerrain.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
            Assert.NotEmpty(land);
            double area=land.Sum(t=>t.HorizontalArea);
            double Q(IEnumerable<double> values,double q)
            {
                var sorted=values.OrderBy(x=>x).ToArray();
                return sorted[(int)Math.Floor((sorted.Length-1)*q)];
            }
            double h(SuefGeometricTerrain.TileReading t)=>(world.Relief.Center(t.Cell)-world.Geography.SeaLevelRaw)/1_000_000d;
            int largestFlat=0;
            var flat=land.Where(t=>t.MaximumAngleDegrees<=10d).Select(t=>t.Cell).ToHashSet();
            while(flat.Count>0)
            {
                var first=flat.First();flat.Remove(first);
                var queue=new Queue<StrategicCellId>();queue.Enqueue(first);
                int n=0;
                while(queue.TryDequeue(out var at))
                {
                    n++;
                    foreach(var next in world.Topology.Cells[checked((int)at.Value-1)].AdjacentCellIds)
                        if(flat.Remove(next))queue.Enqueue(next);
                }
                largestFlat=Math.Max(largestFlat,n);
            }
            var production=SuefTierPrimaryProductionLab.Read(world,config.Rules.Production);
            var gains=land.Select(t=>gain(world.Geometry.GetCell(t.Cell).Center)).ToArray();
            Console.WriteLine(FormattableString.Invariant($"GA_ROUGHNESS_WORLD seed={seed} model={model} arm={label} land={land.Length} ocean={world.Geography.Ocean.Count} rivers={world.Rivers.Rivers.Count} runoff={world.Retention.Balance.InputRaw} loss={world.Retention.Balance.LossRaw} gain_min={gains.Min():F4} gain_max={gains.Max():F4} height50={Q(land.Select(h),.5):F4} height95={Q(land.Select(h),.95):F4} height_max={land.Max(h):F4} angle_max={land.Max(t=>t.MaximumAngleDegrees):F4} steep30={land.Count(t=>t.MaximumAngleDegrees>30)} steep45={land.Count(t=>t.MaximumAngleDegrees>45)} steep60={land.Count(t=>t.MaximumAngleDegrees>60)} mean_gradient90={Q(land.Select(t=>t.MeanGradient),.9):F4} rock_pct={100*land.Sum(t=>t.HorizontalArea*t.RockFraction)/area:F4} slope_loss_pct={100*land.Sum(t=>t.HorizontalArea*t.SlopeLossFraction)/area:F4} flat_largest={largestFlat} crops={production.Sum(t=>(decimal)t.Crops.Aggregate(0UL,(s,q)=>s+q))} wood={production.Sum(t=>(decimal)t.Wood)} stone={production.Sum(t=>(decimal)t.Stone)} prepare_ms={ms}"));
            _=new SuefPreparedFaultConsumers(world,config.Rules,100_000,allowVerifiedTierHydrology:true);
        }
        int flips=ordinary.Topology.Cells.Count(c=>ordinary.SurfaceAt(c.Id)!=varied.SurfaceAt(c.Id));
        Console.WriteLine($"GA_ROUGHNESS_COMPARE seed={seed} model={model} surface_changed={flips} cells={ordinary.Topology.Cells.Count}");
    }
}
