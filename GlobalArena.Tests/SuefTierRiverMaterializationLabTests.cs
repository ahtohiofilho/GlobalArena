using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTierRiverMaterializationLabTests
{
    [Fact]
    public void OceanMouthsStayIndependentAndVerticalLinksNeverBecomePhysicalEdges()
    {
        var reaches=new[]{
            new SuefTierRiverMaterializationLab.Reach(new(0,0,3,40),new StrategicEdgeId(10),SuefRetentionEdgeRole.TerrestrialRiver),
            new SuefTierRiverMaterializationLab.Reach(new(1,1,3,20),new StrategicEdgeId(11),SuefRetentionEdgeRole.TerrestrialRiver),
            new SuefTierRiverMaterializationLab.Reach(new(2,2,0,35),null,SuefRetentionEdgeRole.TerrestrialRiver),
            new SuefTierRiverMaterializationLab.Reach(new(3,4,2,30),new StrategicEdgeId(12),SuefRetentionEdgeRole.TerrestrialRiver)};
        var r=SuefTierRiverMaterializationLab.Select(reaches,new HashSet<int>{3},
            new Dictionary<int,StrategicCellId>(),new HashSet<StrategicCellId>(),8,16,32);
        Assert.Equal(40L,r.Mouths[0].TerminalRaw);
        Assert.Equal(20L,r.Mouths[1].TerminalRaw);
        Assert.Equal(40L,r.Mouths[3].TerminalRaw);
        Assert.Equal(new[]{10UL,12UL},r.Rivers.Select(x=>x.Edge!.Value.Value).OrderBy(x=>x).ToArray());
        Assert.Single(r.VerticalWitnesses);
        Assert.Null(r.VerticalWitnesses[0].Edge);
    }

    [Fact]
    public void ConnectedLakeRelaxesReceivingMouthOnlyAfterAnEligibleOceanOutlet()
    {
        var lake=new StrategicCellId(1);
        var reaches=new[]{
            new SuefTierRiverMaterializationLab.Reach(new(0,0,1,20),new StrategicEdgeId(1),SuefRetentionEdgeRole.LakeInlet),
            new SuefTierRiverMaterializationLab.Reach(new(1,1,2,20),new StrategicEdgeId(2),SuefRetentionEdgeRole.Submerged),
            new SuefTierRiverMaterializationLab.Reach(new(2,2,3,40),new StrategicEdgeId(3),SuefRetentionEdgeRole.LakeOutlet)};
        var nodeLake=new Dictionary<int,StrategicCellId>{{1,lake},{2,lake}};
        var single=new HashSet<StrategicCellId>{lake};var terminal=new HashSet<int>{3};
        var r=SuefTierRiverMaterializationLab.Select(reaches,terminal,nodeLake,single,8,16,32);
        Assert.Equal(1,r.ConnectedLakes);
        Assert.Equal(new[]{0,2},r.Rivers.Select(x=>x.Flow.Link).OrderBy(x=>x).ToArray());
        var closed=reaches.ToArray();closed[2]=closed[2] with {Flow=closed[2].Flow with {Raw=20}};
        var absent=SuefTierRiverMaterializationLab.Select(closed,terminal,nodeLake,single,8,16,32);
        Assert.Empty(absent.Rivers);Assert.Equal(0,absent.ConnectedLakes);
    }
}
