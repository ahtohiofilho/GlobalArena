using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeMouthAttributionTests
{
    [Theory]
    [InlineData(6_000_000L,false)]
    [InlineData(8_000_000L,true)]
    [InlineData(10_000_000L,true)]
    public void LakeEntranceNotSubmergedJunctionDeterminesTributaryMouth(long smallFlow,bool admitted)
    {
        StrategicEdgeId E(ulong id)=>new(id);
        StrategicVertexId V(ulong id)=>new(id);
        // Small inlet gains local runoff in the lake, so the hidden
        // internal channel would incorrectly win the main-course choice.
        var edges=new FoundationBoundaryHydrologyEdge[]{
            new(E(1),V(1),V(3),12_000_000L),
            new(E(2),V(2),V(6),smallFlow),
            new(E(3),V(3),V(4),12_000_000L),
            new(E(4),V(6),V(4),20_000_000L),
            new(E(5),V(4),V(5),30_000_000L),
            new(E(6),V(7),V(2),4_000_000L)
        };
        var old=SuefRiverMouthDischarge.ComputeBranchMouths(edges,new[]{V(5)});
        Assert.Equal(30_000_000L,old[E(2)]);
        var lake=new StrategicCellId(1);
        var connections=new Dictionary<StrategicEdgeId,SuefLakeMouthConnection>{
            [E(1)]=new(lake,E(5),true),[E(2)]=new(lake,E(5),false)};
        var actual=SuefRiverMouthDischarge.ComputeBranchMouths(edges,new[]{V(5)},connections);
        Assert.Equal(30_000_000L,actual[E(1)]);
        Assert.Equal(smallFlow,actual[E(2)]);
        Assert.Equal(smallFlow,actual[E(6)]);
        Assert.Equal(admitted,actual[E(2)]>=8_000_000L);
        Assert.Equal(old[E(5)],actual[E(5)]);
    }

    [Fact]
    public void LakeCannotReviveAnExcludedDownstreamBranch()
    {
        StrategicEdgeId E(ulong id)=>new(id);
        StrategicVertexId V(ulong id)=>new(id);
        var edges=new FoundationBoundaryHydrologyEdge[]{
            new(E(1),V(1),V(3),10_000_000L),
            new(E(2),V(2),V(3),9_000_000L),
            new(E(3),V(3),V(4),7_000_000L), // loss at lake outlet
            new(E(4),V(5),V(4),20_000_000L),
            new(E(5),V(4),V(6),27_000_000L)
        };
        var lake=new StrategicCellId(1);
        var actual=SuefRiverMouthDischarge.ComputeBranchMouths(edges,new[]{V(6)},
            new Dictionary<StrategicEdgeId,SuefLakeMouthConnection>{
                [E(1)]=new(lake,E(3),true),[E(2)]=new(lake,E(3),false)});
        Assert.Equal(7_000_000L,actual[E(1)]);
        Assert.Equal(7_000_000L,actual[E(2)]);
        Assert.Equal(27_000_000L,actual[E(5)]);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    [InlineData(123456789UL)]
    public void NativeLakeMouthPolicyChangesClassificationOnly(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated);
        var prepared=SuefNewGame.Prepare(config.World);
        var candidate=prepared.Surface;
        var surface=SuefRetentionIntegratedCandidate.Generate(candidate.Source,candidate.GeometryProfile,candidate.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L,lakeMouthAttribution:true);
        Assert.True(surface.UsesLakeMouthAttribution);
        var old=SuefRetentionIntegratedCandidate.Generate(surface.Source,surface.GeometryProfile,surface.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L);
        Assert.False(old.UsesLakeMouthAttribution);
        Assert.Equal(old.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(old.Geometry.Geometry.ToArray(),surface.Geometry.Geometry.ToArray());
        Assert.Equal(old.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(old.Loss.Flow.Vertices.ToArray(),surface.Loss.Flow.Vertices.ToArray());
        Assert.Equal(old.Loss.Flow.CoastalRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(old.Loss.Flow.TotalAppliedLossRaw,surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(old.TerminalDischargeByEdge.OrderBy(p=>p.Key.Value).ToArray(),
            surface.TerminalDischargeByEdge.OrderBy(p=>p.Key.Value).ToArray());
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),SuefPhysicalGeographySignature.Compute(surface));
        var byId=surface.Edges.ToDictionary(e=>e.Residual.Edge);
        var byFrom=surface.Edges.ToDictionary(e=>e.Residual.From);
        var connections=surface.LakeMouthConnections;
        var groups=connections.GroupBy(p=>(p.Value.Lake,p.Value.Outlet)).ToArray();
        foreach(var group in groups)
        {
            var order=group.OrderByDescending(p=>byId[p.Key].Residual.FlowRaw).ThenBy(p=>p.Key.Value).ToArray();
            Assert.True(order[0].Value.MainInlet);
            Assert.All(order.Skip(1),p=>Assert.False(p.Value.MainInlet));
        }
        foreach(var (id,connection) in connections)
        {
            var inlet=byId[id];
            Assert.Equal(SuefRetentionEdgeRole.LakeInlet,inlet.Role);
            Assert.Equal(SuefRetentionEdgeRole.LakeOutlet,byId[connection.Outlet].Role);
            var current=inlet;
            int steps=0;
            while(current.Residual.Edge!=connection.Outlet)
            {
                Assert.True(steps++<surface.Edges.Count);
                current=byFrom[current.Residual.To];
                if(current.Residual.Edge!=connection.Outlet)
                    Assert.True(current.Role is SuefRetentionEdgeRole.Shore or SuefRetentionEdgeRole.Submerged);
            }
            long outletMouth=surface.BranchMouthDischargeByEdge[connection.Outlet];
            long expected=connection.MainInlet?outletMouth:Math.Min(outletMouth,inlet.Residual.FlowRaw);
            Assert.Equal(expected,surface.BranchMouthDischargeByEdge[id]);
            if(!connection.MainInlet&&inlet.Residual.FlowRaw<8_000_000L)
                Assert.False(surface.HasGameplayRiver(id));
        }
        var expectedMask=surface.Edges.Where(e=>e.IsRiver&&e.Residual.FlowRaw>=4_000_000L&&
            surface.TerminalDischargeByEdge[e.Residual.Edge]>=16_000_000L&&
            surface.BranchMouthDischargeByEdge[e.Residual.Edge]>=8_000_000L);
        Assert.Equal(expectedMask.ToArray(),surface.GameplayRivers.ToArray());
        var previousIds=old.GameplayRivers.Select(e=>e.Residual.Edge).ToHashSet();
        var nextIds=surface.GameplayRivers.Select(e=>e.Residual.Edge).ToHashSet();
        int added=nextIds.Except(previousIds).Count(),removed=previousIds.Except(nextIds).Count();
        int direct=surface.Edges.Count(e=>e.Role==SuefRetentionEdgeRole.LakeInlet);
        int smallRemoved=connections.Count(p=>!p.Value.MainInlet&&byId[p.Key].Residual.FlowRaw<8_000_000L&&previousIds.Contains(p.Key)&&!nextIds.Contains(p.Key));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_MOUTH seed={seed} lakes={surface.Geometry.Lakes.Count} direct_inlets={direct} resolved_inlets={connections.Count} outlet_groups={groups.Length} multi_inlet_groups={groups.Count(g=>g.Count()>1)} small_inlets_removed={smallRemoved} rivers={previousIds.Count}/{nextIds.Count} added={added} removed={removed} runoff={surface.Source.TotalLiquidRunoffRaw}"));
    }
}
