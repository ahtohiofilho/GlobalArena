using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefInteriorFaultTransferLabTests
{
    [Fact]
    public void ActualEqualHeightInteriorContactCanLowerEscapeHeadWithoutAddingRunoff()
    {
        var u=new StrategicVertexId(1);var v=new StrategicVertexId(2);var edge=new StrategicEdgeId(1);
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,u,200,false),
            new SuefSparseHydraulicJunctionLab.Node(1,u,600,false),
            new SuefSparseHydraulicJunctionLab.Node(2,v,600,false),
            new SuefSparseHydraulicJunctionLab.Node(3,v,0,true)};
        var links=new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,600,null),
            new SuefSparseHydraulicJunctionLab.Link(2,3,600,null),
            new SuefSparseHydraulicJunctionLab.Link(0,2,600,edge),
            new SuefSparseHydraulicJunctionLab.Link(1,3,600,edge)};
        var graph=new SuefSparseHydraulicJunctionLab.Graph(nodes,links,new long[]{8_000_000,0,0,0},2,1,0,0,0);
        var a=new SuefFaultBankRelief.Profile(100,100,100,300,300);
        var b=new SuefFaultBankRelief.Profile(300,300,100,0,0);
        var before=SuefSparseHydraulicJunctionLab.Solve(graph,0);
        var refined=SuefInteriorFaultTransferLab.Refine(graph,new[]{new SuefInteriorFaultTransferLab.Reach(edge,0,2,1,3,a,b)});
        var after=SuefSparseHydraulicJunctionLab.Solve(refined.Graph,0);
        Assert.Equal(600L,before.EscapeLevels[0]);
        Assert.Equal(200L,after.EscapeLevels[0]);
        Assert.Equal(before.CoastalRaw,after.CoastalRaw);
        Assert.Equal(5,refined.InteriorNodes);
        Assert.Equal(2,refined.InteriorVerticalLinks);
        Assert.Equal(0,refined.BetweenSampleCrossings);
        var contact=Assert.Single(refined.Graph.Nodes,n=>n.InteriorEdge==edge&&n.InteriorSample==2);
        Assert.Equal(200L,contact.FloorSumRaw);
        Assert.Equal(0L,refined.Graph.Sources[contact.Index]);
        Assert.Same(graph,SuefInteriorFaultTransferLab.Refine(graph,Array.Empty<SuefInteriorFaultTransferLab.Reach>()).Graph);
    }
}
