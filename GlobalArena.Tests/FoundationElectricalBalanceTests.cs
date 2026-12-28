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

    [Fact]
    public void SparseDispatchMatchesPairwiseAcrossRightsLossesAndSaturation()
    {
        var random=new Random(104729);
        var nodes=Topology.Cells.Select(c=>Tile(c.Id)).ToArray();
        var taxes=new Dictionary<CivilizationId,uint>{{A,1000U},{B,2000U}};
        for(int sample=0;sample<32;sample++)
        {
            var lines=Topology.Edges.Where(_=>random.Next(4)!=0)
                .Select(e=>new FoundationElectricalLine(Edge(e),random.Next(2)==0?A:B,
                    (ulong)random.Next(1,151),(uint)random.Next(700_000,1_000_001))).ToArray();
            var grants=lines.Where(_=>random.Next(2)==0).Select(l=>new FoundationElectricalAccessGrant(l.Edge,l.Owner,l.Owner==A?B:A)).ToArray();
            var grid=new FoundationElectricalNetwork(Topology,new[]{A,B},lines,grants);
            var supplies=nodes.Take(12).Select((n,j)=>new FoundationElectricalSupply(Site(j%2==0?A:B,n),(ulong)random.Next(0,301))).ToArray();
            var demands=nodes.Skip(6).Take(24).Select((n,j)=>new FoundationElectricalDemand(Site(j%2==0?B:A,n),(ulong)random.Next(0,301))).ToArray();
            var expected=FoundationElectricalBalancing.DispatchPairwiseReference(grid,supplies,demands,4,1152);
            var actual=FoundationElectricalBalancing.Dispatch(grid,supplies.Reverse(),demands.Reverse(),4,1152);
            EqualDispatch(expected,actual,taxes);
            Assert.True(actual.EvaluatedPairs<=expected.EvaluatedPairs);
        }
        // A saturated direct edge must not leave a stale cached route.
        // Three real adjacent tiles form a triangle in this topology.
        var first=Topology.Edges[0];
        var a=first.IncidentCellIds[0];var b=first.IncidentCellIds[1];
        var ac=Topology.Edges.First(e=>e.Id!=first.Id&&e.IncidentCellIds.Contains(a)&&
            Topology.Edges.Any(other=>other.IncidentCellIds.Contains(b)&&
                other.IncidentCellIds.Contains(e.IncidentCellIds.Single(n=>n!=a))));
        var c=ac.IncidentCellIds.Single(n=>n!=a);
        var cb=Topology.Edges.Single(e=>e.IncidentCellIds.Contains(b)&&e.IncidentCellIds.Contains(c));
        var triangle=new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{
            new FoundationElectricalLine(Edge(first),A,20UL,1_000_000U),
            new FoundationElectricalLine(Edge(ac),A,100UL,1_000_000U),
            new FoundationElectricalLine(Edge(cb),A,100UL,1_000_000U)});
        var source=new[]{new FoundationElectricalSupply(Site(A,Tile(a)),100UL)};
        var sink=new[]{new FoundationElectricalDemand(Site(B,Tile(b)),100UL)};
        var rerouted=FoundationElectricalBalancing.Dispatch(triangle,source,sink,4,4);
        EqualDispatch(FoundationElectricalBalancing.DispatchPairwiseReference(triangle,source,sink,4,4),rerouted,taxes);
        Assert.Equal(2,rerouted.Dispatch.Count);
        Assert.Equal(20UL,rerouted.Dispatch[0].Transfer.DeliveredMicro);
        Assert.Equal(80UL,rerouted.Dispatch[1].Transfer.DeliveredMicro);
        Assert.Equal(2,rerouted.Dispatch[1].Transfer.Legs.Count);
        Assert.Equal(2L,rerouted.RouteSearches);
        Console.WriteLine("GA_ENERGY18_EQUIVALENCE samples=32 saturation_reroute=true exact_finance=true");
    }

    [Fact]
    public void G96SparseGridPrunesDisconnectedConsumersWithoutReducingPhysicalResolution()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(96,0));
        var occupied=new HashSet<StrategicCellId>();
        var lines=new List<FoundationElectricalLine>();
        var supplies=new List<FoundationElectricalSupply>();
        var demands=new List<FoundationElectricalDemand>();
        PhysicalTacticalTileId Fine(StrategicCellId id)=>new(topology.Parameters,id);
        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(occupied.Contains(a)||occupied.Contains(b))continue;
            occupied.Add(a);occupied.Add(b);
            lines.Add(new(new(topology.Parameters,e.Id),A,1000UL,950_000U));
            supplies.Add(new(Site(A,Fine(a)),1800UL));
            demands.Add(new(Site(A,Fine(a)),1000UL));
            demands.Add(new(Site(B,Fine(b)),1000UL));
            if(lines.Count==100)break;
        }
        Assert.Equal(100,lines.Count);
        demands.AddRange(topology.Cells.Where(c=>!occupied.Contains(c.Id)).Take(800)
            .Select(c=>new FoundationElectricalDemand(Site(B,Fine(c.Id)),1000UL)));
        Assert.Equal(1000,demands.Count);
        var grid=new FoundationElectricalNetwork(topology,new[]{A,B},lines);
        // Warm both paths, then compare measured dispatch only; topology
        // generation is common and excluded from these timings.
        _=FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,800);
        var before=GC.GetAllocatedBytesForCurrentThread();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var optimized=FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,800);
        var sparseUs=watch.Elapsed.TotalMicroseconds;
        var sparseAlloc=GC.GetAllocatedBytesForCurrentThread()-before;
        _=FoundationElectricalBalancing.DispatchPairwiseReference(grid,supplies,demands,4,400_000);
        before=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        var reference=FoundationElectricalBalancing.DispatchPairwiseReference(grid,supplies,demands,4,400_000);
        var referenceUs=watch.Elapsed.TotalMicroseconds;
        var referenceAlloc=GC.GetAllocatedBytesForCurrentThread()-before;
        EqualDispatch(reference,optimized,new Dictionary<CivilizationId,uint>{{A,1000U},{B,0U}});
        Assert.InRange(optimized.EvaluatedPairs,1L,800L);
        Assert.True(optimized.RouteSearches<reference.RouteSearches/100);
        Assert.True(optimized.TreeReuses>0L);
        Assert.Throws<InvalidOperationException>(()=>FoundationElectricalBalancing.Dispatch(grid,supplies,demands,4,799));
        Assert.Throws<InvalidOperationException>(()=>FoundationElectricalBalancing.DispatchPairwiseReference(grid,supplies,demands,4,800));
        Console.WriteLine($"GA_ENERGY18_G96 generators=100 consumers=1000 lines=100 logical_pairs={optimized.PairChecks} actual_pairs={optimized.EvaluatedPairs} reference_searches={reference.RouteSearches} sparse_searches={optimized.RouteSearches} tree_reuses={optimized.TreeReuses} reference_us={referenceUs:F0} sparse_us={sparseUs:F0} reference_alloc={referenceAlloc} sparse_alloc={sparseAlloc} exact=true");

        // Also qualify a connected urban/regional mesh. No savings
        // from disconnected buyers in this arm: only multidestination BFS.
        var patch=new HashSet<StrategicCellId>{topology.Cells[0].Id};
        var queue=new Queue<StrategicCellId>();queue.Enqueue(topology.Cells[0].Id);
        while(patch.Count<200&&queue.TryDequeue(out var node))
            foreach(var adjacent in topology.Cells[checked((int)node.Value-1)].AdjacentCellIds)
            {
                if(patch.Add(adjacent))queue.Enqueue(adjacent);
                if(patch.Count==200)break;
            }
        Assert.Equal(200,patch.Count);
        var connected=patch.OrderBy(n=>n.Value).ToArray();
        var mesh=new FoundationElectricalNetwork(topology,new[]{A,B},topology.Edges
            .Where(e=>e.IncidentCellIds.All(patch.Contains))
            .Select(e=>new FoundationElectricalLine(new(topology.Parameters,e.Id),A,1_000_000UL,999_000U)));
        var meshSupply=connected.Take(20).Select(n=>new FoundationElectricalSupply(Site(A,Fine(n)),10_000UL)).ToArray();
        var meshDemand=connected.Select(n=>new FoundationElectricalDemand(Site(B,Fine(n)),500UL)).ToArray();
        _=FoundationElectricalBalancing.Dispatch(mesh,meshSupply,meshDemand,4,16_000);
        before=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        var fast=FoundationElectricalBalancing.Dispatch(mesh,meshSupply,meshDemand,4,16_000);
        var fastUs=watch.Elapsed.TotalMicroseconds;
        var fastAlloc=GC.GetAllocatedBytesForCurrentThread()-before;
        _=FoundationElectricalBalancing.DispatchPairwiseReference(mesh,meshSupply,meshDemand,4,16_000);
        before=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        var slow=FoundationElectricalBalancing.DispatchPairwiseReference(mesh,meshSupply,meshDemand,4,16_000);
        var slowUs=watch.Elapsed.TotalMicroseconds;
        var slowAlloc=GC.GetAllocatedBytesForCurrentThread()-before;
        EqualDispatch(slow,fast,new Dictionary<CivilizationId,uint>{{A,1000U},{B,0U}});
        Assert.Equal(fast.PairChecks,fast.EvaluatedPairs);
        Assert.True(fast.RouteSearches<slow.RouteSearches/100);
        Console.WriteLine($"GA_ENERGY18_CONNECTED generators=20 consumers=200 lines={mesh.Lines.Count} pairs={fast.EvaluatedPairs} reference_searches={slow.RouteSearches} sparse_searches={fast.RouteSearches} tree_reuses={fast.TreeReuses} reference_us={slowUs:F0} sparse_us={fastUs:F0} reference_alloc={slowAlloc} sparse_alloc={fastAlloc} exact=true");
    }

    private static void EqualDispatch(FoundationElectricalBalance expected,FoundationElectricalBalance actual,
        IReadOnlyDictionary<CivilizationId,uint> taxes)
    {
        Assert.Equal(expected.Supply.ToArray(),actual.Supply.ToArray());
        Assert.Equal(expected.Demand.ToArray(),actual.Demand.ToArray());
        Assert.Equal(expected.Lines.ToArray(),actual.Lines.ToArray());
        Assert.Equal(expected.Rounds,actual.Rounds);
        Assert.Equal(expected.PairChecks,actual.PairChecks);
        Assert.Equal(expected.Dispatch.Count,actual.Dispatch.Count);
        for(int i=0;i<expected.Dispatch.Count;i++)
        {
            var a=expected.Dispatch[i];var b=actual.Dispatch[i];
            Assert.Equal(a.Seller,b.Seller);Assert.Equal(a.Buyer,b.Buyer);
            Assert.Equal(a.Transfer.InjectedMicro,b.Transfer.InjectedMicro);
            Assert.Equal(a.Transfer.DeliveredMicro,b.Transfer.DeliveredMicro);
            Assert.Equal(a.Transfer.Legs.ToArray(),b.Transfer.Legs.ToArray());
        }
        var x=FoundationElectricalClose.FromDispatch(expected,taxes);
        var y=FoundationElectricalClose.FromDispatch(actual,taxes);
        Assert.Equal(x.Receipts.ToArray(),y.Receipts.ToArray());
        Assert.Equal(x.Finances.ToArray(),y.Finances.ToArray());
        Assert.Equal(x.Sales.Select(s=>(s.GrossScaled,s.TaxScaled,s.SellerNetScaled)).ToArray(),
            y.Sales.Select(s=>(s.GrossScaled,s.TaxScaled,s.SellerNetScaled)).ToArray());
    }
}
