using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGeometricTerrainTests
{
    [Theory]
    [InlineData(0d,0d)]
    [InlineData(0.125d,0d)]
    [InlineData(0.25d,0.5d)]
    [InlineData(0.375d,1d)]
    [InlineData(1.7320508075688772d,1d)]
    public void MeasurePlaneInCommonLengthUnits(double slope,double rock)
    {
        var a=SuefGeometricTerrain.Measure(10,0,0,0,10,1,0,slope,10,0,1,0);
        var b=SuefGeometricTerrain.Measure(0,0,10,2,0,1,10,2+slope,1,0,10,2);
        Assert.Equal(slope,a.Gradient,12);
        Assert.Equal(0.5d,a.HorizontalArea,12);
        Assert.Equal(Math.Sqrt(1+slope*slope)/2d,a.SurfaceArea,12);
        Assert.Equal(Math.Atan(slope)*180d/Math.PI,a.AngleDegrees,12);
        Assert.Equal(rock,a.RockCoverage,12);
        Assert.Equal(a.Gradient,b.Gradient,12);
        Assert.Equal(a.HorizontalArea,b.HorizontalArea,12);
        Assert.Equal(a.RockCoverage,SuefExposedShoreMaterial.RockCoverage(10,0,0,0,10,1,0,slope,10,0,1,0),12);
        var smaller=SuefGeometricTerrain.Measure(10,0,0,0,10,0.5,0,slope,10,0,0.5,0);
        Assert.Equal(2*slope,smaller.Gradient,12);
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(125000,0)]
    [InlineData(250000,500000)]
    [InlineData(375000,1000000)]
    [InlineData(1732050,1000000)]
    public void FixedPointRockUsesExistingCoverageLaw(int gradient,int coverage)
        =>Assert.Equal(coverage,SuefGeometricProductiveArea.CoverageMicro(gradient));

    [Fact]
    public void GeometricProductivityUsesOnlyAvailableSoilAndExposedRock()
    {
        var refs=new SuefPrimaryProductionReferences(1_000_000,1_000_000,1_000_000);
        var flat=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,0);
        var half=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,500_000);
        var rock=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,true,1_000_000);
        Assert.Equal(flat.Crops.Select(q=>q/2).ToArray(),half.Crops.ToArray());
        Assert.All(rock.Crops,q=>Assert.Equal(0UL,q));
        Assert.Equal(1_000_000UL,flat.Wood);Assert.Equal(500_000UL,half.Wood);Assert.Equal(0UL,rock.Wood);
        Assert.Equal(500_000UL,flat.Stone);Assert.Equal(750_000UL,half.Stone);Assert.Equal(1_000_000UL,rock.Stone);
        var snow=SuefTierPrimaryProductionLab.GeometricTile(refs,-700_000,750_000,true,1_000_000);
        Assert.Equal(400_000UL,snow.Stone);Assert.Equal(0UL,snow.Wood);Assert.All(snow.Crops,q=>Assert.Equal(0UL,q));
        var water=SuefTierPrimaryProductionLab.GeometricTile(refs,0,750_000,false,1_000_000);
        Assert.Equal(0UL,water.Wood);Assert.Equal(0UL,water.Stone);Assert.All(water.Crops,q=>Assert.Equal(0UL,q));
    }

    [Fact]
    public void GeometricCrossingMeasuresGradeLengthAndReversesWithoutNewWallCharge()
    {
        var flat=new SuefGeometricCrossing.Reading(1,new(500_000,0),0,new(500_000,0));
        var steep=new SuefGeometricCrossing.Reading(1,new(500_000,500_000),0,new(500_000,-500_000));
        var shortSlope=steep with {First=new(250_000,500_000)};
        Assert.Equal(0L,flat.ResistanceRaw(100_000));
        Assert.Equal(1_000_000L,steep.GradeIndexRaw);
        Assert.Equal(1_414_212L,steep.PathLengthMicro);
        Assert.True(shortSlope.ResistanceRaw(100_000)>steep.ResistanceRaw(100_000));
        var wall=steep with {JumpRaw=100_000};
        Assert.Equal(1_200_000L,wall.ResistanceRaw(100_000));
        Assert.Equal(wall.AscentRaw,wall.Reverse().DescentRaw);
        Assert.Equal(wall.Reverse().Reverse(),wall);
        Assert.Equal(wall.PathLengthMicro,wall.Reverse().PathLengthMicro);
        var op=new FoundationNaturalLogisticsCostPreview(250_000,250_000,100_000,100_000,125_000,true)
            {SampledCrossingRelief=true};
        var capital=new FoundationMonetaryConstructionPolicy(100,200,100,1000,true){SampledLandRelief=true};
        var a=SuefFaultLogisticsQuoteLab.Ground(op,capital,flat,100_000,0,1_000_000,0,1_000_000,0);
        var b=SuefFaultLogisticsQuoteLab.Ground(op,capital,steep,100_000,0,1_000_000,0,1_000_000,0);
        var c=SuefFaultLogisticsQuoteLab.Ground(op,capital,wall,100_000,0,1_000_000,0,1_000_000,0);
        Assert.Equal(250_000UL,a.Rate);Assert.Equal(100UL,a.CapitalReference);
        Assert.Equal(500_000UL,b.Rate);Assert.Equal(1100UL,b.CapitalReference);
        Assert.Equal(550_000UL,c.Rate);Assert.Equal(1310UL,c.CapitalReference);
        Assert.Equal(c,SuefFaultLogisticsQuoteLab.Ground(op,capital,wall.Reverse(),100_000,0,1_000_000,0,1_000_000,0));
    }

    [Fact]
    public void ActualPreparedFaultFanProducesAreaWeightedImmutableMetrics()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World,SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var read=world.GeometricTerrain;
        Assert.Same(read,world.GeometricTerrain);
        Assert.Equal(read.Count,world.RockFractionMicro.Count);
        Assert.Equal(world.RockFractionMicro.ToArray(),SuefGeometricProductiveArea.Read(world.Topology,world.Geometry,world.Relief).ToArray());
        for(int i=0;i<read.Count;i++)
        {
            Assert.InRange(world.RockFractionMicro[i],0,SuefGeometricProductiveArea.Scale);
            Assert.InRange(Math.Abs(read[i].RockFraction-world.RockFractionMicro[i]/1_000_000d),0d,0.00002d);
        }
        using var digest=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach(int value in world.RockFractionMicro)
        {
            var bytes=new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes,value);
            digest.AppendData(bytes);
        }
        Console.WriteLine("GA_GEOMETRIC_ROCK_DIGEST "+Convert.ToHexString(digest.GetHashAndReset()));
        using var paths=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        int crossings=0;
        foreach(var edge in world.Topology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            if(world.SurfaceAt(a)!=FoundationFineSurfaceKind.Land||world.SurfaceAt(b)!=FoundationFineSurfaceKind.Land)continue;
            var p=SuefGeometricCrossing.Ground(world.Geometry,world.Relief,a,b,edge.Id,
                edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],100_000);
            var q=SuefGeometricCrossing.Ground(world.Geometry,world.Relief,b,a,edge.Id,
                edge.IncidentVertexIds[0],edge.IncidentVertexIds[1],100_000);
            Assert.Equal(p.Reverse(),q);
            crossings++;
            foreach(long value in new[]{(long)p.Sample,p.First.RunMicro,p.First.DeltaRaw,p.JumpRaw,p.Second.RunMicro,p.Second.DeltaRaw,p.ResistanceRaw(100_000)})
            {
                var bytes=new byte[8];
                System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(bytes,value);
                paths.AppendData(bytes);
            }
        }
        Assert.True(crossings>0);
        Console.WriteLine($"GA_GEOMETRIC_CROSSING_DIGEST {Convert.ToHexString(paths.GetHashAndReset())} crossings={crossings}");


        Assert.Equal(world.Topology.Cells.Count,read.Count);
        Assert.All(read,t=>
        {
            Assert.True(t.HorizontalArea>0d);
            Assert.True(t.SurfaceArea+1e-12>=t.HorizontalArea);
            Assert.InRange(t.MeanGradient,0d,t.MaximumGradient+1e-12);
            Assert.InRange(t.RockFraction,0d,1d);
            Assert.Equal(t,world.GeometricTile(t.Cell));
        });
        var land=read.Where(t=>world.SurfaceAt(t.Cell)==FoundationFineSurfaceKind.Land).ToArray();
        Assert.NotEmpty(land);
        var steep=land.OrderByDescending(t=>t.MaximumGradient).First();
        var gentle=land.OrderBy(t=>t.MeanGradient).First();
        Assert.True(steep.MaximumGradient>gentle.MaximumGradient);
        var cell=world.Topology.Cells[checked((int)steep.Cell.Value-1)];
        var faces=cell.IncidentEdgeIds.SelectMany(id=>
        {
            var e=world.Topology.Edges[checked((int)id.Value-1)];
            return Enumerable.Range(0,4).Select(i=>SuefGeometricTerrain.Face(world.Geometry,world.Relief,
                cell.Id,id,e.IncidentVertexIds[0],e.IncidentVertexIds[1],i));
        }).ToArray();
        Assert.Equal(faces.Sum(f=>f.HorizontalArea),steep.HorizontalArea,10);
        Assert.Equal(faces.Sum(f=>f.SurfaceArea),steep.SurfaceArea,10);
        Assert.Equal(faces.Max(f=>f.Gradient),steep.MaximumGradient,12);
        Assert.Equal(faces.Sum(f=>f.HorizontalArea*f.RockCoverage)/faces.Sum(f=>f.HorizontalArea),steep.RockFraction,12);
        Assert.Equal(read.ToArray(),SuefGeometricTerrain.Read(world.Topology,world.Geometry,world.Relief).ToArray());
        Console.WriteLine(FormattableString.Invariant($"GA_GEOMETRIC_TERRAIN tiles={read.Count} land={land.Length} max_angle={steep.MaximumAngleDegrees:F3} steep_tile={steep.Cell.Value} rock_fraction={steep.RockFraction:F4} land_faces_over_60_tile_count={land.Count(t=>t.MaximumAngleDegrees>60d)}"));
    }
}
