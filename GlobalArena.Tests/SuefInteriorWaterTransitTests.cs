using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefInteriorWaterTransitTests
{
    [Fact]
    public void SharedSeamsCarryAllPairsAndBothDirectionsWithoutDuplicateBorderLoads()
    {
        var cell=new StrategicCellId(1UL);
        var neighbors=Enumerable.Range(2,3).Select(i=>new StrategicCellId((ulong)i)).ToArray();
        var edges=Enumerable.Range(1,3).Select(i=>new StrategicEdgeId((ulong)i)).ToArray();
        SuefGeometricWater.Section Cut(long width)=>new(width,width,width);
        var faces=Enumerable.Range(0,12).Select(i=>new SuefGeometricWater.Face(i,edges[i/4],i%4,Cut(100))).ToArray();
        var seams=Enumerable.Range(0,12).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%12,
            Cut(i==11?0:i==3?10:i==7?20:100))).ToArray();
        var tile=new SuefGeometricWater.Tile(cell,0,true,faces,seams);
        var quarters=Array.AsReadOnly(Enumerable.Repeat(Cut(100),4).ToArray());
        var borders=edges.Select((e,i)=>new SuefGeometricWater.Border(e,cell,neighbors[i],true,true,400,quarters))
            .ToDictionary(b=>b.Edge);
        var geometry=new SuefGeometricWater.Reading(new Dictionary<StrategicCellId,SuefGeometricWater.Tile>{{cell,tile}},borders);
        var book=new SuefInteriorWaterTransit(geometry);

        var a=book.Quote(neighbors[0],cell,neighbors[1])!;
        var b=book.Quote(neighbors[0],cell,neighbors[2])!;
        var reverse=book.Quote(neighbors[1],cell,neighbors[0])!;
        Assert.Equal(10L,a.Geometry.WidthMicro);
        Assert.Equal(10L,b.Geometry.WidthMicro);
        Assert.Equal(a.Geometry.WidthMicro,reverse.Geometry.WidthMicro);
        Assert.Equal(a.Geometry.Channels.Count,reverse.Geometry.Channels.Count);
        Assert.All(a.Geometry.Channels.Zip(reverse.Geometry.Channels),p=>
        {
            Assert.Equal(p.First.WidthMicro,p.Second.WidthMicro);
            Assert.Equal(p.First.Faces.Reverse().ToArray(),p.Second.Faces.ToArray());
        });
        var ra=book.Allocate(a,17UL);var rb=book.Allocate(b,11UL);var rr=book.Allocate(reverse,5UL);
        var loads=book.Project(new[]{ra,rb,rr});
        var shared=Assert.Single(loads,s=>s.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,3,4));
        Assert.Equal(33UL,shared.CargoMicro);Assert.Equal(10L,shared.WidthMicro);
        var next=book.Next(new[]{ra,rb,rr},1_000_000UL,500_000U,25_000UL,1U);
        var price=Assert.Single(next,q=>q.Resource==shared.Resource);
        Assert.Equal(10UL,price.ReferenceCargoMicro);
        Assert.Equal(33UL,price.ObservedCargoMicro);
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            25_000UL,33UL,10UL,500_000U)-25_000UL,price.NextSurchargeHalfMicro);
        Assert.True(price.NextSurchargeHalfMicro>
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(25_000UL,17UL,10UL,500_000U)-25_000UL);
        var idle=book.Next(Array.Empty<SuefInteriorWaterTransit.Receipt>(),1_000_000UL,500_000U,25_000UL,2U,
            next.ToDictionary(q=>q.Resource,q=>q.NextSurchargeHalfMicro));
        Assert.All(idle,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
        Assert.True(Assert.Single(idle,q=>q.Resource==shared.Resource).NextSurchargeHalfMicro<price.NextSurchargeHalfMicro);

        var other=Assert.Single(loads,s=>s.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,7,8));
        Assert.Equal(11UL,other.CargoMicro);Assert.Equal(20L,other.WidthMicro);
        Assert.DoesNotContain(loads,s=>s.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,0,11));
        Assert.Null(book.Quote(neighbors[0],cell,neighbors[0]));
        Assert.Null(book.Quote(neighbors[0],cell,new StrategicCellId(99UL)));
        Assert.Throws<ArgumentException>(()=>book.Allocate(a with {Geometry=a.Geometry with {WidthMicro=999}},17UL));
        Assert.Throws<ArgumentException>(()=>book.Project(new[]{ra with {CargoMicro=18UL}}));
    }

    [Fact]
    public void ParallelChannelsRetainWidthsAndExactIntegerCargoInEitherDirection()
    {
        var cell=new StrategicCellId(1UL);var entry=new StrategicEdgeId(1UL);var exit=new StrategicEdgeId(2UL);
        var a=new StrategicCellId(2UL);var b=new StrategicCellId(3UL);
        SuefGeometricWater.Section Cut(long width)=>new(width,width,width);
        var faces=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Face(i,i<4?entry:exit,i%4,Cut(100))).ToArray();
        var seams=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%8,Cut(i==3?10:i==7?20:100))).ToArray();
        var tile=new SuefGeometricWater.Tile(cell,0,true,faces,seams);
        var quarters=Array.AsReadOnly(Enumerable.Repeat(Cut(100),4).ToArray());
        var geometry=new SuefGeometricWater.Reading(new Dictionary<StrategicCellId,SuefGeometricWater.Tile>{{cell,tile}},
            new Dictionary<StrategicEdgeId,SuefGeometricWater.Border>
            {{entry,new(entry,cell,a,true,true,400,quarters)},{exit,new(exit,cell,b,true,true,400,quarters)}});
        var book=new SuefInteriorWaterTransit(geometry);
        var forward=book.Quote(a,cell,b)!;var reverse=book.Quote(b,cell,a)!;
        Assert.Equal(30L,forward.Geometry.WidthMicro);
        Assert.Equal(new long[]{10,20},forward.Geometry.Channels.Select(c=>c.WidthMicro).OrderBy(w=>w).ToArray());
        var first=book.Allocate(forward,7UL);var second=book.Allocate(reverse,7UL);
        Assert.Equal(7UL,first.Channels.Aggregate(0UL,(sum,c)=>sum+c.CargoMicro));
        Assert.Equal(first.Channels.Select(c=>c.CargoMicro).ToArray(),second.Channels.Select(c=>c.CargoMicro).ToArray());
        var loads=book.Project(new[]{first,second});
        Assert.Equal(4UL,Assert.Single(loads,x=>x.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,3,4)).CargoMicro);
        Assert.Equal(10UL,Assert.Single(loads,x=>x.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,0,7)).CargoMicro);
    }
}
