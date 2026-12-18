using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRiverMouthCutTests
{
    [Fact]
    public void WeakTributaryMouthRejectsUpstreamReachEvenWhenItsFlowIsHigher()
    {
        // 1: trunk mouth, 2: main continuation, 3: weak tributary,
        // 4: upstream reach before loss, 5: nested tributary.
        FoundationBoundaryHydrologyEdge E(ulong id,ulong from,ulong to,long flow)
            =>new(new StrategicEdgeId(id),new StrategicVertexId(from),new StrategicVertexId(to),flow);
        var edges=new[]{E(1,2,1,10_000_000),E(2,3,2,8_000_000),
            E(3,4,2,1_000_000),E(4,5,4,4_000_000),E(5,6,4,3_000_000),
            E(6,7,3,3_000_000),E(7,8,3,3_000_000)};
        var mouths=SuefRiverMouthDischarge.ComputeBranchMouths(edges,new[]{new StrategicVertexId(1)});
        Assert.Equal(10_000_000L,mouths[new StrategicEdgeId(1)]);
        Assert.Equal(10_000_000L,mouths[new StrategicEdgeId(2)]);
        foreach(ulong id in new ulong[]{3,4,5})Assert.Equal(1_000_000L,mouths[new StrategicEdgeId(id)]);
        // Equal incoming flows break ties on canonical edge ID.
        Assert.Equal(10_000_000L,mouths[new StrategicEdgeId(6)]);
        Assert.Equal(3_000_000L,mouths[new StrategicEdgeId(7)]);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void ThreeCutsRetainOnlyQualifyingReachesAndMouthDischarges(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var surface=SuefNewGame.Prepare(config.World).Surface;
        var flow=surface.Loss.Flow;
        var downstream=flow.Edges.ToDictionary(e=>e.From);
        var strongest=flow.Edges.GroupBy(e=>e.To).ToDictionary(g=>g.Key,g=>g.OrderByDescending(e=>e.FlowRaw).ThenBy(e=>e.Edge.Value).First().Edge);
        var terminals=flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex).ToHashSet();
        var baseline=surface.MaterializedRivers(1_000_000);
        var local=surface.MaterializedRivers(2_000_000);
        var eligible=surface.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        Assert.NotEmpty(eligible);
        Assert.Equal(flow.Edges.Count,surface.TerminalDischargeByEdge.Count);
        Assert.Equal(flow.Edges.Count,surface.BranchMouthDischargeByEdge.Count);
        // Independently walk each reach downstream through the entire
        // conserved network, including submerged and noncanonical reaches.
        foreach(var e in flow.Edges)
        {
            var final=e;
            int steps=0;
            long branchMinimum=long.MaxValue;
            while(downstream.TryGetValue(final.To,out var next))
            {
                if(strongest[final.To]!=final.Edge)branchMinimum=Math.Min(branchMinimum,final.FlowRaw);
                final=next;
                Assert.True(++steps<=flow.Edges.Count);
            }
            Assert.Contains(final.To,terminals);
            Assert.Equal(final.FlowRaw,surface.TerminalDischargeByEdge[e.Edge]);
            Assert.Equal(Math.Min(branchMinimum,final.FlowRaw),surface.BranchMouthDischargeByEdge[e.Edge]);
        }
        Assert.True(eligible.IsSubsetOf(local.Select(r=>r.Residual.Edge)));
        var twoCuts=local.Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=8_000_000).ToArray();
        Assert.All(local,r=>Assert.Equal(surface.TerminalDischargeByEdge[r.Residual.Edge]>=8_000_000&&
            surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=2_000_000,eligible.Contains(r.Residual.Edge)));
        var tributaryRemoved=twoCuts.Where(r=>!eligible.Contains(r.Residual.Edge)).ToArray();
        Assert.Equal(seed==20261013UL?2948:1839,twoCuts.Length);
        Assert.True(eligible.SetEquals(surface.RiversForGameplay(1).Select(r=>r.Residual.Edge)));
        Assert.True(eligible.SetEquals(surface.RiversForGameplay(4_000_000).Select(r=>r.Residual.Edge)));
        Assert.True(eligible.Count<baseline.Count);
        var removed=local.Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]<8_000_000).ToArray();
        Assert.NotEmpty(removed);
        var control=SuefRetentionIntegratedCandidate.Generate(surface.Source,surface.GeometryProfile,
            config.World.RetentionLossRaw,overflowAtSpill:true,gameplayRiverCutoffRaw:1_000_000);
        Assert.Equal(control.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(control.ChangedTerrain.OrderBy(p=>p.Key.Value),surface.ChangedTerrain.OrderBy(p=>p.Key.Value));
        Assert.Equal(control.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(control.Loss.Flow.Vertices.ToArray(),flow.Vertices.ToArray());
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        Assert.All(removed.Concat(tributaryRemoved),r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
        var topology=surface.Source.World.PhysicalTopology;
        var witness=removed.First(r=>topology.Edges[checked((int)r.Residual.Edge.Value-1)].IncidentCellIds
            .All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land));
        var edge=topology.Edges[checked((int)witness.Residual.Edge.Value-1)];
        var from=new PhysicalTacticalTileId(topology.Parameters,edge.IncidentCellIds[0]);
        var to=new PhysicalTacticalTileId(topology.Parameters,edge.IncidentCellIds[1]);
        var scout=new SuefMovementExplorationCandidate(surface,from);
        Assert.Equal(SuefTacticalCrossingKind.Ordinary,scout.KnownCrossingAt(from,to));
        var continuity=new SuefAquaticContinuityProbe(surface,1L);
        Assert.False(continuity.IsPotentialAccess(new FoundationAquaticBankAccess(edge.IncidentCellIds[0],FoundationAquaticLocation.River(edge.Id))));
        Console.WriteLine(FormattableString.Invariant($"GA_RIVERMOUTH seed={seed} baseline={baseline.Count} local_cut={local.Count} combined={eligible.Count} mouth_removed={removed.Length} two_cuts={twoCuts.Length} tributary_removed={tributaryRemoved.Length} wetlands={surface.ChangedTerrain.Values.Count(t=>t==SuefTerrainKind.Wetland)} runoff={surface.Source.TotalLiquidRunoffRaw}"));
    }
}
