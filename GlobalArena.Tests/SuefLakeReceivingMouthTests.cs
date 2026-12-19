using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeReceivingMouthTests
{
    private static StrategicEdgeId E(ulong id)=>new(id);
    private static StrategicVertexId V(ulong id)=>new(id);
    private static SuefIntegratedRiverReading R(ulong id,ulong from,ulong to,long flow,SuefRetentionEdgeRole role)
        =>new(new(E(id),V(from),V(to),flow),role);

    [Theory]
    [InlineData(6_000_000L,false)]
    [InlineData(8_000_000L,true)]
    [InlineData(12_000_000L,true)]
    public void AllLakeInletsUseOwnMouthEvenWhenOutletFailsOceanCut(long entry,bool admitted)
    {
        var rows=new[]{
            R(1,1,3,entry,SuefRetentionEdgeRole.LakeInlet),
            R(2,2,3,4_000_000L,SuefRetentionEdgeRole.LakeInlet),
            R(3,3,4,7_000_000L,SuefRetentionEdgeRole.LakeOutlet),
            R(4,5,1,4_000_000L,SuefRetentionEdgeRole.TerrestrialRiver)};
        var mouths=SuefRiverMouthDischarge.ComputeReceivingMouths(rows.Select(r=>r.Residual).ToArray(),
            new[]{V(4)},new HashSet<StrategicEdgeId>{E(1),E(2)});
        Assert.Equal(new SuefRiverReceivingMouth(E(1),entry,entry,true),mouths[E(1)]);
        Assert.Equal(mouths[E(1)],mouths[E(4)]);
        Assert.Equal(admitted,mouths[E(4)].BranchFlowRaw>=8_000_000L);
        Assert.Equal(new SuefRiverReceivingMouth(E(2),4_000_000L,4_000_000L,true),mouths[E(2)]);
        Assert.Equal(new SuefRiverReceivingMouth(E(3),7_000_000L,7_000_000L,false),mouths[E(3)]);
    }

    [Theory]
    [InlineData(1_000_000L,true)]
    [InlineData(4_000_000L,false)]
    public void SameLakeReturnIsNotASeparateCourseUnlessIndependentFeederExists(long feeder,bool suppress)
    {
        var lake=new StrategicCellId(1);
        var second=new StrategicCellId(2);
        var rows=new[]{
            R(1,1,2,9_000_000L,SuefRetentionEdgeRole.LakeOutlet),
            R(2,2,3,10_000_000L,SuefRetentionEdgeRole.TerrestrialRiver),
            R(3,3,4,10_000_000L,SuefRetentionEdgeRole.LakeInlet),
            R(4,5,2,feeder,SuefRetentionEdgeRole.TerrestrialRiver),
            R(5,6,7,20_000_000L,SuefRetentionEdgeRole.LakeToLakeContact),
            R(6,8,9,20_000_000L,SuefRetentionEdgeRole.LakeToLakeContact)};
        var vertices=new Dictionary<StrategicVertexId,StrategicCellId>{
            [V(1)]=lake,[V(4)]=lake,[V(6)]=lake,[V(7)]=lake,[V(8)]=lake,[V(9)]=second};
        var result=SuefLakeCourseBoundaryPolicy.Resolve(rows,vertices,new HashSet<StrategicCellId>{lake,second},4_000_000L);
        Assert.Equal(suppress,result.SameLakeReturns.Contains(E(1)));
        Assert.Equal(suppress,result.SameLakeReturns.Contains(E(2)));
        Assert.Equal(suppress,result.SameLakeReturns.Contains(E(3)));
        Assert.True(result.SameLakeReturns.Contains(E(5)));
        Assert.False(result.SameLakeReturns.Contains(E(6)));
        Assert.True(result.Inlets.Contains(E(6)));
        Assert.True(result.Inlets.Contains(E(3)));
        Assert.False(result.Inlets.Contains(E(5)));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    [InlineData(123456789UL)]
    public void NativeReceivingMouthMaskConservesAllRawWater(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated);
        var prepared=SuefNewGame.Prepare(config.World);
        var candidate=prepared.Surface;
        var surface=SuefRetentionIntegratedCandidate.Generate(candidate.Source,candidate.GeometryProfile,candidate.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L,lakeReceivingMouths:true);
        Assert.True(surface.UsesLakeReceivingMouths);
        Assert.False(surface.UsesLakeMouthAttribution);
        var boundaries=Assert.IsType<SuefLakeCourseBoundaries>(surface.LakeCourseBoundaries);
        var old=SuefRetentionIntegratedCandidate.Generate(surface.Source,surface.GeometryProfile,surface.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L,lakeMouthAttribution:true);
        Assert.Equal(old.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(old.Geometry.Geometry.ToArray(),surface.Geometry.Geometry.ToArray());
        Assert.Equal(old.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(old.Loss.Flow.Vertices.ToArray(),surface.Loss.Flow.Vertices.ToArray());
        Assert.Equal(old.Loss.Flow.CoastalRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(old.Loss.Flow.TotalAppliedLossRaw,surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),SuefPhysicalGeographySignature.Compute(surface));
        var rows=surface.Edges.ToDictionary(e=>e.Residual.Edge);
        Assert.Equal(rows.Count,surface.ReceivingMouths.Count);
        Assert.All(surface.Edges.Where(e=>e.Role==SuefRetentionEdgeRole.LakeInlet),
            e=>Assert.Contains(e.Residual.Edge,boundaries.Inlets));
        foreach(var id in boundaries.Inlets)
        {
            long flow=rows[id].Residual.FlowRaw;
            Assert.Equal(new SuefRiverReceivingMouth(id,flow,flow,true),surface.ReceivingMouths[id]);
            Assert.Equal(flow>=8_000_000L&&!boundaries.SameLakeReturns.Contains(id),surface.HasGameplayRiver(id));
        }
        Assert.All(boundaries.SameLakeReturns,id=>Assert.False(surface.HasGameplayRiver(id)));
        foreach(var (id,mouth) in surface.ReceivingMouths)
        {
            Assert.Equal(rows[mouth.TerminalEdge].Residual.FlowRaw,mouth.TerminalFlowRaw);
            Assert.Equal(mouth.BranchFlowRaw,surface.BranchMouthDischargeByEdge[id]);
            Assert.True(mouth.BranchFlowRaw<=mouth.TerminalFlowRaw);
            Assert.Equal(boundaries.Inlets.Contains(mouth.TerminalEdge),mouth.Lake);
        }
        var expected=surface.Edges.Where(e=>{
            var m=surface.ReceivingMouths[e.Residual.Edge];
            return e.IsRiver&&!boundaries.SameLakeReturns.Contains(e.Residual.Edge)&&e.Residual.FlowRaw>=4_000_000L&&
                m.TerminalFlowRaw>=(m.Lake?8_000_000L:16_000_000L)&&m.BranchFlowRaw>=8_000_000L;
        });
        Assert.Equal(expected.ToArray(),surface.GameplayRivers.ToArray());
        var oldIds=old.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        var newIds=surface.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        int smallRemoved=boundaries.Inlets.Count(id=>rows[id].Residual.FlowRaw<8_000_000L&&oldIds.Contains(id));
        int returnsRemoved=boundaries.SameLakeReturns.Count(oldIds.Contains);
        int lakeIndependent=surface.GameplayRivers.Count(r=>surface.ReceivingMouths[r.Residual.Edge].Lake&&surface.TerminalDischargeByEdge[r.Residual.Edge]<16_000_000L);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_MOUTH02 seed={seed} inlets={boundaries.Inlets.Count} return_edges={boundaries.SameLakeReturns.Count} return_removed={returnsRemoved} small_inlets_removed={smallRemoved} lake_independent_reaches={lakeIndependent} rivers={oldIds.Count}/{newIds.Count} added={newIds.Except(oldIds).Count()} removed={oldIds.Except(newIds).Count()} runoff={surface.Source.TotalLiquidRunoffRaw}"));
    }
}
