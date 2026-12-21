using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultWallGeometryTests
{
    private static readonly StrategicCellId First=new(1),Second=new(2);
    private static readonly SphericalPoint3 Start=new(1,0,0),End=new(1,1,0);
    private static SuefFaultWallGeometry.Wall Strip(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b,
        IEnumerable<long>? start=null,IEnumerable<long>? end=null)
        =>SuefFaultWallGeometry.BuildStrip(new StrategicEdgeId(1),First,Second,Start,End,a,b,start,end);

    private static double ExpectedArea(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b)
    {
        double total=0;
        for(int i=0;i<4;i++)
        {
            double d0=(double)a.At(i)-b.At(i),d1=(double)a.At(i+1)-b.At(i+1);
            double x=Math.Abs(d0),y=Math.Abs(d1);
            total+=Math.Sign(d0)*Math.Sign(d1)<0?0.125*(x*x+y*y)/(x+y):0.125*(x+y);
        }
        return total;
    }

    private static SuefFaultWallGeometry.Vertex[] Vertices(SuefFaultWallGeometry.Wall wall)
        =>wall.Triangles.SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray();

    private static void Verify(SuefFaultWallGeometry.Wall wall,SuefFaultBankRelief.Profile a,
        SuefFaultBankRelief.Profile b,StrategicCellId first,StrategicCellId second)
    {
        double area=0;
        foreach(var t in wall.Triangles)
        {
            Assert.True(t.TwiceParametricArea>0);
            area+=t.TwiceParametricArea/2;
            foreach(var v in new[]{t.A,t.B,t.C})
            {
                Assert.True(v.Direction.IsValid);
                Assert.InRange(v.Fraction,0,1);
            }
            double middle=(t.A.Fraction+t.B.Fraction+t.C.Fraction)/3;
            int segment=Math.Min(3,(int)(middle*4));
            double u=middle*4-segment;
            double d=(1-u)*((double)a.At(segment)-b.At(segment))+
                u*((double)a.At(segment+1)-b.At(segment+1));
            Assert.Equal(d<0?first:second,t.LowerBank);
        }
        double expected=ExpectedArea(a,b);
        Assert.InRange(Math.Abs(area-expected),0,Math.Max(1e-8,expected*1e-12));
        var vertices=Vertices(wall);
        for(int i=0;i<5;i++)
        {
            if(a.At(i)==b.At(i))continue;
            double t=i*0.25;
            Assert.Contains(vertices,v=>v.Fraction==t&&v.HeightRaw==a.At(i));
            Assert.Contains(vertices,v=>v.Fraction==t&&v.HeightRaw==b.At(i));
        }
    }

    [Fact]
    public void OrdinaryEdgeHasNoWallAndTaperHasNoDegenerateTriangle()
    {
        var a=new SuefFaultBankRelief.Profile(0,10,20,10,0);
        var b=new SuefFaultBankRelief.Profile(0,0,0,0,0);
        Assert.Empty(Strip(a,a).Triangles);
        var wall=Strip(a,b);
        Assert.Equal(6,wall.Triangles.Count);
        Verify(wall,a,b,First,Second);
    }

    [Fact]
    public void SignReversalSplitsAtExactIntersectionAndPreservesBothBanks()
    {
        var a=new SuefFaultBankRelief.Profile(10,10,-10,-10,-10);
        var b=new SuefFaultBankRelief.Profile(0,0,0,0,0);
        var wall=Strip(a,b);
        Verify(wall,a,b,First,Second);
        Assert.Contains(Vertices(wall),v=>v.Fraction==0.375&&v.HeightRaw==0);
        Assert.Contains(wall.Triangles,t=>t.LowerBank==First);
        Assert.Contains(wall.Triangles,t=>t.LowerBank==Second);
        Assert.DoesNotContain(wall.Triangles,t=>new[]{t.A,t.B,t.C}.Min(v=>v.Fraction)<0.375&&
            new[]{t.A,t.B,t.C}.Max(v=>v.Fraction)>0.375);
    }

    [Fact]
    public void JunctionLevelsSubdivideVerticalBoundaryWithoutChangingWallArea()
    {
        var a=new SuefFaultBankRelief.Profile(100,100,100,100,100);
        var b=new SuefFaultBankRelief.Profile(0,0,0,0,0);
        var wall=Strip(a,b,new long[]{25,75,75,-20,150},new long[]{50});
        Verify(wall,a,b,First,Second);
        foreach(long h in new long[]{0,25,75,100})
            Assert.Contains(Vertices(wall),v=>v.Fraction==0&&v.HeightRaw==h&&v.Direction==Start);
        Assert.Contains(Vertices(wall),v=>v.Fraction==1&&v.HeightRaw==50&&v.Direction==End);
    }

    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(314159265UL,48,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void RegionalWallsUseOnlySplitEdgesAndExactPhysicalEndpoints(ulong seed,int resolution,
        SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        var normal=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        Assert.Empty(SuefFaultWallGeometry.Build(topology,geometry,normal));
        var relief=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        var walls=SuefFaultWallGeometry.Build(topology,geometry,relief);
        Assert.NotEmpty(walls);
        Assert.Equal(relief.SplitEdges.ToArray(),walls.Select(w=>w.Edge).ToArray());
        int I(ulong id)=>checked((int)id-1);
        foreach(var wall in walls)
        {
            var edge=topology.Edges[I(wall.Edge.Value)];
            var first=edge.IncidentCellIds[0];var second=edge.IncidentCellIds[1];
            var a=relief.Bank(wall.Edge,first);var b=relief.Bank(wall.Edge,second);
            Verify(wall,a,b,first,second);
            var vertices=Vertices(wall);
            for(int j=0;j<2;j++)
            {
                var id=edge.IncidentVertexIds[j];int sample=j*4;
                var position=geometry.Vertices[I(id.Value)].Position;
                Assert.All(vertices.Where(v=>v.Fraction==j),v=>Assert.Equal(position,v.Direction));
                long lo=Math.Min(a.At(sample),b.At(sample)),hi=Math.Max(a.At(sample),b.At(sample));
                if(lo==hi)continue;
                foreach(var next in topology.Vertices[I(id.Value)].IncidentEdgeIds)
                {
                    var adjacent=topology.Edges[I(next.Value)];
                    int s=adjacent.IncidentVertexIds[0]==id?0:4;
                    foreach(var cell in adjacent.IncidentCellIds)
                    {
                        long h=relief.Bank(next,cell).At(s);
                        if(h>=lo&&h<=hi)
                            Assert.Contains(vertices,v=>v.Fraction==j&&v.HeightRaw==h);
                    }
                }
            }
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_WALL seed={seed} resolution={resolution} model={model} walls={walls.Count} triangles={walls.Sum(w=>w.Triangles.Count)}"));
    }
}
