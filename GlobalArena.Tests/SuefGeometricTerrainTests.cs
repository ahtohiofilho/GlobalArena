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

    [Fact]
    public void ActualPreparedFaultFanProducesAreaWeightedImmutableMetrics()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World,SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var read=world.GeometricTerrain;
        Assert.Same(read,world.GeometricTerrain);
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
