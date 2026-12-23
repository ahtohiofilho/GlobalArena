using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRegionalRoughnessTests
{
    [Theory]
    [InlineData(0,10,20,-1,0)]
    [InlineData(0,10,20,5,125000)]
    [InlineData(0,10,20,10,500000)]
    [InlineData(0,10,20,15,875000)]
    [InlineData(0,10,20,20,1000000)]
    [InlineData(0,0,10,5,750000)]
    [InlineData(0,10,10,5,250000)]
    [InlineData(10,10,10,10,0)]
    [InlineData(10,10,10,11,1000000)]
    public void WetTriangleFractionUsesLinearSurface(long a,long b,long c,long stage,int expected)
    {
        Assert.Equal(expected,SuefGeometricProductiveArea.WetAreaMicro(a,b,c,stage));
        Assert.Equal(expected,SuefGeometricProductiveArea.WetAreaMicro(c,a,b,stage));
    }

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
            AuditRetainedArea(world,label,seed,model);
            if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
                AuditReportedFrozenShore(world,label);
        }
        int flips=ordinary.Topology.Cells.Count(c=>ordinary.SurfaceAt(c.Id)!=varied.SurfaceAt(c.Id));
        Console.WriteLine($"GA_ROUGHNESS_COMPARE seed={seed} model={model} surface_changed={flips} cells={ordinary.Topology.Cells.Count}");
    }

    private static void AuditRetainedArea(SuefPreparedFaultWorld world,string arm,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        const int scale=SuefGeometricProductiveArea.Scale;
        var fringe=SuefRetainedLakeFringe.Read(world);
        var areas=SuefGeometricProductiveArea.ReadRetainedArea(world,fringe);
        var land=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        foreach(var cell in land)
        {
            int i=I(cell.Id);var a=areas[i];
            Assert.Equal(scale,a.WetMicro+a.DryMicro);
            Assert.Equal(a.DryMicro,a.CultivableMicro+a.DrySlopeLossMicro);
            Assert.InRange(a.WetMicro,0,scale);
            Assert.InRange(a.DrySlopeLossMicro,0,world.SlopeLossMicro[i]+1);
            Assert.InRange(a.CultivableMicro,0,scale-world.SlopeLossMicro[i]+1);
            if(a.WetMicro==0)Assert.InRange(a.CultivableMicro,scale-world.SlopeLossMicro[i]-1,scale-world.SlopeLossMicro[i]+1);
        }
        double total=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea);
        double wet=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*areas[I(c.Id)].WetMicro/scale);
        double cultivable=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*areas[I(c.Id)].CultivableMicro/scale);
        double prior=land.Sum(c=>world.GeometricTerrain[I(c.Id)].HorizontalArea*(scale-world.SlopeLossMicro[I(c.Id)])/scale);
        Console.WriteLine(FormattableString.Invariant($"GA_RETAINED_AREA seed={seed} model={model} arm={arm} land={land.Length} fringe_faces={fringe.Count} affected={land.Count(c=>areas[I(c.Id)].WetMicro>0)} wet_pct={100*wet/total:F6} cultivable_before_pct={100*prior/total:F6} cultivable_after_pct={100*cultivable/total:F6}"));
        if(seed==104729UL&&model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var id=new StrategicCellId(20823);int i=I(id);var a=areas[i];
            Assert.InRange(a.WetMicro,1,scale-1);
            Assert.Equal(SuefTerrainKind.FrozenMountain,world.Soil[i].Terrain);
            Console.WriteLine($"GA_RETAINED_AREA_TARGET arm={arm} tile=20823 wet={a.WetMicro} dry={a.DryMicro} cultivable={a.CultivableMicro} dry_slope_loss={a.DrySlopeLossMicro} prior_cultivable={scale-world.SlopeLossMicro[i]}");
        }
    }

    // Local reproduction from the user's exact two selected cells.
    // Read only, on both already-prepared A/B worlds. Do not equate a
    // dry-classified tile with an everywhere dry physical fan.
    private static void AuditReportedFrozenShore(SuefPreparedFaultWorld world,string arm)
    {
        var ice=new StrategicCellId(20822);
        var land=new StrategicCellId(20823);
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var topology=world.Topology;
        var edge=Assert.Single(topology.Cells[I(ice)].IncidentEdgeIds
            .Select(id=>topology.Edges[checked((int)id.Value-1)]),
            e=>e.IncidentCellIds.Contains(land));
        var geo=world.Geography;
        var retained=world.Retention.Retained.ToDictionary(r=>r.Cell);
        var spill=world.Retention.Spill.ToDictionary(r=>r.Cell);
        var basins=geo.Basins.Basins.ToDictionary(b=>b.Id);
        var owners=basins.Values.SelectMany(b=>b.Nodes.Select(n=>(Node:n,Basin:b.Id)))
            .ToDictionary(x=>x.Node,x=>x.Basin);
        var balances=world.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance);
        var local=topology.Cells[I(ice)].AdjacentCellIds.Concat(topology.Cells[I(land)].AdjacentCellIds)
            .Append(ice).Append(land).Distinct().OrderBy(id=>id.Value).ToArray();
        string Foot(SuefTierRetentionFootprintLab.Footprint? row)=>row is null?"none":
            $"basin:{row.Basin},covered:{row.CoveredCorners},connected:{row.ConnectedCorners}/{row.TotalCorners},depth2:{row.DepthSumRaw},terrain:{row.Terrain}";
        Console.WriteLine($"GA_FROZEN_SHORE arm={arm} edge={edge.Id.Value} split={world.Relief.IsSplit(edge.Id)} sea={geo.SeaLevelRaw} min_lake_depth2={world.Donor.Surface.GeometryProfile.MinimumLakeDepthSumRaw}");
        foreach(var id in local)
        {
            var t=geo.Tiles[I(id)];
            string water=world.WaterGeometry.Tiles.TryGetValue(id,out var wet)?$"{wet.LevelSumRaw},open:{wet.Open}":"none";
            Console.WriteLine($"GA_FROZEN_TILE arm={arm} tile={id.Value} terrain={world.Soil[I(id)].Terrain} ocean={geo.Ocean.Contains(id)} center={world.Relief.Center(id)} temp={t.TemperatureRaw} stage2={water} retained={Foot(retained.GetValueOrDefault(id))} spill={Foot(spill.GetValueOrDefault(id))}");
        }
        foreach(var id in new[]{ice,land})
        {
            var profile=world.Relief.Bank(edge.Id,id);
            Console.WriteLine($"GA_FROZEN_BANK arm={arm} tile={id.Value} edge={edge.Id.Value} height={string.Join(",",Enumerable.Range(0,5).Select(profile.At))}");
            foreach(var v in topology.Cells[I(id)].IncidentVertexIds)
            {
                if(!geo.Graph.CornerNodes!.TryGetValue((v,id),out int node))continue;
                int owner=owners.GetValueOrDefault(node,-1);
                var n=geo.Graph.Nodes[node];
                Console.WriteLine($"GA_FROZEN_CORNER arm={arm} tile={id.Value} vertex={v.Value} node={node} floor2={n.FloorSumRaw} escape2={geo.Drainage.EscapeLevels[node]} basin={owner} coast={n.Coast}");
            }
        }
        var relevantBasins=local.SelectMany(id=>topology.Cells[I(id)].IncidentVertexIds
            .Where(v=>geo.Graph.CornerNodes!.ContainsKey((v,id)))
            .Select(v=>owners.GetValueOrDefault(geo.Graph.CornerNodes![(v,id)],-1)))
            .Where(id=>id>=0).Distinct().OrderBy(id=>id);
        foreach(int id in relevantBasins)
        {
            var b=basins[id];var balance=balances[id];var outlet=geo.Graph.Links[b.OutletLink];
            Console.WriteLine($"GA_FROZEN_BASIN arm={arm} basin={id} stage2={balance.LevelSumRaw} spill2={b.LevelSumRaw} outlet_sill2={outlet.SillSumRaw} supply={balance.SupplyRaw} loss={balance.LossRaw} outlet={balance.OutletRaw} area={balance.AreaMicro} storage={balance.StorageSumRaw}");
        }
        if(world.WaterGeometry.Tiles.TryGetValue(ice,out var waterTile))
        {
            long stage=waterTile.LevelSumRaw;
            var a=world.Relief.Bank(edge.Id,ice);var b=world.Relief.Bank(edge.Id,land);
            var da=Enumerable.Range(0,5).Select(i=>stage-2L*a.At(i)).ToArray();
            var db=Enumerable.Range(0,5).Select(i=>stage-2L*b.At(i)).ToArray();
            Console.WriteLine($"GA_FROZEN_BOUNDARY arm={arm} stage2={stage} ice_depth2={string.Join(",",da)} neighbor_depth2={string.Join(",",db)} both_below_samples={da.Zip(db,(x,y)=>x>0&&y>0).Count(x=>x)} neighbor_center_depth2={stage-2L*world.Relief.Center(land)}");
        }
    }

}
