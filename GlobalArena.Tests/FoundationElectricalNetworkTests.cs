using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationElectricalNetworkTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL),C=new(3UL);
    private static readonly StrategicTopology Topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(2,0));
    private static PhysicalTacticalTileId Tile(StrategicCellId id)=>new(Topology.Parameters,id);
    private static PhysicalTacticalEdgeId Edge(StrategicEdge edge)=>new(Topology.Parameters,edge.Id);
    private static (PhysicalTacticalTileId Source,PhysicalTacticalTileId Middle,PhysicalTacticalTileId Destination,
        PhysicalTacticalEdgeId First,PhysicalTacticalEdgeId Second) Chain()
    {
        var first=Topology.Edges[0];
        var a=first.IncidentCellIds[0];var b=first.IncidentCellIds[1];
        var second=Topology.Edges.First(e=>e.Id!=first.Id && e.IncidentCellIds.Contains(b));
        var c=second.IncidentCellIds.Single(n=>n!=b);
        return (Tile(a),Tile(b),Tile(c),Edge(first),Edge(second));
    }

    [Fact]
    public void NoNaturalAccessAndExplicitForeignGrant()
    {
        var chain=Chain();
        var empty=new FoundationElectricalNetwork(Topology,new[]{A,B,C},Array.Empty<FoundationElectricalLine>());
        Assert.Null(empty.FindRoute(A,chain.Source,chain.Middle));
        var local=empty.FindRoute(A,chain.Source,chain.Source)!;
        Assert.Empty(local.Crossings);
        Assert.Equal(17UL,local.Quote(17UL).DeliveredMicro);
        var lines=new[]{new FoundationElectricalLine(chain.First,A,100UL,1_000_000U),
            new FoundationElectricalLine(chain.Second,B,100UL,1_000_000U)};
        var closed=new FoundationElectricalNetwork(Topology,new[]{A,B,C},lines);
        Assert.Null(closed.FindRoute(A,chain.Source,chain.Destination));
        Assert.Null(closed.FindRoute(B,chain.Destination,chain.Source));
        var network=new FoundationElectricalNetwork(Topology,new[]{A,B,C},lines,
            new[]{new FoundationElectricalAccessGrant(chain.Second,B,A)});
        var route=network.FindRoute(A,chain.Source,chain.Destination)!;
        Assert.Equal(new[]{chain.First,chain.Second},route.Crossings.Select(c=>c.Line.Edge).ToArray());
        Assert.Equal(chain.Middle,route.Crossings[0].To);
        Assert.Equal(chain.Middle,route.Crossings[1].From);
        Assert.Null(network.FindRoute(C,chain.Source,chain.Destination));
        Assert.Null(network.FindRoute(B,chain.Destination,chain.Source));
        var reverse=network.FindRoute(A,chain.Destination,chain.Source)!;
        Assert.Equal(new[]{chain.Second,chain.First},reverse.Crossings.Select(c=>c.Line.Edge).ToArray());
        Assert.Same(route.Crossings[0].Line,reverse.Crossings[1].Line);
        Assert.Equal(2,network.Lines.Count);
    }

    [Fact]
    public void SendingEndCapacityAndLossConserveEnergyWithoutAllocation()
    {
        var chain=Chain();
        var network=new FoundationElectricalNetwork(Topology,new[]{A},new[]{
            new FoundationElectricalLine(chain.First,A,100UL,900_000U),
            new FoundationElectricalLine(chain.Second,A,90UL,800_000U)});
        var route=network.FindRoute(A,chain.Source,chain.Destination)!;
        var quote=route.Quote(100UL);
        Assert.Equal(100UL,quote.InjectedMicro);
        Assert.Equal(72UL,quote.DeliveredMicro);
        Assert.Equal(28UL,quote.LossMicro);
        Assert.Equal(90UL,quote.Legs[0].OutputMicro);
        Assert.Equal(90UL,quote.Legs[1].InputMicro);
        Assert.Equal(quote.LossMicro,quote.Legs.Aggregate(0UL,(sum,l)=>sum+l.LossMicro));
        Assert.Throws<InvalidOperationException>(()=>route.Quote(101UL));
        Assert.Throws<InvalidOperationException>(()=>network.FindRoute(A,chain.Destination,chain.Source)!.Quote(100UL));
        Assert.Equal(72UL,route.Quote(100UL).DeliveredMicro); // quote never consumes capacity
        var bottleneck=new FoundationElectricalNetwork(Topology,new[]{A},new[]{
            new FoundationElectricalLine(chain.First,A,100UL,900_000U),
            new FoundationElectricalLine(chain.Second,A,89UL,800_000U)});
        Assert.Throws<InvalidOperationException>(()=>bottleneck.FindRoute(A,chain.Source,chain.Destination)!.Quote(100UL));
        Assert.Equal(0UL,route.Quote(1UL).DeliveredMicro); // no artificial positive floor
    }

    [Fact]
    public void SparseRoutesAreCanonicalAcrossInputOrder()
    {
        var chain=Chain();
        // Full tiny topology supplies alternative paths, without using
        // any natural crossing in the network implementation.
        var lines=Topology.Edges.Select(e=>new FoundationElectricalLine(Edge(e),A,10UL,1_000_000U)).ToArray();
        var x=new FoundationElectricalNetwork(Topology,new[]{A},lines);
        var y=new FoundationElectricalNetwork(Topology,new[]{A},lines.Reverse());
        var tree=x.BuildRouteTree(A,chain.Source);
        var limited=x.BuildRouteTree(A,chain.Source,l=>l.Edge!=chain.First,
            new[]{chain.Middle,chain.Destination});
        foreach(var target in new[]{chain.Middle,chain.Destination})
            Assert.Equal(x.FindRoute(A,chain.Source,target,l=>l.Edge!=chain.First)!.Crossings.ToArray(),
                limited.RouteTo(target)!.Crossings.ToArray());
        foreach(var cell in Topology.Cells)
        {
            var target=Tile(cell.Id);
            var first=x.FindRoute(A,chain.Source,target)!;
            var second=y.FindRoute(A,chain.Source,target)!;
            Assert.Equal(first.Crossings.ToArray(),second.Crossings.ToArray());
            Assert.Equal(first.Crossings.ToArray(),tree.RouteTo(target)!.Crossings.ToArray());
            Assert.Equal(10UL,first.Quote(10UL).DeliveredMicro);
            Assert.Equal(first.Crossings.Count,first.Crossings.Select(c=>c.To).Distinct().Count());
        }
    }

    [Fact]
    public void RejectInvalidLineGrantAndWorldScope()
    {
        var chain=Chain();
        var line=new FoundationElectricalLine(chain.First,A,ulong.MaxValue,1_000_000U);
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{A},new[]{line,line}));
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{B},new[]{line}));
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{A},new[]{line with {CapacityMicroPerTurn=0UL}}));
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{A},new[]{line with {RetentionMicro=1_000_001U}}));
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{A,B,C},new[]{line},
            new[]{new FoundationElectricalAccessGrant(chain.First,B,C)}));
        Assert.Throws<ArgumentException>(()=>new FoundationElectricalNetwork(Topology,new[]{A,B},new[]{line},
            new[]{new FoundationElectricalAccessGrant(chain.Second,A,B)}));
        var network=new FoundationElectricalNetwork(Topology,new[]{A},new[]{line});
        Assert.Equal(ulong.MaxValue,network.FindRoute(A,chain.Source,chain.Middle)!.Quote(ulong.MaxValue).DeliveredMicro);
        Assert.Throws<ArgumentException>(()=>network.FindRoute(B,chain.Source,chain.Middle));
        var foreign=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        Assert.Throws<ArgumentException>(()=>network.FindRoute(A,chain.Source,foreign));
    }
}
