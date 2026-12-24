using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefSummitDiversityTests
{
    [Fact]
    public void SummitProfilesKeepPeakAndCompactSupportButHaveDifferentApexSlopes()
    {
        Assert.Equal(1d,TacticalIndependentScaleGenerator.SummitKernel(0d,false));
        Assert.Equal(1d,TacticalIndependentScaleGenerator.SummitKernel(0d,true));
        Assert.Equal(0d,TacticalIndependentScaleGenerator.SummitKernel(1d,false));
        Assert.Equal(0d,TacticalIndependentScaleGenerator.SummitKernel(1d,true));
        double smooth=1d,pointed=1d;
        for(int i=1;i<=100;i++)
        {
            double r=i/100d;
            double a=TacticalIndependentScaleGenerator.SummitKernel(r,false);
            double b=TacticalIndependentScaleGenerator.SummitKernel(r,true);
            Assert.InRange(a,0d,smooth);
            Assert.InRange(b,0d,pointed);
            Assert.True(b<=a);
            smooth=a;pointed=b;
        }
        const double h=.001d;
        double roundSlope=(1d-TacticalIndependentScaleGenerator.SummitKernel(h,false))/h;
        double pointedSlope=(1d-TacticalIndependentScaleGenerator.SummitKernel(h,true))/h;
        Assert.InRange(roundSlope,0d,.001d);
        Assert.InRange(pointedSlope,.49d,.51d);
    }

    [Fact]
    public void DiverseSummitsPreserveIndexedSamplingAndSeedReplay()
    {
        const ulong seed=271828UL;
        var indexed=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,indexed:true,broadMacro:true,
            includeMacro:false,diffuseDepressions:true,microCountMultiplier:2,diverseSummits:true);
        var brute=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,indexed:false,broadMacro:true,
            includeMacro:false,diffuseDepressions:true,microCountMultiplier:2,diverseSummits:true);
        var parent=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.CurrentParent);
        var candidate=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.DiverseSummits);
        var replay=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.DiverseSummits);
        // Deterministic spherical coverage independent of the generator's
        // private random stream. Include both polar extremes explicitly.
        int changed=0;
        for(int i=0;i<512;i++)
        {
            double z=2d*i/511d-1d,angle=i*Math.PI*(3d-Math.Sqrt(5d));
            double radial=Math.Sqrt(Math.Max(0d,1d-z*z));
            var p=new SphericalPoint3(radial*Math.Cos(angle),radial*Math.Sin(angle),z);
            Assert.Equal(brute(p),indexed(p));
            double a=parent(p),b=candidate(p);
            Assert.True(double.IsFinite(b));
            Assert.Equal(b,replay(p));
            // The modified positive impulses are never greater than
            // their old contribution. Roundoff in the sum is immaterial.
            Assert.True(b<=a+1e-12);
            if(a!=b)changed++;
        }
        Assert.True(changed>0);
    }

    [Fact]
    public void GeologicalEpochsWeatherTheSameEventWithoutMovingItsCenter()
    {
        var recent=SuefGeologicalHistory.Era.Recent;
        var middle=SuefGeologicalHistory.Era.Intermediate;
        var old=SuefGeologicalHistory.Era.Ancient;
        foreach(double sign in new[]{-1d,1d})
        {
            var r=SuefGeologicalHistory.Weather(sign,.1d,recent);
            var m=SuefGeologicalHistory.Weather(sign,.1d,middle);
            var a=SuefGeologicalHistory.Weather(sign,.1d,old);
            Assert.Equal((sign,.1d),r);
            Assert.True(r.Radius<m.Radius&&m.Radius<a.Radius);
            Assert.True(Math.Abs(r.Amplitude)>Math.Abs(m.Amplitude)&&Math.Abs(m.Amplitude)>Math.Abs(a.Amplitude));
            foreach(var p in new[]{r,m,a})
                Assert.Equal(sign*Math.Pow(Math.Sin(.05d),2),p.Amplitude*Math.Pow(Math.Sin(p.Radius/2d),2),12);
        }
        foreach(var era in Enum.GetValues<SuefGeologicalHistory.Era>())
        {
            Assert.Equal(1d,SuefGeologicalHistory.Kernel(0d,era,true));
            Assert.Equal(0d,SuefGeologicalHistory.Kernel(1d,era,true));
            double prior=1d;
            for(int i=1;i<=100;i++)
            {
                double h=SuefGeologicalHistory.Kernel(i/100d,era,true);
                Assert.InRange(h,0d,prior);prior=h;
            }
        }
        const double h0=.001d;
        double Slope(SuefGeologicalHistory.Era e)=>(1d-SuefGeologicalHistory.Kernel(h0,e,true))/h0;
        Assert.True(Slope(recent)>Slope(middle)&&Slope(middle)>Slope(old));
        var epochs=Enumerable.Range(0,400).Select(i=>SuefGeologicalHistory.EraAt(271828UL,i)).ToArray();
        Assert.Equal(3,epochs.Distinct().Count());
        Assert.Equal(epochs,Enumerable.Range(0,400).Select(i=>SuefGeologicalHistory.EraAt(271828UL,i)).ToArray());
    }

    [Fact]
    public void VolcanicChronologyPreservesFociAndDistinguishesExtinctHeatFromRelief()
    {
        const ulong seed=271828UL;
        var legacy=FoundationPlanetaryVolcanism.Generate(seed);
        var aged=FoundationPlanetaryVolcanism.Generate(seed,geologicalHistory:true);
        Assert.True(aged.UsesGeologicalHistory);
        Assert.False(legacy.UsesGeologicalHistory);
        Assert.Equal(legacy.Foci.Count,aged.Foci.Count);
        Assert.Equal(aged.Foci.ToArray(),FoundationPlanetaryVolcanism.Generate(seed,true).Foci.ToArray());
        Assert.Contains(aged.Foci,f=>f.HeatMicro==0&&f.PeakUpliftRaw>0);
        Assert.Contains(aged.Foci,f=>f.HeatMicro>0);
        foreach(var (a,b) in legacy.Foci.Zip(aged.Foci))
        {
            Assert.Equal(a,b with {HeatMicro=a.HeatMicro});
            Assert.InRange(b.HeatMicro,0,a.HeatMicro);
            if(SuefGeologicalHistory.FromAgeMicro(b.AgeMicro)==SuefGeologicalHistory.Era.Ancient)
                Assert.Equal(0,b.HeatMicro);
        }
        Assert.Equal(SuefGeologicalHistory.Era.Recent,SuefGeologicalHistory.FromAgeMicro(333333));
        Assert.Equal(SuefGeologicalHistory.Era.Intermediate,SuefGeologicalHistory.FromAgeMicro(333334));
        Assert.Equal(SuefGeologicalHistory.Era.Ancient,SuefGeologicalHistory.FromAgeMicro(666667));
    }

    [Fact]
    public void BankAwareIncisionLowersCommonOutletWithoutCreatingArtificialFaults()
    {
        const ulong seed=271828UL;
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(18,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var dense=SuefRegionalFaultLab.Project(topology,geometry,field,seed,true,true);
        var before=SuefFaultBankRelief.FromProjection(topology,field,dense);
        var edge=topology.Edges.First(e=>!before.IsSplit(e.Id));
        var p=before.Bank(edge.Id,edge.IncidentCellIds[0]);
        long crest=p.MidpointRaw;
        var cut=new SuefOutletIncision(edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],
            edge.Id,500_000,1_000_000,crest,crest-100,50);
        var after=before.ApplyIncisions(geometry,new[]{cut});
        Assert.Equal(crest-50,after.Bank(edge.Id,edge.IncidentCellIds[0]).MidpointRaw);
        Assert.Equal(crest-50,after.Bank(edge.Id,edge.IncidentCellIds[1]).MidpointRaw);
        Assert.Equal(crest,before.Bank(edge.Id,edge.IncidentCellIds[0]).MidpointRaw);
        var corners=new Dictionary<(StrategicCellId,StrategicVertexId),long>();
        foreach(var e in topology.Edges)
        {
            if(!before.IsSplit(e.Id))Assert.False(after.IsSplit(e.Id));
            foreach(var cell in e.IncidentCellIds)
            {
                var a=before.Bank(e.Id,cell);var b=after.Bank(e.Id,cell);
                for(int q=0;q<5;q++)
                {
                    Assert.True(b.At(q)<=a.At(q));
                    if(a.At(q)<=cut.BaseRaw)Assert.Equal(a.At(q),b.At(q));
                }
                for(int q=0;q<2;q++)
                {
                    var key=(cell,e.IncidentVertexIds[q]);
                    if(corners.TryGetValue(key,out long h))Assert.Equal(h,b.At(q*4));
                    else corners.Add(key,b.At(q*4));
                }
            }
        }
    }

    [Fact]
    public void GeologicalHistoryPreservesExactIndexedReplayAfterWeathering()
    {
        const ulong seed=271828UL;
        var indexed=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,indexed:true,broadMacro:true,
            includeMacro:true,diffuseDepressions:true,microCountMultiplier:2,geologicalHistory:true);
        var brute=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(seed,indexed:false,broadMacro:true,
            includeMacro:true,diffuseDepressions:true,microCountMultiplier:2,geologicalHistory:true);
        var history=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var replay=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var parent=SuefPlanetMorphologyLab.CreateSampler(seed,SuefPlanetMorphologyLab.Model.CurrentParent);
        int changed=0;
        for(int i=0;i<512;i++)
        {
            double z=2d*i/511d-1d,angle=i*Math.PI*(3d-Math.Sqrt(5d));
            double radius=Math.Sqrt(Math.Max(0d,1d-z*z));
            var p=new SphericalPoint3(radius*Math.Cos(angle),radius*Math.Sin(angle),z);
            Assert.Equal(brute(p),indexed(p));
            double value=history(p);
            Assert.True(double.IsFinite(value));
            Assert.Equal(value,replay(p));
            if(value!=parent(p))changed++;
        }
        Assert.True(changed>0);
    }

    [Theory]
    [InlineData(271828UL)]
    [InlineData(65537UL)]
    public void CompareSummitsOnMatchedFullPhysicalWorlds(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var results=new List<SuefPreparedFaultWorld>();
        foreach(var model in new[]{SuefPlanetMorphologyLab.Model.CurrentParent,SuefPlanetMorphologyLab.Model.DiverseSummits,SuefPlanetMorphologyLab.Model.GeologicalHistory})
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var world=SuefPreparedFaultWorld.Prepare(SuefNewGame.PrepareMorphologyAudit(config.World,model),true,calibration)
                .PrepareConservedLakes();
            long ms=watch.ElapsedMilliseconds;
            results.Add(world);
            Assert.Equal(23_042,world.Topology.Cells.Count);
            Assert.Equal(world.Geography.Graph.Nodes.Count,world.Geography.Drainage.ReachedNodes);
            Assert.Equal(world.Retention.Balance.InputRaw,world.Retention.Balance.CoastalRaw+world.Retention.Balance.LossRaw);
            Assert.All(world.Retention.Balance.Basins,b=>Assert.Equal(b.Balance.SupplyRaw,b.Balance.LossRaw+b.Balance.OutletRaw));
            var land=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
            Assert.NotEmpty(land);
            long H(StrategicCellId c)=>world.Relief.Center(c)-world.Geography.SeaLevelRaw;
            var peaks=land.Where(c=>c.AdjacentCellIds.All(n=>H(n)<H(c.Id))).ToArray();
            Assert.NotEmpty(peaks);
            double Contrast(StrategicCell c)=>H(c.Id)-c.AdjacentCellIds.Average(n=>(double)H(n));
            double Spread(StrategicCell c)=>c.AdjacentCellIds.Max(n=>H(n))-c.AdjacentCellIds.Min(n=>H(n));
            double Q(IEnumerable<double> values,double q)
            {
                var a=values.OrderBy(v=>v).ToArray();
                return a[(int)Math.Floor((a.Length-1)*q)];
            }
            var terrain=world.GeometricTerrain.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
            var lake=world.ConservedLakes!;
            var visibleRivers=lake.RiverReview.Reaches.Where(r=>r.Exposed.Count>0).ToArray();
            Assert.All(visibleRivers,r=>{
                Assert.NotEmpty(r.SurfaceBanks);
                Assert.All(r.SurfaceBanks,b=>Assert.All(b.Fractions,f=>Assert.True(f>0m&&f<=1m)));
            });
            Assert.All(lake.RiverReview.Reaches.Where(r=>r.Exposed.Count==0),r=>Assert.Empty(r.SurfaceBanks));
            Console.WriteLine($"GA_PHYSICAL_RIVER_COVERAGE seed={seed} model={model} exposed={visibleRivers.Length} incised={visibleRivers.Count(r=>r.Channel is not null)} surface_fallback={visibleRivers.Count(r=>r.Channel is null&&r.SurfaceBanks.Count>0)} unsupported={lake.RiverReview.UnsupportedBanks} parallel={lake.RiverReview.ParallelEdges}");
            if(model==SuefPlanetMorphologyLab.Model.GeologicalHistory)
            {
                var source=world.Donor.Surface.Source;
                var volcano=source.World.Volcanism!;
                Assert.True(volcano.Field.UsesGeologicalHistory);
                var sample=volcano.Field.CreateSampler();
                for(int i=0;i<world.Geometry.Cells.Count;i+=137)
                {
                    var v=sample(world.Geometry.Cells[i].Center);
                    Assert.Equal(volcano.GeothermalMicro[i],v.GeothermalMicro);
                    Assert.Equal(volcano.UpliftRaw[i],v.UpliftRaw);
                    Assert.Equal(volcano.DepressionRaw[i],v.DepressionRaw);
                }
                var field=source.SharedRelief!;
                var legacy=SuefRegionalFaultLab.Project(world.Topology,world.Geometry,field,seed,true);
                var aged=SuefRegionalFaultLab.Project(world.Topology,world.Geometry,field,seed,true,true);
                var repeat=SuefRegionalFaultLab.Project(world.Topology,world.Geometry,field,seed,true,true);
                var off=SuefRegionalFaultLab.Project(world.Topology,world.Geometry,field,seed,false,true);
                Assert.Equal(legacy.RegionalFaultCount,aged.RegionalFaultCount);
                Assert.Equal(aged.FaultEras.ToArray(),repeat.FaultEras.ToArray());
                Assert.Equal(aged.Boundaries.ToArray(),repeat.Boundaries.ToArray());
                Assert.All(off.Boundaries,b=>Assert.False(b.IsDiscontinuous));
                Assert.Equal(field.Tiles.Select(t=>t.CenterRaw),off.CenterElevationRaw);
                Assert.Null(field.OutletIncisions);
                var before=SuefFaultBankRelief.FromProjection(world.Topology,field,aged);
                int rank=source.World.Tiles.Count(t=>t.ElevationRaw<=source.World.SeaLevelRaw)-1;
                long sea=aged.CenterElevationRaw.OrderBy(h=>h).ElementAt(rank);
                Assert.Equal(sea,world.Geography.SeaLevelRaw);
                Assert.All(world.GeologicalIncisions,cut=>{
                    Assert.False(before.IsSplit(cut.Edge));
                    Assert.True(cut.BaseRaw>sea&&cut.DepthRaw>0&&cut.DepthRaw<=cut.CrestRaw-cut.BaseRaw);
                });
                var expected=before.ApplyIncisions(world.Geometry,world.GeologicalIncisions);
                foreach(var edge in world.Topology.Edges)
                {
                    if(!before.IsSplit(edge.Id))Assert.False(world.Relief.IsSplit(edge.Id));
                    foreach(var c in edge.IncidentCellIds)
                        for(int q=0;q<5;q++)
                        {
                            long old=before.Bank(edge.Id,c).At(q),actual=world.Relief.Bank(edge.Id,c).At(q);
                            Assert.Equal(expected.Bank(edge.Id,c).At(q),actual);
                            Assert.True(actual<=old);
                            if(old<=sea)Assert.Equal(old,actual);
                            else Assert.True(actual>sea);
                        }
                }
                foreach(var c in world.Topology.Cells)
                {
                    long actual=world.Relief.Center(c.Id);
                    Assert.Equal(expected.Center(c.Id),actual);
                    Assert.Equal(actual,world.Geography.Tiles[checked((int)c.Id.Value-1)].ElevationRaw);
                }
                var thermal=ExperimentalIceTemperatureComposer.Generate(world.Geometry,
                    world.Geography.Tiles.Select(t=>t.ElevationRaw).ToArray(),
                    world.Geography.Tiles.Select(t=>t.MoistureRaw).ToArray(),true,sea);
                Assert.Equal(thermal.ToArray(),world.Geography.Tiles.Select(t=>t.TemperatureRaw).ToArray());
                Console.WriteLine($"GA_GEOLOGICAL_CONSOLIDATION seed={seed} donor_sea={source.World.SeaLevelRaw} final_sea={sea} incisions={world.GeologicalIncisions.Count} total_depth={world.GeologicalIncisions.Sum(c=>c.DepthRaw)}");
                Console.WriteLine($"GA_GEOLOGICAL_EVENTS seed={seed} volcanoes={volcano.Field.Foci.Count} extinct={volcano.Field.Foci.Count(f=>f.HeatMicro==0)} heat_tiles={volcano.GeothermalMicro.Count(h=>h>0)} fault_eras={string.Join(",",aged.FaultEras)} legacy_jump_max={legacy.Boundaries.Max(b=>b.MaximumJumpRaw)} aged_jump_max={aged.Boundaries.Max(b=>b.MaximumJumpRaw)}");
            }
            foreach(var c in land)
            {
                var area=lake.ProductiveArea[checked((int)c.Id.Value-1)];
                Assert.Equal(1_000_000,area.WetMicro+area.DryMicro);
                Assert.Equal(area.DryMicro,area.CultivableMicro+area.DrySlopeLossMicro);
            }
            Console.WriteLine(FormattableString.Invariant($"GA_SUMMIT_WORLD seed={seed} model={model} land={land.Length} ocean={world.Geography.Ocean.Count} peaks={peaks.Length} peak_contrast50={Q(peaks.Select(Contrast),.5):F0} peak_contrast90={Q(peaks.Select(Contrast),.9):F0} peak_spread90={Q(peaks.Select(Spread),.9):F0} height95={Q(land.Select(c=>(double)H(c.Id)),.95):F0} height_max={land.Max(c=>H(c.Id))} steep60={terrain.Count(t=>t.MaximumAngleDegrees>60)} rock_pct={100*terrain.Sum(t=>t.HorizontalArea*t.RockFraction)/terrain.Sum(t=>t.HorizontalArea):F3} rivers={world.Rivers.Rivers.Count} lake_faces={lake.WetGeometry.Faces.Count} coast_faces={lake.CoastalFaces.Count} prepare_ms={ms}"));
        }
        foreach(var (world,model) in results.Skip(1).Zip(new[]{SuefPlanetMorphologyLab.Model.DiverseSummits,
            SuefPlanetMorphologyLab.Model.GeologicalHistory}))
        {
            Assert.Equal(results[0].Topology.Parameters,world.Topology.Parameters);
            Assert.NotEqual(results[0].Sha256Hex,world.Sha256Hex);
            int changed=results[0].Topology.Cells.Count(c=>results[0].Geography.Ocean.Contains(c.Id)!=world.Geography.Ocean.Contains(c.Id));
            Console.WriteLine($"GA_SUMMIT_COMPARISON seed={seed} model={model} changed_ocean_cells={changed}");
        }
    }
}
