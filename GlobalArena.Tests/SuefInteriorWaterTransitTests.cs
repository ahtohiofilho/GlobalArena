using GlobalArena.Simulation.Foundation;
using GlobalArena.Runtime;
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
        Assert.Throws<ArgumentException>(()=>book.Allocate(a with {Geometry=a.Geometry with {WidthQuanta=999}},17UL));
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

    [Fact]
    public void MaritimeSearchKeepsCostlierArrivalWhenCheaperArrivalCannotReachExit()
    {
        var origin=new StrategicCellId(1UL);var destination=new StrategicCellId(2UL);
        FoundationAquaticLocation W(ulong id)=>FoundationAquaticLocation.Sea(new StrategicCellId(id));
        FoundationMixedLocation Water(ulong id)=>FoundationMixedLocation.Water(W(id));
        var start=new FoundationAquaticBankAccess(origin,W(10));
        var finish=new FoundationAquaticBankAccess(destination,W(14));
        FoundationSpillMixedLink Port(FoundationAquaticBankAccess p)=>new(
            FoundationMixedLocation.Ground(p.Land),FoundationMixedLocation.Water(p.Water),
            FoundationMixedFreightLinkKind.PortAccess,100UL,100UL,1000UL,PortAccess:p);
        FoundationSpillMixedLink Sea(ulong a,ulong b,ulong rate)=>new(Water(a),Water(b),
            FoundationMixedFreightLinkKind.Aquatic,rate,rate,1000UL);
        var links=new[]{Port(start),Port(finish),Sea(10,11,200),Sea(11,13,200),
            Sea(10,12,300),Sea(12,13,300),Sea(13,14,200)};
        var locations=links.SelectMany(l=>new[]{l.A,l.B}).Distinct().ToArray();
        bool Gate(FoundationMixedLocation? prior,FoundationMixedLocation at,FoundationMixedLocation next)
        {
            if(prior.HasValue&&prior.Value==next&&at.Kind==FoundationMixedLocationKind.SeaTile)return false;
            return !(prior==Water(11)&&at==Water(13)&&next==Water(14));
        }
        FoundationDirectAutonomyRoutePreview Search(bool aware)=>new(locations,links,
            new[]{start,finish}.ToHashSet(),true,100UL,_=>FoundationMaritimeAutonomyPreview.CapabilityScale,
            (d,_)=>100UL*d,interior:aware?Gate:null);
        var old=Search(false).FindRoute(origin,destination)!.Route;
        var changed=Search(true).FindRoute(origin,destination)!.Route;
        Assert.Equal(800UL,old.CostHalfMicro);
        Assert.Equal(1000UL,changed.CostHalfMicro);
        Assert.Equal(new[]{links[4],links[5],links[6]},Assert.Single(changed.Steps).MaritimeLeg!.AquaticWitness.ToArray());
        Assert.Equal(6UL,Assert.Single(changed.Steps).MaritimeLeg!.DistanceHalfEdges);
    }

    [Fact]
    public void OrderedDeliveryReceiptsDoNotInferTransitFromUnrelatedBorderTraffic()
    {
        var cell=new StrategicCellId(1UL);var a=new StrategicCellId(2UL);var b=new StrategicCellId(3UL);
        var entry=new StrategicEdgeId(1UL);var exit=new StrategicEdgeId(2UL);
        SuefGeometricWater.Section Cut(long w)=>new(w,w,w);
        var faces=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Face(i,i<4?entry:exit,i%4,Cut(100))).ToArray();
        var seams=Enumerable.Range(0,8).Select(i=>new SuefGeometricWater.Seam(i,(i+1)%8,Cut(i==3?10:i==7?0:100))).ToArray();
        var tile=new SuefGeometricWater.Tile(cell,0,true,faces,seams);
        var quarters=Array.AsReadOnly(Enumerable.Repeat(Cut(100),4).ToArray());
        SuefInteriorWaterTransit Book()=>new(new(new Dictionary<StrategicCellId,SuefGeometricWater.Tile>{{cell,tile}},
            new Dictionary<StrategicEdgeId,SuefGeometricWater.Border>
            {{entry,new(entry,cell,a,true,true,400,quarters)},{exit,new(exit,cell,b,true,true,400,quarters)}}));
        FoundationMixedLocation W(StrategicCellId id)=>FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(id));
        FoundationMixedDirectedStep Step(StrategicCellId from,StrategicCellId to)=>new(W(from),W(to),
            FoundationMixedFreightLinkKind.Aquatic,null,null,null,null,200UL,0UL);
        FoundationMixedDeliveryReceipt Delivery(ulong ordinal,params FoundationMixedDirectedStep[] steps)
            =>new(ordinal,new CommodityId(1U),7UL,steps[0].From,steps[^1].To,steps,0,0);
        var first=Step(a,cell);var last=Step(cell,b);
        var book=Book();
        Assert.True(book.CanPass(a,cell,b));Assert.True(book.CanPass(b,cell,a));
        Assert.Empty(book.ReadReceipts(new[]{Delivery(1,first),Delivery(2,last)}));
        var transit=Assert.Single(book.ReadReceipts(new[]{Delivery(3,first,last)}));
        Assert.Equal(7UL,transit.CargoMicro);
        Assert.Equal(7UL,Assert.Single(book.Project(new[]{transit}),l=>
            l.Resource==SuefInteriorWaterTransit.SeamKey.Of(cell,3,4)).CargoMicro);
        seams[3]=seams[3] with {Cut=default};
        var blocked=Book();
        Assert.False(blocked.CanPass(a,cell,b));
        Assert.False(blocked.Allows(W(a),W(cell),W(b)));
        Assert.Throws<InvalidOperationException>(()=>blocked.ReadReceipts(new[]{Delivery(4,first,last)}));
    }


    [Fact]
    public void ExactFrontierRetainsExpensivePhysicalPassagesAndSelectsCheaperDetour()
    {
        var origin=new StrategicCellId(1UL);var destination=new StrategicCellId(2UL);
        FoundationAquaticLocation W(ulong id)=>FoundationAquaticLocation.Sea(new StrategicCellId(id));
        FoundationMixedLocation Water(ulong id)=>FoundationMixedLocation.Water(W(id));
        var start=new FoundationAquaticBankAccess(origin,W(10));
        var finish=new FoundationAquaticBankAccess(destination,W(14));
        FoundationSpillMixedLink Port(FoundationAquaticBankAccess p)=>new(
            FoundationMixedLocation.Ground(p.Land),FoundationMixedLocation.Water(p.Water),
            FoundationMixedFreightLinkKind.PortAccess,100UL,100UL,1000UL,PortAccess:p);
        FoundationSpillMixedLink Sea(ulong a,ulong b)=>new(Water(a),Water(b),
            FoundationMixedFreightLinkKind.Aquatic,200UL,200UL,1000UL);
        var links=new[]{Port(start),Port(finish),Sea(10,11),Sea(11,14),Sea(10,12),Sea(12,13),Sea(13,14)};
        var huge=FoundationWideMoney.From(System.Numerics.BigInteger.One<<140);
        bool Gate(FoundationMixedLocation? prior,FoundationMixedLocation at,FoundationMixedLocation next)
            =>prior!=next;
        FoundationWideMoney Charge(FoundationMixedLocation? prior,FoundationMixedLocation at,FoundationMixedLocation next)
            =>at==Water(11)?huge:default;
        FoundationDirectAutonomyRoutePreview Search(FoundationSpillMixedLink[] admitted)
            =>new(admitted.SelectMany(l=>new[]{l.A,l.B}).Distinct().ToArray(),admitted,
                new[]{start,finish}.ToHashSet(),true,100UL,_=>FoundationMaritimeAutonomyPreview.CapabilityScale,
                (d,_)=>100UL*d,interior:Gate,exactInteriorPrice:Charge);
        var cheaper=Search(links).FindExactRoutes(origin,new[]{destination})[destination]!;
        Assert.Equal(800UL,cheaper.Cost.ToUInt64());
        Assert.DoesNotContain(cheaper.Steps,s=>s.To==Water(11));
        var only=Search(links.Take(4).ToArray()).FindExactRoutes(origin,new[]{destination})[destination]!;
        Assert.Equal(huge+new FoundationWideMoney(600),only.Cost);
        Assert.Equal((byte)2,only.Cost.Tier);
        Assert.Contains(only.Steps,s=>s.Interior==huge);
        Assert.Equal(only.Cost,only.Steps[^1].TotalAfter);
    }

}
