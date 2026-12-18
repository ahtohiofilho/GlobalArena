using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefRiverMouthCutTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void TwoCutsRetainOnlyQualifyingReachesAndTerminalDischarge(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var surface=SuefNewGame.Prepare(config.World).Surface;
        var flow=surface.Loss.Flow;
        var downstream=flow.Edges.ToDictionary(e=>e.From);
        var terminals=flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex).ToHashSet();
        var baseline=surface.MaterializedRivers(1_000_000);
        var local=surface.MaterializedRivers(2_000_000);
        var eligible=surface.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        Assert.NotEmpty(eligible);
        Assert.Equal(flow.Edges.Count,surface.TerminalDischargeByEdge.Count);
        // Independently walk each reach downstream through the entire
        // conserved network, including submerged and noncanonical reaches.
        foreach(var e in flow.Edges)
        {
            var final=e;
            int steps=0;
            while(downstream.TryGetValue(final.To,out var next))
            {
                final=next;
                Assert.True(++steps<=flow.Edges.Count);
            }
            Assert.Contains(final.To,terminals);
            Assert.Equal(final.FlowRaw,surface.TerminalDischargeByEdge[e.Edge]);
        }
        Assert.True(eligible.IsSubsetOf(local.Select(r=>r.Residual.Edge)));
        Assert.All(local,r=>Assert.Equal(surface.TerminalDischargeByEdge[r.Residual.Edge]>=8_000_000,
            eligible.Contains(r.Residual.Edge)));
        Assert.True(eligible.SetEquals(surface.RiversForGameplay(1).Select(r=>r.Residual.Edge)));
        Assert.True(eligible.SetEquals(surface.RiversForGameplay(4_000_000).Select(r=>r.Residual.Edge)));
        Assert.True(eligible.Count<baseline.Count);
        var removed=local.Where(r=>!eligible.Contains(r.Residual.Edge)).ToArray();
        Assert.NotEmpty(removed);
        var control=SuefRetentionIntegratedCandidate.Generate(surface.Source,surface.GeometryProfile,
            config.World.RetentionLossRaw,overflowAtSpill:true,gameplayRiverCutoffRaw:1_000_000);
        Assert.Equal(control.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(control.ChangedTerrain.OrderBy(p=>p.Key.Value),surface.ChangedTerrain.OrderBy(p=>p.Key.Value));
        Assert.Equal(control.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(control.Loss.Flow.Vertices.ToArray(),flow.Vertices.ToArray());
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        Assert.All(removed,r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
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
        Console.WriteLine(FormattableString.Invariant($"GA_RIVERMOUTH seed={seed} baseline={baseline.Count} local_cut={local.Count} combined={eligible.Count} mouth_removed={removed.Length} wetlands={surface.ChangedTerrain.Values.Count(t=>t==SuefTerrainKind.Wetland)} runoff={surface.Source.TotalLiquidRunoffRaw}"));
    }
}
