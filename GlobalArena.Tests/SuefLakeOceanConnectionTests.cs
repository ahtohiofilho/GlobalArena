using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeOceanConnectionTests
{
    private static StrategicEdgeId E(ulong id)=>new(id);
    private static StrategicVertexId V(ulong id)=>new(id);
    private static SuefIntegratedRiverReading R(ulong id,ulong from,ulong to,long flow,SuefRetentionEdgeRole role)
        =>new(new(E(id),V(from),V(to),flow),role);
    private static SuefLakeOceanConnectionResult Select(SuefIntegratedRiverReading[] rows,
        Dictionary<StrategicVertexId,StrategicCellId> lakes,StrategicEdgeId[] inlets,StrategicVertexId[] terminals)
    {
        var boundaries=new SuefLakeCourseBoundaries(inlets.ToHashSet(),new HashSet<StrategicEdgeId>());
        var mouths=SuefRiverMouthDischarge.ComputeReceivingMouths(rows.Select(r=>r.Residual).ToArray(),terminals,boundaries.Inlets);
        return SuefLakeOceanConnectionPolicy.Select(rows,boundaries,mouths,lakes,terminals,4_000_000L,8_000_000L,16_000_000L);
    }

    [Theory]
    [InlineData(15_999_999L,false)]
    [InlineData(16_000_000L,true)]
    public void LakeChainUsesTributaryCutOnlyWithMaterializedOceanExit(long exit,bool connected)
    {
        // A -> B -> ocean. The shore/submerged links convey raw water
        // but are not terrestrial rivers. The two lakes have distinct IDs.
        var a=new StrategicCellId(1);
        var b=new StrategicCellId(2);
        var rows=new[]{
            R(1,1,2,9_000_000L,SuefRetentionEdgeRole.LakeInlet),
            R(2,2,3,9_000_000L,SuefRetentionEdgeRole.Submerged),
            R(3,3,4,9_000_000L,SuefRetentionEdgeRole.LakeToLakeContact),
            R(4,4,5,9_000_000L,SuefRetentionEdgeRole.Submerged),
            R(5,5,6,exit,SuefRetentionEdgeRole.LakeOutlet)};
        var lakes=new Dictionary<StrategicVertexId,StrategicCellId>{{V(2),a},{V(3),a},{V(4),b},{V(5),b}};
        var result=Select(rows,lakes,new[]{E(1),E(3)},new[]{V(6)});
        Assert.Equal(connected,result.ConnectedLakes.Contains(a));
        Assert.Equal(connected,result.ConnectedLakes.Contains(b));
        Assert.Equal(connected,result.ConnectedInlets.Contains(E(1)));
        Assert.Equal(connected,result.ConnectedInlets.Contains(E(3)));
        Assert.Equal(connected?new[]{E(1),E(3),E(5)}:Array.Empty<StrategicEdgeId>(),
            result.Rivers.Select(r=>r.Residual.Edge).ToArray());
    }

    [Fact]
    public void ClosedLakePrincipalMouthRequiresSixteenButItsTributaryStillRequiresEight()
    {
        var lake=new StrategicCellId(1);
        var rows=new[]{
            R(1,1,3,10_000_000L,SuefRetentionEdgeRole.TerrestrialRiver),
            R(2,2,3,8_000_000L,SuefRetentionEdgeRole.TerrestrialRiver),
            R(3,3,4,18_000_000L,SuefRetentionEdgeRole.LakeInlet),
            R(4,5,4,15_999_999L,SuefRetentionEdgeRole.LakeInlet),
            R(5,4,6,0L,SuefRetentionEdgeRole.LakeOutlet)};
        var result=Select(rows,new(){{V(4),lake}},new[]{E(3),E(4)},new[]{V(6)});
        Assert.Empty(result.ConnectedLakes);
        Assert.Equal(new[]{E(1),E(2),E(3)},result.Rivers.Select(r=>r.Residual.Edge).ToArray());
    }

    [Fact]
    public void ImplicitTerrestrialGapCannotConnectLakeDespiteLargeOceanMouth()
    {
        var lake=new StrategicCellId(1);
        var rows=new[]{
            R(1,1,2,9_000_000L,SuefRetentionEdgeRole.LakeInlet),
            R(2,2,3,3_999_999L,SuefRetentionEdgeRole.LakeOutlet),
            R(3,3,4,18_000_000L,SuefRetentionEdgeRole.TerrestrialRiver)};
        var result=Select(rows,new(){{V(2),lake}},new[]{E(1)},new[]{V(4)});
        Assert.Empty(result.ConnectedLakes);
        Assert.Equal(new[]{E(3)},result.Rivers.Select(r=>r.Residual.Edge).ToArray());
    }

    [Fact]
    public void WaterComponentCycleCannotSelfQualify()
    {
        var a=new StrategicCellId(1);var b=new StrategicCellId(2);
        // A and B form a cycle only after lake vertices are grouped.
        // No qualifying ocean reach exists.
        var rows=new[]{
            R(1,1,2,12_000_000L,SuefRetentionEdgeRole.LakeToLakeContact),
            R(2,2,3,12_000_000L,SuefRetentionEdgeRole.Submerged),
            R(3,3,4,12_000_000L,SuefRetentionEdgeRole.LakeToLakeContact),
            R(4,4,5,0L,SuefRetentionEdgeRole.LakeOutlet)};
        var result=Select(rows,new(){{V(1),a},{V(2),b},{V(3),b},{V(4),a}},new[]{E(1),E(3)},new[]{V(5)});
        Assert.Empty(result.ConnectedLakes);Assert.Empty(result.Rivers);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    [InlineData(123456789UL)]
    public void NativeLakeCutoffDependsOnlyOnProvenCanonicalOceanConnection(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated);
        var prepared=SuefNewGame.Prepare(config.World);
        var s=prepared.Surface;
        var connection=Assert.IsType<SuefLakeOceanConnectionResult>(s.LakeOceanConnection);
        var boundaries=Assert.IsType<SuefLakeCourseBoundaries>(s.LakeCourseBoundaries);
        var old=SuefRetentionIntegratedCandidate.Generate(s.Source,s.GeometryProfile,s.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L,lakeReceivingMouths:true);
        Assert.Null(old.LakeOceanConnection);
        Assert.Equal(old.Edges.ToArray(),s.Edges.ToArray());
        Assert.Equal(old.Geometry.Geometry.ToArray(),s.Geometry.Geometry.ToArray());
        Assert.Equal(old.OverflowLakes.ToArray(),s.OverflowLakes.ToArray());
        Assert.Equal(old.Loss.Flow.Vertices.ToArray(),s.Loss.Flow.Vertices.ToArray());
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Loss.Flow.CoastalRunoffRaw+s.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),prepared.PhysicalIdentity);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,s);
        Assert.All(connection.ConnectedInlets,id=>Assert.Contains(id,boundaries.Inlets));
        var expected=s.Edges.Where(e=>{
            var m=s.ReceivingMouths[e.Residual.Edge];
            long terminalCut=m.Lake&&connection.ConnectedInlets.Contains(m.TerminalEdge)?8_000_000L:16_000_000L;
            return e.IsRiver&&!boundaries.SameLakeReturns.Contains(e.Residual.Edge)&&e.Residual.FlowRaw>=4_000_000L&&
                m.TerminalFlowRaw>=terminalCut&&m.BranchFlowRaw>=8_000_000L;
        }).ToArray();
        Assert.Equal(expected,s.GameplayRivers.ToArray());
        Assert.Equal(expected,connection.Rivers.ToArray());
        var oldIds=old.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        Assert.All(s.GameplayRivers,r=>Assert.Contains(r.Residual.Edge,oldIds));
        var byId=s.Edges.ToDictionary(r=>r.Residual.Edge);
        int admittedConnected=boundaries.Inlets.Count(id=>connection.ConnectedInlets.Contains(id)&&s.HasGameplayRiver(id));
        int admittedIsolated=boundaries.Inlets.Count(id=>!connection.ConnectedInlets.Contains(id)&&s.HasGameplayRiver(id));
        int removed=boundaries.Inlets.Count(id=>old.HasGameplayRiver(id)&&!s.HasGameplayRiver(id));
        Assert.All(boundaries.Inlets.Where(id=>s.HasGameplayRiver(id)&&!connection.ConnectedInlets.Contains(id)),
            id=>Assert.True(byId[id].Residual.FlowRaw>=16_000_000L));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_MOUTH03 seed={seed} lakes={s.Geometry.Lakes.Count} connected_lakes={connection.ConnectedLakes.Count} inlets={boundaries.Inlets.Count} connected_inlets={connection.ConnectedInlets.Count} admitted_connected={admittedConnected} admitted_isolated={admittedIsolated} removed_inlets={removed} rivers={old.GameplayRivers.Count}/{s.GameplayRivers.Count} runoff={s.Source.TotalLiquidRunoffRaw}"));
    }
}
