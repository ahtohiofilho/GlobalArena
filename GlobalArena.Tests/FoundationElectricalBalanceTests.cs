using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationElectricalBalanceTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly StrategicTopology Topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(2,0));
    private static PhysicalTacticalTileId Tile(StrategicCellId id)=>new(Topology.Parameters,id);
    private static PhysicalTacticalEdgeId Edge(StrategicEdge e)=>new(Topology.Parameters,e.Id);
    private static FoundationElectricalEndpoint Site(CivilizationId owner,PhysicalTacticalTileId node)=>new(owner,node);
    private static (PhysicalTacticalTileId Source,PhysicalTacticalTileId Middle,PhysicalTacticalTileId Destination,
        PhysicalTacticalEdgeId First,PhysicalTacticalEdgeId Second) Chain()
    {
        var e=Topology.Edges[0];
        var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
        var next=Topology.Edges.First(x=>x.Id!=e.Id && x.IncidentCellIds.Contains(b));
        return (Tile(a),Tile(b),Tile(next.IncidentCellIds.Single(n=>n!=b)),Edge(e),Edge(next));
    }

    [Fact]
    public void ActualCommissionedCapacityFeedsOnlyAccessibleDemand()
    {
        var t=Chain();
        var refs=Enum.GetValues<FoundationGeneratorFamily>()
            .Select(f=>new FoundationGeneratorReference(f,100UL,100UL,1_000_000UL));
        var fleet=new FoundationGeneratorFleet(Topology.Parameters,refs).Reserve(A,t.Source,FoundationGeneratorFamily.Solar,100UL);
        var grid=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(t.First,A,100UL,900_000U),
            new FoundationElectricalLine(t.Second,B,90UL,800_000U)},
            new[]{new FoundationElectricalAccessGrant(t.Second,B,A)});
        var request=new[]{new FoundationElectricalDemand(Site(B,t.Destination),100UL)};
        FoundationElectricalBalance Read(FoundationGeneratorFleet f,FoundationElectricalNetwork n)=>FoundationElectricalBalancing.Dispatch(n,
            new[]{new FoundationElectricalSupply(Site(A,t.Source),f.CapacityAt(A,t.Source))},request,4,4);
        Assert.Equal(BigInteger.Zero,Read(fleet,grid).DeliveredMicro);
        fleet=fleet.ApplyWork(A,1UL,100UL).Fleet.Activate(A,1UL);
        var result=Read(fleet,grid);
        Assert.Equal(new BigInteger(100),result.InjectedMicro);
        Assert.Equal(new BigInteger(72),result.DeliveredMicro);
        Assert.Equal(new BigInteger(28),result.LossMicro);
        Assert.Equal(28UL,Assert.Single(result.Demand).UnservedMicro);
        Assert.Equal(0UL,Assert.Single(result.Supply).UnusedMicro);
        Assert.Equal(100UL,Assert.Single(result.Lines,l=>l.Line.Edge==t.First).UsedMicro);
        Assert.Equal(90UL,Assert.Single(result.Lines,l=>l.Line.Edge==t.Second).UsedMicro);
        var closed=new FoundationElectricalNetwork(Topology,new[]{A,B},grid.Lines);
        Assert.Equal(BigInteger.Zero,Read(fleet,closed).DeliveredMicro);
        var limited=FoundationElectricalBalancing.Dispatch(grid,
            new[]{new FoundationElectricalSupply(Site(A,t.Source),100UL)},
            new[]{new FoundationElectricalDemand(Site(B,t.Destination),50UL)},4,4);
        Assert.Equal(new BigInteger(70),limited.InjectedMicro);
        Assert.Equal(new BigInteger(50),limited.DeliveredMicro);
        Assert.Equal(30UL,Assert.Single(limited.Supply).UnusedMicro);
    }

    [Fact]
    public void CompetingOwnersShareLineCapacityWithoutInputOrderPriority()
    {
        var t=Chain();
        var grid=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(t.First,A,100UL,1_000_000U)},
            new[]{new FoundationElectricalAccessGrant(t.First,A,B)});
        var supplies=new[]{new FoundationElectricalSupply(Site(A,t.Source),100UL),
            new FoundationElectricalSupply(Site(B,t.Source),100UL)};
        var demands=new[]{new FoundationElectricalDemand(Site(A,t.Middle),100UL),
            new FoundationElectricalDemand(Site(B,t.Middle),100UL)};
        var x=FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,16);
        var y=FoundationElectricalBalancing.Dispatch(grid,supplies.Reverse(),demands.Reverse(),4,16);
        Assert.Equal(new BigInteger(100),x.DeliveredMicro);
        Assert.Equal(BigInteger.Zero,x.LossMicro);
        Assert.All(x.Supply,s=>Assert.Equal(50UL,s.InjectedMicro));
        Assert.All(x.Demand,d=>Assert.Equal(50UL,d.DeliveredMicro));
        Assert.Equal(100UL,Assert.Single(x.Lines).UsedMicro);
        Assert.Equal(x.Supply.ToArray(),y.Supply.ToArray());
        Assert.Equal(x.Demand.ToArray(),y.Demand.ToArray());
        Assert.Equal(x.Lines.ToArray(),y.Lines.ToArray());
        Assert.Equal(x.Dispatch.Select(d=>(d.Seller,d.Buyer,d.Transfer.InjectedMicro)).ToArray(),
            y.Dispatch.Select(d=>(d.Seller,d.Buyer,d.Transfer.InjectedMicro)).ToArray());
        Assert.InRange(x.PairChecks,1L,16L);
        Assert.Throws<InvalidOperationException>(()=>FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,15));
    }

    [Fact]
    public void OppositeDirectionsConsumeOnePhysicalCapacityAndLocalDeliveryNeedsNoLine()
    {
        var t=Chain();
        var grid=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(t.First,A,60UL,1_000_000U)},
            new[]{new FoundationElectricalAccessGrant(t.First,A,B)});
        var supplies=new[]{new FoundationElectricalSupply(Site(A,t.Source),100UL),
            new FoundationElectricalSupply(Site(B,t.Middle),100UL)};
        var demands=new[]{new FoundationElectricalDemand(Site(A,t.Source),100UL),
            new FoundationElectricalDemand(Site(B,t.Middle),100UL)};
        var result=FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,16);
        Assert.Equal(new BigInteger(200),result.DeliveredMicro);
        Assert.Equal(60UL,Assert.Single(result.Lines).UsedMicro);
        Assert.Equal(30UL,result.Dispatch.Where(d=>d.Seller.Node==t.Source && d.Buyer.Node==t.Middle)
            .Aggregate(0UL,(sum,d)=>sum+d.Transfer.InjectedMicro));
        Assert.Equal(30UL,result.Dispatch.Where(d=>d.Seller.Node==t.Middle && d.Buyer.Node==t.Source)
            .Aggregate(0UL,(sum,d)=>sum+d.Transfer.InjectedMicro));
        Assert.All(result.Demand,d=>Assert.Equal(0UL,d.UnservedMicro));
        var empty=new FoundationElectricalNetwork(Topology,new[]{A,B},Array.Empty<FoundationElectricalLine>());
        var local=FoundationElectricalBalancing.Dispatch(empty,supplies,demands,4,16);
        Assert.Equal(new BigInteger(200),local.DeliveredMicro);
        Assert.All(local.Dispatch,d=>Assert.Empty(d.Transfer.Legs));
    }

    [Fact]
    public void RoundingAndNumericBoundsNeverInventEnergy()
    {
        var t=Chain();
        var grid=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(t.First,A,1UL,500_000U)});
        var result=FoundationElectricalBalancing.Dispatch(grid,
            new[]{new FoundationElectricalSupply(Site(A,t.Source),1UL)},
            new[]{new FoundationElectricalDemand(Site(B,t.Middle),1UL)},4,4);
        Assert.Empty(result.Dispatch);
        Assert.Equal(1UL,Assert.Single(result.Supply).UnusedMicro);
        Assert.Equal(1UL,Assert.Single(result.Demand).UnservedMicro);
        var lossless=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(t.First,A,ulong.MaxValue,1_000_000U)});
        var huge=FoundationElectricalBalancing.Dispatch(lossless,
            new[]{new FoundationElectricalSupply(Site(A,t.Source),ulong.MaxValue)},
            new[]{new FoundationElectricalDemand(Site(B,t.Middle),ulong.MaxValue)},1,1);
        Assert.Equal(new BigInteger(ulong.MaxValue),huge.DeliveredMicro);
        Assert.Equal(BigInteger.Zero,huge.LossMicro);
        var row=new FoundationElectricalSupply(Site(A,t.Source),1UL);
        Assert.Throws<ArgumentException>(()=>FoundationElectricalBalancing.Dispatch(grid,new[]{row,row},
            Array.Empty<FoundationElectricalDemand>(),1,0));
        Assert.Throws<ArgumentException>(()=>FoundationElectricalBalancing.Dispatch(grid,
            new[]{row with {Site=Site(new CivilizationId(3UL),t.Source)}},Array.Empty<FoundationElectricalDemand>(),1,0));
    }
}
