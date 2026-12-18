using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefKnownCrossingAuthorizationTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void KnownPhysicalEdgeMatchesPreparedLandWithoutReadingOrdinalScore(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var game=config.Start();
        var geography=game.Geography;
        var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var runtime=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            game.Session.Current.Workers,config.Rules.Nutrition);
        var prepared=new SuefPreparedLandTopology(surface);
        int legal=0,rejected=0;
        foreach(var worker in runtime.Current.Workers.Workers)
        {
            var at=worker.TacticalTileId!.Value;
            var scout=new SuefMovementExplorationCandidate(surface,at);
            var known=scout.KnownTiles.ToArray();
            var allowed=prepared.Capture(scout).Crossings.ToDictionary(c=>c.Edge);
            foreach(var a in known)
            foreach(var id in topology.Cells[checked((int)a.FineStrategicCellId.Value-1)].IncidentEdgeIds)
            {
                var edge=topology.Edges[checked((int)id.Value-1)];
                var b=new PhysicalTacticalTileId(topology.Parameters,edge.IncidentCellIds.Single(c=>c!=a.FineStrategicCellId));
                var physical=new PhysicalTacticalEdgeId(topology.Parameters,id);
                var result=scout.KnownLandEdgeAt(a,b);
                Assert.Equal(allowed.ContainsKey(physical)?(PhysicalTacticalEdgeId?)physical:null,result);
                Assert.Equal(result,scout.KnownLandEdgeAt(b,a));
                if(result.HasValue)legal++;else rejected++;
                if(a!=at)continue;
                var step=new SuefFounderStep(worker.Owner,worker.Id,a,b);
                var before=runtime.Current;
                if(result.HasValue)
                {
                    var quote=runtime.QuoteTimedStep(step,includeLegacyEffort:false);
                    Assert.Equal(physical,quote.Edge);
                    Assert.Equal(0,quote.Effort);
                    Assert.Equal(physical,runtime.RequireKnownTimedEdge(step));
                    var legacy=runtime.QuoteTimedStep(step);
                    Assert.Equal(physical,legacy.Edge);
                    Assert.Equal(scout.KnownStepEffort(a,b)!.Value,legacy.Effort);
                    Assert.True(legacy.Effort>0);
                    Assert.Equal(legacy.Effort,runtime.KnownMilitaryGroundEffort(worker.Owner,a,b));
                }
                else
                {
                    Assert.Throws<ArgumentException>(()=>runtime.RequireKnownTimedEdge(step));
                    Assert.Throws<ArgumentException>(()=>runtime.QuoteTimedStep(step,includeLegacyEffort:false));
                }
                Assert.Same(before,runtime.Current);
            }
            Assert.Null(scout.KnownLandEdgeAt(at,at));
            Assert.Null(scout.KnownLandEdgeAt(at,default));
            Assert.Equal(known,scout.KnownTiles);
            Assert.Equal(0,scout.StepCount);
            Assert.Equal(0L,scout.EffortSpent);
        }
        Assert.True(legal>0&&rejected>0);
    }
}
