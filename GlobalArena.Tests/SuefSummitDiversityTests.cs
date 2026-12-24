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

    [Theory]
    [InlineData(271828UL)]
    [InlineData(65537UL)]
    public void CompareSummitsOnMatchedFullPhysicalWorlds(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var results=new List<SuefPreparedFaultWorld>();
        foreach(var model in new[]{SuefPlanetMorphologyLab.Model.CurrentParent,SuefPlanetMorphologyLab.Model.DiverseSummits})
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
            foreach(var c in land)
            {
                var area=lake.ProductiveArea[checked((int)c.Id.Value-1)];
                Assert.Equal(1_000_000,area.WetMicro+area.DryMicro);
                Assert.Equal(area.DryMicro,area.CultivableMicro+area.DrySlopeLossMicro);
            }
            Console.WriteLine(FormattableString.Invariant($"GA_SUMMIT_WORLD seed={seed} model={model} land={land.Length} ocean={world.Geography.Ocean.Count} peaks={peaks.Length} peak_contrast50={Q(peaks.Select(Contrast),.5):F0} peak_contrast90={Q(peaks.Select(Contrast),.9):F0} peak_spread90={Q(peaks.Select(Spread),.9):F0} height95={Q(land.Select(c=>(double)H(c.Id)),.95):F0} height_max={land.Max(c=>H(c.Id))} steep60={terrain.Count(t=>t.MaximumAngleDegrees>60)} rock_pct={100*terrain.Sum(t=>t.HorizontalArea*t.RockFraction)/terrain.Sum(t=>t.HorizontalArea):F3} rivers={world.Rivers.Rivers.Count} lake_faces={lake.WetGeometry.Faces.Count} coast_faces={lake.CoastalFaces.Count} prepare_ms={ms}"));
        }
        Assert.Equal(results[0].Topology.Parameters,results[1].Topology.Parameters);
        Assert.NotEqual(results[0].Sha256Hex,results[1].Sha256Hex);
        int changed=results[0].Topology.Cells.Count(c=>results[0].Geography.Ocean.Contains(c.Id)!=results[1].Geography.Ocean.Contains(c.Id));
        Console.WriteLine($"GA_SUMMIT_COMPARISON seed={seed} changed_ocean_cells={changed}");
    }
}
