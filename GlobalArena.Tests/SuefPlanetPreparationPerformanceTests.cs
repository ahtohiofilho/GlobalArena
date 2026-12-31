using System.Diagnostics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPlanetPreparationPerformanceTests
{
    private sealed record Run(string Donor,string World,WorldStateHash Genesis,long Elapsed,long Allocated,
        int Gc0,int Gc1,int Gc2,IReadOnlyList<SuefPreparationProfiler.Sample> Phases);

    // Pre-optimization partition and integration implementation.
    private static decimal LogSeries(decimal x)
    {
        decimal t=(x-1m)/(x+1m),square=t*t,term=t,sum=t;
        for(int i=3;i<=61;i+=2){term*=square;sum+=term/i;}
        return 2m*sum;
    }
    private static readonly decimal Ln2=LogSeries(2m);
    private static decimal LogRatio(decimal ratio)
    {
        int powers=0;
        while(ratio>2m){ratio/=2m;powers++;}
        return powers*Ln2+LogSeries(ratio);
    }

    // Average of d/(d+d0) on a linear wet interval. Depths and d0
    // use the same doubled raw units. For shallow sections use the
    // midpoint series to avoid subtracting nearly equal logarithms.
    private static decimal MeanDepthResponse(decimal a,decimal b,decimal d0)
    {
        decimal lo=Math.Min(a,b),hi=Math.Max(a,b);
        if(lo==hi)return lo/(lo+d0);
        decimal mean=(lo+hi)/2m;
        decimal t=(hi-lo)/(lo+hi+2m*d0);
        if(t<=0.25m)
        {
            decimal square=t*t,term=square,excess=0m;
            for(int i=3;i<=49;i+=2){excess+=term/i;term*=square;}
            return Math.Clamp((mean-d0*excess)/(mean+d0),0m,1m);
        }
        return Math.Clamp(1m-d0*LogRatio((hi+d0)/(lo+d0))/(hi-lo),0m,1m);
    }

    private static SuefGeometricWater.Section LegacyMeasure(long lengthMicro,long a0,long a1,long b0,long b1,long? depthReferenceMicro)
    {
        if(lengthMicro<=0)throw new ArgumentOutOfRangeException(nameof(lengthMicro));
        var cuts=new SortedSet<decimal>{0m,1m};
        void Zero(decimal x,decimal y)
        {
            if((x<0m&&y>0m)||(x>0m&&y<0m))cuts.Add(x/(x-y));
        }
        Zero(a0,a1);Zero(b0,b1);Zero((decimal)a0-b0,(decimal)a1-b1);
        decimal D(decimal t)=>Math.Max(0m,Math.Min(a0+((decimal)a1-a0)*t,b0+((decimal)b1-b0)*t));
        var fs=cuts.ToArray();
        decimal width=0m,integral=0m,maximum=0m,effective=0m;
        for(int i=0;i+1<fs.Length;i++)
        {
            decimal f=fs[i],g=fs[i+1],l=D(f),h=D(g);
            if(D((f+g)/2m)<=0m)continue;
            width+=g-f;integral+=(g-f)*(l+h)/2m;
            if(depthReferenceMicro is { } d0)effective+=(g-f)*MeanDepthResponse(l,h,2m*d0);
            maximum=Math.Max(maximum,Math.Max(l,h));
        }
        return new(checked((long)decimal.Floor(lengthMicro*width)),
            checked((long)decimal.Floor(maximum)),
            checked((long)decimal.Floor(lengthMicro*integral/(2m*SuefGeometricTerrain.HeightRawPerUnit))))
            {EffectiveWidthMicro=depthReferenceMicro.HasValue?
                checked((long)decimal.Floor(lengthMicro*Math.Min(width,effective))):null,
                EffectiveWidthPico=depthReferenceMicro.HasValue?
                    checked((long)decimal.Floor(lengthMicro*Math.Min(width,effective)*SuefGeometricWater.PicoPerMicro)):null};
    }


    private static void VerifyWaterPartitions()
    {
        var random=new Random(170817);
        void Check(long a0,long a1,long b0,long b1,long length,long reference)
        {
            Assert.Equal(LegacyMeasure(length,a0,a1,b0,b1,null),SuefGeometricWater.Measure(length,a0,a1,b0,b1));
            Assert.Equal(LegacyMeasure(length,a0,a1,b0,b1,reference),SuefGeometricWater.MeasureEffective(length,a0,a1,b0,b1,reference));
        }
        foreach(long a0 in new long[]{-10,0,10})
        foreach(long a1 in new long[]{-10,0,10})
        foreach(long b0 in new long[]{-10,0,10})
        foreach(long b1 in new long[]{-10,0,10})
            Check(a0,a1,b0,b1,10001,3);
        for(int i=0;i<2000;i++)
            Check(random.NextInt64(-10_000_000,10_000_001),random.NextInt64(-10_000_000,10_000_001),
                random.NextInt64(-10_000_000,10_000_001),random.NextInt64(-10_000_000,10_000_001),
                random.NextInt64(1,1_000_001),random.NextInt64(1,1_000_001));
    }

    [Fact]
    public void MoistureSupportAndControlReusePreserveExactFields()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        // Use the existing public prepared-world geometry, outside all
        // timed comparisons; the low-level generator is internal to World.
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var geometry=donor.PhysicalGeometry;
        var small=donor.RegionalTopology;
        var warm=donor.RegionalGeometry;
        foreach(bool fast in new[]{false,true})
            _=ExperimentalRandomMoisturePatchGenerator.GenerateForAudit(warm,104729UL,fast);
        foreach(ulong seed in new[]{104729UL,20261013UL,20261014UL})
        {
            long[]? expected=null;
            foreach(bool fast in seed==20261013UL?new[]{true,false}:new[]{false,true})
            {
                long start=Stopwatch.GetTimestamp();
                var result=ExperimentalRandomMoisturePatchGenerator.GenerateForAudit(geometry,seed,fast).ToArray();
                long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if(expected is null)expected=result;else Assert.Equal(expected,result);
                Console.WriteLine($"GA_MOISTURE_SUPPORT seed={seed} fast={fast} cells={result.Length} elapsed_us={elapsed}");
            }
        }
        // Same G48 geometry and original impulse accumulation order.
        // Compare raw double bits, not only rounded elevation.
        var points=geometry.Cells.Select(c=>c.Center)
            .Concat(geometry.Vertices.Where((_,i)=>i%11==0).Select(v=>v.Position))
            .Concat(new[]{new SphericalPoint3(0,0,1),new SphericalPoint3(0,0,-1),
                new SphericalPoint3(1,0,0),new SphericalPoint3(0,1,0)}).ToArray();
        foreach(var sample in new[]{(Seed:104729UL,Broad:true,Macro:false,Diffuse:true,Multiplier:2),
            (Seed:20261013UL,Broad:true,Macro:true,Diffuse:false,Multiplier:1),
            (Seed:20261014UL,Broad:false,Macro:true,Diffuse:true,Multiplier:2)})
        {
            long[]? expected=null;
            foreach(bool indexed in sample.Seed==20261013UL?new[]{true,false}:new[]{false,true})
            {
                var sampler=TacticalIndependentScaleGenerator.CreateRawSamplerForAudit(sample.Seed,indexed,
                    sample.Broad,sample.Macro,sample.Diffuse,sample.Multiplier);
                _=sampler(points[0]);
                long start=Stopwatch.GetTimestamp();
                var bits=points.Select(p=>BitConverter.DoubleToInt64Bits(sampler(p))).ToArray();
                long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if(expected is null)expected=bits;else Assert.Equal(expected,bits);
                Console.WriteLine($"GA_RELIEF_SUPPORT seed={sample.Seed} indexed={indexed} points={points.Length} elapsed_us={elapsed}");
            }
        }
        foreach(var mode in new[]{SuefHistoricalTerrainAudit.Mode.HistoricalRadial,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean})
        {
            var old=SuefHistoricalTerrainAudit.Generate(small,104729UL,mode,35,
                config.World.Retention,config.World.RetentionLossRaw,reuseControlMoisture:false);
            var next=SuefHistoricalTerrainAudit.Generate(small,104729UL,mode,35,
                config.World.Retention,config.World.RetentionLossRaw);
            Assert.Equal(old.World.SeaLevelRaw,next.World.SeaLevelRaw);
            Assert.Equal(old.World.Tiles.ToArray(),next.World.Tiles.ToArray());
            Assert.Equal(old.SharedRelief!.Tiles.ToArray(),next.SharedRelief!.Tiles.ToArray());
            Assert.Equal(old.SharedRelief.Boundaries.ToArray(),next.SharedRelief.Boundaries.ToArray());
            Assert.Equal(old.SharedRelief.VertexElevationRaw.ToArray(),next.SharedRelief.VertexElevationRaw.ToArray());
            Assert.Equal(old.TileLiquidRunoffRaw.ToArray(),next.TileLiquidRunoffRaw.ToArray());
            Assert.Equal(old.TotalLiquidRunoffRaw,next.TotalLiquidRunoffRaw);
            foreach(var edge in small.Edges)Assert.Equal(old.SillSumRaw(edge.Id),next.SillSumRaw(edge.Id));
        }
    }

    [Fact]
    public void AquaticIntegrationReusePreservesAllSections()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var geometry=world.Geometry;
        var topology=world.Topology;
        var relief=world.Relief;
        void Equivalent(SuefGeometricWater.Reading a,SuefGeometricWater.Reading b)
        {
            Assert.Equal(a.Tiles.Count,b.Tiles.Count);Assert.Equal(a.Borders.Count,b.Borders.Count);
            foreach(var pair in a.Tiles)
            {
                var x=pair.Value;var y=b.Tiles[pair.Key];
                Assert.Equal(x with {Faces=y.Faces,Seams=y.Seams},y);
                Assert.Equal(x.Faces.ToArray(),y.Faces.ToArray());
                Assert.Equal(x.Seams.ToArray(),y.Seams.ToArray());
            }
            foreach(var pair in a.Borders)
            {
                var x=pair.Value;var y=b.Borders[pair.Key];
                Assert.Equal(x with {Quarters=y.Quarters},y);
                Assert.Equal(x.Quarters.ToArray(),y.Quarters.ToArray());
            }
        }
        SuefGeometricWater.Reading Read(long? d0,bool optimize,bool reuseRadial=true)
            =>SuefGeometricWater.ReadForAudit(topology,geometry,relief,world.Geography,world.Retention,world.Soil,d0,optimize,reuseRadial);
        // Both precisions retain every face, seam and border field.
        // Same immutable donor and geometry; warm both paths before timing.
        Equivalent(Read(null,false),Read(null,true));
        const long reference=10_000;
        Equivalent(Read(reference,false),Read(reference,true));
        // Isolate this increment from all earlier integration optimizations.
        Equivalent(Read(null,true,false),Read(null,true,true));
        Equivalent(Read(reference,true,false),Read(reference,true,true));
        var oldTimes=new List<long>();var newTimes=new List<long>();
        var oldBytes=new List<long>();var newBytes=new List<long>();
        for(int i=0;i<3;i++)
        {
            SuefGeometricWater.Reading? first=null;
            foreach(bool reuse in i%2==0?new[]{false,true}:new[]{true,false})
            {
                long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                var reading=Read(reference,true,reuse);
                long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
                (reuse?newTimes:oldTimes).Add(elapsed);
                (reuse?newBytes:oldBytes).Add(allocated);
                Console.WriteLine($"GA_STARTUP_RADIAL_CUT_SAMPLE sample={i+1} reuse={reuse} elapsed_us={elapsed} thread_alloc_bytes={allocated} tiles={reading.Tiles.Count} borders={reading.Borders.Count}");
                if(first is null)first=reading;else Equivalent(first,reading);
            }
        }
        Console.WriteLine($"GA_STARTUP_RADIAL_CUT_TOTAL reference_median_us={oldTimes.OrderBy(v=>v).ElementAt(1)} optimized_median_us={newTimes.OrderBy(v=>v).ElementAt(1)} reference_median_alloc={oldBytes.OrderBy(v=>v).ElementAt(1)} optimized_median_alloc={newBytes.OrderBy(v=>v).ElementAt(1)} parity=true");
    }

    [Theory]
    [InlineData(104729UL,false)]
    [InlineData(920218352UL,true)]
    public void ExactSlopeReusePreservesEveryTile(ulong seed,bool history)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            history?SuefPlanetMorphologyLab.Model.GeologicalHistory:SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,compressHighRelief:history);
        var topology=world.Topology;var geometry=world.Geometry;var relief=world.Relief;
        IReadOnlyList<int> Read(bool optimize)=>SuefGeometricProductiveArea.ReadForAudit(topology,geometry,relief,optimize);
        var expected=Read(false).ToArray();
        Assert.Equal(expected,Read(true).ToArray());
        Assert.Equal(expected,world.SlopeLossMicro.ToArray());
        Assert.Contains(expected,x=>x>0&&x<SuefGeometricProductiveArea.Scale);
        var times=new[]{new List<long>(),new List<long>()};
        var allocations=new[]{new List<long>(),new List<long>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var actual=Read(mode==1);
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Assert.Equal(expected,actual.ToArray());
            times[mode].Add(elapsed);allocations[mode].Add(allocated);
        }
        long Median(List<long> values)=>values.OrderBy(v=>v).ElementAt(1);
        Console.WriteLine($"GA_STARTUP_SLOPE_TOTAL seed={seed} history={history} tiles={expected.Length} reference_median_us={Median(times[0])} optimized_median_us={Median(times[1])} reference_median_alloc={Median(allocations[0])} optimized_median_alloc={Median(allocations[1])} parity=true");
    }

    [Theory]
    [InlineData(104729UL,false)]
    [InlineData(920218352UL,true)]
    public void DatumCenterReusePreservesEveryPhysicalSample(ulong seed,bool history)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var topology=GoldbergStrategicTopologyGenerator.Generate(config.World.Physical);
        SuefEdgeDrainageCandidate Read(bool reuse)=>SuefHistoricalTerrainAudit.Generate(topology,seed,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefConnectedOcean,35,
            config.World.Retention,config.World.RetentionLossRaw,
            morphology:history?SuefPlanetMorphologyLab.Model.GeologicalHistory:SuefPlanetMorphologyLab.Model.CurrentParent,
            reuseDatumCenters:reuse);
        // Warm and compare the actual full-resolution donor on one geometry.
        var expected=Read(false);
        void Equivalent(SuefEdgeDrainageCandidate actual)
        {
            Assert.Equal(expected.World.SeaLevelRaw,actual.World.SeaLevelRaw);
            Assert.Equal(expected.World.Tiles.ToArray(),actual.World.Tiles.ToArray());
            Assert.Equal(expected.SharedRelief!.Tiles.ToArray(),actual.SharedRelief!.Tiles.ToArray());
            Assert.Equal(expected.SharedRelief.Boundaries.ToArray(),actual.SharedRelief.Boundaries.ToArray());
            Assert.Equal(expected.SharedRelief.VertexElevationRaw.ToArray(),actual.SharedRelief.VertexElevationRaw.ToArray());
            Assert.Equal(expected.TileLiquidRunoffRaw.ToArray(),actual.TileLiquidRunoffRaw.ToArray());
            Assert.Equal(expected.TotalLiquidRunoffRaw,actual.TotalLiquidRunoffRaw);
            foreach(var edge in topology.Edges)Assert.Equal(expected.SillSumRaw(edge.Id),actual.SillSumRaw(edge.Id));
        }
        Equivalent(Read(true));
        var times=new[]{new List<long>(),new List<long>()};
        var allocations=new[]{new List<long>(),new List<long>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var actual=Read(mode==1);
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Equivalent(actual);
            times[mode].Add(elapsed);allocations[mode].Add(allocated);
        }
        long Median(List<long> values)=>values.OrderBy(v=>v).ElementAt(1);
        Console.WriteLine($"GA_STARTUP_DATUM_TOTAL seed={seed} history={history} tiles={topology.Cells.Count} reference_median_us={Median(times[0])} optimized_median_us={Median(times[1])} reference_median_alloc={Median(allocations[0])} optimized_median_alloc={Median(allocations[1])} parity=true");
    }

    [Theory]
    [InlineData(96,0)]
    [InlineData(12,12)]
    [InlineData(0,12)]
    public void TopologyIncidenceReusePreservesCanonicalEntities(int m,int n)
    {
        var parameters=new GoldbergParameters(m,n);
        StrategicTopology Read(bool optimize)=>GoldbergStrategicTopologyGenerator.GenerateForAudit(parameters,optimize);
        var expected=Read(false);
        void Equivalent(StrategicTopology actual)
        {
            Assert.Equal(expected.Parameters,actual.Parameters);
            Assert.Equal(expected.Cells.Count,actual.Cells.Count);
            Assert.Equal(expected.Edges.Count,actual.Edges.Count);
            Assert.Equal(expected.Vertices.Count,actual.Vertices.Count);
            for(int i=0;i<expected.Cells.Count;i++)
            {
                var a=expected.Cells[i];var b=actual.Cells[i];
                Assert.Equal(a.Id,b.Id);Assert.Equal(a.Kind,b.Kind);
                Assert.Equal(a.AdjacentCellIds.ToArray(),b.AdjacentCellIds.ToArray());
                Assert.Equal(a.IncidentEdgeIds.ToArray(),b.IncidentEdgeIds.ToArray());
                Assert.Equal(a.IncidentVertexIds.ToArray(),b.IncidentVertexIds.ToArray());
            }
            for(int i=0;i<expected.Edges.Count;i++)
            {
                var a=expected.Edges[i];var b=actual.Edges[i];
                Assert.Equal(a.Id,b.Id);
                Assert.Equal(a.IncidentCellIds.ToArray(),b.IncidentCellIds.ToArray());
                Assert.Equal(a.IncidentVertexIds.ToArray(),b.IncidentVertexIds.ToArray());
            }
            for(int i=0;i<expected.Vertices.Count;i++)
            {
                var a=expected.Vertices[i];var b=actual.Vertices[i];
                Assert.Equal(a.Id,b.Id);
                Assert.Equal(a.IncidentCellIds.ToArray(),b.IncidentCellIds.ToArray());
                Assert.Equal(a.IncidentEdgeIds.ToArray(),b.IncidentEdgeIds.ToArray());
            }
        }
        Equivalent(Read(true));
        var times=new[]{new List<long>(),new List<long>()};
        var allocations=new[]{new List<long>(),new List<long>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var actual=Read(mode==1);
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Equivalent(actual);
            times[mode].Add(elapsed);allocations[mode].Add(allocated);
        }
        long Median(List<long> values)=>values.OrderBy(v=>v).ElementAt(1);
        Console.WriteLine($"GA_STARTUP_TOPOLOGY_TOTAL m={m} n={n} cells={expected.Cells.Count} edges={expected.Edges.Count} vertices={expected.Vertices.Count} reference_median_us={Median(times[0])} optimized_median_us={Median(times[1])} reference_median_alloc={Median(allocations[0])} optimized_median_alloc={Median(allocations[1])} parity=true");
    }

    [Theory]
    [InlineData(96,0)]
    [InlineData(12,12)]
    [InlineData(3,2)]
    public void SphericalGeometryReusePreservesExactCanonicalGeometry(int m,int n)
    {
        var parameters=new GoldbergParameters(m,n);
        StrategicTopology NewTopology()=>GoldbergStrategicTopologyGenerator.Generate(parameters);
        var warm=NewTopology();
        var expected=warm.ReadSphericalGeometryForAudit(false);
        static void Point(SphericalPoint3 a,SphericalPoint3 b)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.X),BitConverter.DoubleToInt64Bits(b.X));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Y),BitConverter.DoubleToInt64Bits(b.Y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Z),BitConverter.DoubleToInt64Bits(b.Z));
        }
        void Equivalent(StrategicSphericalGeometry actual)
        {
            Assert.Equal(expected.Cells.Count,actual.Cells.Count);
            Assert.Equal(expected.Vertices.Count,actual.Vertices.Count);
            for(int i=0;i<expected.Cells.Count;i++)
            {
                var a=expected.Cells[i];var b=actual.Cells[i];
                Assert.Equal(a.CellId,b.CellId);Point(a.Center,b.Center);
                Assert.Equal(a.BoundaryVertexIds.ToArray(),b.BoundaryVertexIds.ToArray());
            }
            for(int i=0;i<expected.Vertices.Count;i++)
            {
                var a=expected.Vertices[i];var b=actual.Vertices[i];
                Assert.Equal(a.VertexId,b.VertexId);Point(a.Position,b.Position);
            }
        }
        var first=warm.ReadSphericalGeometryForAudit(true);
        Equivalent(first);
        Assert.Same(first,warm.ReadSphericalGeometryForAudit(true));
        Assert.NotSame(first,expected);
        var other=NewTopology();
        var concurrent=new StrategicSphericalGeometry[4];
        Parallel.For(0,concurrent.Length,i=>concurrent[i]=other.ReadSphericalGeometryForAudit(true));
        Assert.All(concurrent,row=>Assert.Same(concurrent[0],row));
        Assert.NotSame(first,concurrent[0]);
        Equivalent(concurrent[0]);
        // Actual startup requests the same geometry for terrain, boards
        // and the prepared world. Include the initial cold construction;
        // topology generation is outside the measured geometry interval.
        var times=new[]{new List<long>(),new List<long>()};
        var allocations=new[]{new List<long>(),new List<long>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            var topology=NewTopology();
            var rows=new StrategicSphericalGeometry[3];
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            for(int j=0;j<rows.Length;j++)rows[j]=topology.ReadSphericalGeometryForAudit(mode==1);
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            foreach(var row in rows)Equivalent(row);
            if(mode==1)Assert.All(rows,row=>Assert.Same(rows[0],row));
            else {Assert.NotSame(rows[0],rows[1]);Assert.NotSame(rows[1],rows[2]);}
            times[mode].Add(elapsed);allocations[mode].Add(allocated);
        }
        long Median(List<long> values)=>values.OrderBy(v=>v).ElementAt(1);
        Console.WriteLine($"GA_STARTUP_SPHERICAL_TOTAL m={m} n={n} cells={expected.Cells.Count} requests=3 reference_median_us={Median(times[0])} optimized_median_us={Median(times[1])} reference_median_alloc={Median(allocations[0])} optimized_median_alloc={Median(allocations[1])} parity=true");
    }

    [Fact]
    public void RepeatedPlanetPreparationSeparatesGeographyAndConsumerCosts()
    {
        VerifyWaterPartitions();
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        Run Prepare(bool calibrated,bool profile,bool reuseRadial=true)
        {
            using var diagnostic=profile?SuefPreparationProfiler.Begin():null;
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            SuefPreparedWorldGeography donor;
            using(SuefPreparationProfiler.Measure("total.donor"))
                donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
                    SuefPlanetMorphologyLab.Model.CurrentParent);
            SuefPreparedFaultWorld world;
            var calibration=calibrated?
                new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL):null;
            using(SuefPreparationProfiler.Measure("total.fault"))
                world=reuseRadial?SuefPreparedFaultWorld.Prepare(donor,true,calibration):
                    SuefPreparedFaultWorld.PrepareRadialReferenceForAudit(donor,true,calibration);
            SuefPreparedFaultConsumers consumers;
            using(SuefPreparationProfiler.Measure("total.consumers"))
                consumers=new(world,rules,100_000);
            WorldStateHash genesis;
            using(SuefPreparationProfiler.Measure("total.genesis"))
            {
                var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
                var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
                genesis=new CanonicalWorldStateHasher().Compute(source.Current);
            }
            using(SuefPreparationProfiler.Measure("total.calendar"))
                _=consumers.CreateCalendarProvider();
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            return new(donor.Sha256Hex,world.Sha256Hex,genesis,elapsed,allocated,
                GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2,
                diagnostic?.Read()??Array.Empty<SuefPreparationProfiler.Sample>());
        }
        void Equivalent(Run expected,Run actual)
        {
            Assert.Equal(expected.Donor,actual.Donor);
            Assert.Equal(expected.World,actual.World);
            Assert.Equal(expected.Genesis,actual.Genesis);
        }
        // Fresh immutable donor each time, not reusing a lazy geometry
        // already warmed by the other mode. Process/JIT is warmed once.
        var ordinary=Prepare(false,false);var calibrated=Prepare(true,false);
        // The donor witness from WORLDGEN-17I8L is still valid.
        // Its old physical/genesis signatures predate the intentional
        // WORLDGEN-17M quartic productive slope change (#1778).
        // The replacement world signatures are independently recorded
        // in #1778's successful cross-platform run 51431720530,
        // before this optimization existed (same G48 seed and land 35).
        Assert.Equal("68fb7222f03518e7d878c8927e585462ade6c3321d521c6351635c2a34d6df1c",ordinary.Donor);
        const string ordinaryWorld="d66d61fc1db2cd9a9b4ce5df022c19b750461a617cae6da94b303f415c9c3de6";
        const string calibratedWorld="bad378691bcd6bcf61b44c0f8195d4b918813123c804ca884190ef550e30ae46";
        var ordinaryReference=Prepare(false,false,false);
        var calibratedReference=Prepare(true,false,false);
        Assert.Equal(ordinaryWorld,ordinaryReference.World);
        Assert.Equal(calibratedWorld,calibratedReference.World);
        Assert.Equal(ordinaryWorld,ordinary.World);
        Assert.Equal(calibratedWorld,calibrated.World);
        // Do not bless newly observed genesis hashes from the candidate.
        // Compare complete canonical genesis against the unoptimized
        // radial reference, with the current accepted physical laws.
        Equivalent(ordinaryReference,ordinary);
        Equivalent(calibratedReference,calibrated);
        Console.WriteLine($"GA_STARTUP_RADIAL_REFERENCE mode=default world={ordinaryReference.World} genesis={ordinaryReference.Genesis.HexDigest} parity=true");
        Console.WriteLine($"GA_STARTUP_RADIAL_REFERENCE mode=calibrated world={calibratedReference.World} genesis={calibratedReference.Genesis.HexDigest} parity=true");
        Assert.Equal(ordinary.Donor,calibrated.Donor);
        Assert.NotEqual(ordinary.World,calibrated.World);
        var samples=new[]{new List<Run>(),new List<Run>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            var run=Prepare(mode==1,false);
            Equivalent(mode==1?calibrated:ordinary,run);
            samples[mode].Add(run);
            Console.WriteLine($"GA_PREPARATION_SAMPLE mode={(mode==1?"calibrated":"default")} sample={i+1} elapsed_us={run.Elapsed} thread_alloc_bytes={run.Allocated} gc0={run.Gc0} gc1={run.Gc1} gc2={run.Gc2}");
        }
        for(int mode=0;mode<2;mode++)
        {
            string label=mode==1?"calibrated":"default";
            var rows=samples[mode];
            long Median(IEnumerable<long> values)=>values.OrderBy(v=>v).ElementAt(1);
            Console.WriteLine($"GA_PREPARATION_TOTAL mode={label} samples=3 median_us={Median(rows.Select(r=>r.Elapsed))} min_us={rows.Min(r=>r.Elapsed)} max_us={rows.Max(r=>r.Elapsed)} median_thread_alloc_bytes={Median(rows.Select(r=>r.Allocated))} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture}");
            var profiled=Prepare(mode==1,true);
            Equivalent(mode==1?calibrated:ordinary,profiled);
            Assert.Contains(profiled.Phases,s=>s.Phase=="fault.water");
            Assert.Contains(profiled.Phases,s=>s.Phase=="donor.regional_boards");
            Assert.Equal(mode==1,profiled.Phases.Any(s=>s.Phase=="fault.river_sections"));
            foreach(var phase in profiled.Phases)
                Console.WriteLine($"GA_PREPARATION_PHASE mode={label} phase={phase.Phase} calls={phase.Calls} inclusive_us={phase.Microseconds} thread_alloc_bytes={phase.ThreadAllocatedBytes}");
            Console.WriteLine($"GA_PREPARATION_DIGEST mode={label} donor={profiled.Donor} world={profiled.World} genesis={profiled.Genesis.HexDigest} parity=true");
        }
    }
}
