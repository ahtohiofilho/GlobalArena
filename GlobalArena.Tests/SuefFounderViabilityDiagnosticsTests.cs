using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// Read-only geographic comparison. No change to native placement, no
// accepted closes, no new save recipe and no economic balance assertion.
public sealed class SuefFounderViabilityDiagnosticsTests
{
    private readonly ITestOutputHelper _output;
    public SuefFounderViabilityDiagnosticsTests(ITestOutputHelper output)=>_output=output;

    private sealed record Site(StrategicCellId Node,CommodityId Item,ulong Output);
    private sealed record Selection(Site Site,int? Separation);

    [Fact]
    public void CompareCurrentAndSelfSupportFilteredFounderPools()
    {
        foreach(ulong seed in new[]{20261013UL,20261014UL})
        {
            var config=SuefExperimentalStartup.Candidate(seed,48,7,1U);
            var game=config.Start();
            var opening=game.Session.Current;
            var surface=game.Geography.Surface;
            var world=surface.Source.World;
            var topology=world.PhysicalTopology;
            var primary=game.Session.CurrentProvider.PrimaryProduction!;
            var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
            Assert.Equal(0UL,opening.Revision);
            // With H=1 and one full worker-turn, monoculture and complete
            // self-receipt, H_next>=1 iff output*conversion >= 1e12.
            ulong conversion=opening.HumanEfficiency!.SubsistenceMicroPerWholeGood;
            Assert.Equal(1_000_000UL,conversion);
            ulong threshold=checked((1_000_000_000_000UL+conversion-1UL)/conversion);
            bool Land(StrategicCellId id)=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land;
            var sites=new List<Site>();
            int land=0,landWithNeighbor=0;
            foreach(var cell in topology.Cells)
            {
                if(!Land(cell.Id)) continue;
                land++;
                if(!cell.AdjacentCellIds.Any(Land)) continue;
                landWithNeighbor++;
                var node=new PhysicalTacticalTileId(topology.Parameters,cell.Id);
                var best=primary.Crops.Values.Select(item=>new Site(cell.Id,item,
                    primary.Quote(node,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput))
                    .OrderByDescending(s=>s.Output).ThenBy(s=>s.Item.Value).First();
                if(best.Output>0UL) sites.Add(best);
            }
            var filtered=sites.Where(s=>s.Output>=threshold).ToArray();
            var distribution=sites.Select(s=>s.Output).OrderBy(q=>q).ToArray();
            ulong Percentile(int percent)=>distribution[(distribution.Length-1)*percent/100];
            string terrainMix=string.Join(";",filtered.GroupBy(s=>surface.TerrainAt(s.Node))
                .OrderBy(g=>g.Key).Select(g=>$"{g.Key}:{g.Count()}"));
            _output.WriteLine($"J6C1B POOL seed={seed} cells={topology.Cells.Count} land={land} land_with_neighbor={landWithNeighbor} positive={sites.Count} threshold_micro={threshold} eligible={filtered.Length} below_025={sites.Count(s=>s.Output<250_000UL)} below_050={sites.Count(s=>s.Output<500_000UL)} below_075={sites.Count(s=>s.Output<750_000UL)} p10={Percentile(10)} median={Percentile(50)} p90={Percentile(90)} max={distribution[^1]} terrain={terrainMix}");

            // Characterize the exact current seed-index + max-min graph
            // algorithm independently, then restrict only its candidate pool.
            // Distances include water, not travel cost or commercial access.
            Selection[] Select(IReadOnlyList<Site> pool)
            {
                if(pool.Count<owners.Length) return Array.Empty<Selection>();
                var distance=Enumerable.Repeat(int.MaxValue,topology.Cells.Count).ToArray();
                int Index(StrategicCellId id)=>checked((int)id.Value-1);
                void Include(StrategicCellId start)
                {
                    var queue=new Queue<StrategicCellId>();
                    distance[Index(start)]=0;
                    queue.Enqueue(start);
                    while(queue.TryDequeue(out var node))
                    {
                        int next=checked(distance[Index(node)]+1);
                        foreach(var neighbor in topology.Cells[Index(node)].AdjacentCellIds)
                        {
                            int at=Index(neighbor);
                            if(distance[at]<=next) continue;
                            distance[at]=next;
                            queue.Enqueue(neighbor);
                        }
                    }
                }
                var chosen=new List<Selection>();
                foreach(var owner in owners)
                {
                    var site=chosen.Count==0?pool[checked((int)(world.Seed%(ulong)pool.Count))]:
                        pool.Where(s=>distance[Index(s.Node)]>0)
                            .OrderByDescending(s=>distance[Index(s.Node)]).ThenByDescending(s=>s.Output)
                            .ThenBy(s=>s.Node.Value).First();
                    chosen.Add(new(site,chosen.Count==0?null:distance[Index(site.Node)]));
                    Include(site.Node);
                }
                return chosen.ToArray();
            }
            var current=Select(sites);
            Assert.Equal(owners.Length,current.Length);
            var proposed=Select(filtered);
            var newConfig=SuefExperimentalStartup.Candidate(seed,48,7);
            Assert.Equal(threshold,newConfig.Rules.FounderMinimumCropOutputMicro);
            var nativeNew=SuefNewGame.StartPrepared(game.Geography,newConfig.Rules,newConfig.Roster,newConfig.Human,newConfig.Ai);
            Assert.Equal(0UL,nativeNew.Session.Current.Revision);
            Assert.Empty(nativeNew.Session.Accepted);
            Assert.Equal(owners.Length,proposed.Length);
            if(proposed.Length>0)
            {
                Assert.Equal(owners.Length,proposed.Length);
                Assert.Equal(owners.Length,proposed.Select(s=>s.Site.Node).Distinct().Count());
                Assert.All(proposed,s=>Assert.True(s.Site.Output>=threshold));
            }
            for(int i=0;i<owners.Length;i++)
            {
                var owner=owners[i];
                var native=Assert.Single(opening.Workers.Workers,w=>w.Owner==owner);
                var old=current[i];
                Assert.Equal(old.Site.Node,native.TacticalTileId!.Value.FineStrategicCellId);
                Assert.Equal(old.Site.Item,native.Commodity);
                Assert.Equal(old.Site.Output,native.OutputMicroPerTurn);
                var actualNew=Assert.Single(nativeNew.Session.Current.Workers.Workers,w=>w.Owner==owner);
                Assert.Equal(proposed[i].Site.Node,actualNew.TacticalTileId!.Value.FineStrategicCellId);
                Assert.Equal(proposed[i].Site.Item,actualNew.Commodity);
                Assert.Equal(proposed[i].Site.Output,actualNew.OutputMicroPerTurn);
                var next=proposed[i];
                _output.WriteLine($"J6C1B FOUNDER seed={seed} owner={owner.Value} old_tile={old.Site.Node.Value} old_terrain={surface.TerrainAt(old.Site.Node)} old_item={old.Site.Item.Value} old_quote={old.Site.Output} old_distance={old.Separation} new_tile={next?.Site.Node.Value} new_terrain={(next is null?"none":surface.TerrainAt(next.Site.Node).ToString())} new_item={next?.Site.Item.Value} new_quote={next?.Site.Output} new_distance={next?.Separation}");
            }
            string newMin=proposed.Length==0?"none":proposed.Skip(1).Min(s=>s.Separation!.Value).ToString();
            Assert.Same(opening,game.Session.Current);
            Assert.Empty(game.Session.Accepted);
            _output.WriteLine($"J6C1B COMPLETE seed={seed} native_match=true proposed_count={proposed.Length} old_min_distance={current.Skip(1).Min(s=>s.Separation!.Value)} new_min_distance={newMin} turns=0");
            if(seed==20261013UL)
            {
                // Old recipe must still reproduce the exact accepted pre-v2 history.
                game.Player.Advance();game.Player.Advance();
                const string oldHash="C614DC7CADFD84D4E8B49585E5D504BBB895BD31F03B6452F176EC37BB9E3993";
                Assert.Equal(oldHash,game.Session.LatestAccepted!.Hash.HexDigest);
                using var replay=new MemoryStream();
                SuefEconomicReplayArchive.Write(replay,game.Session);
                using var envelope=new MemoryStream();
                using var continuation=new MemoryStream();
                SuefPlayerContinuationArchive.Write(continuation,config.World.Physical,game.Player.CaptureContinuation());
                var oldRecipe=new SuefCandidateRecipe(seed,48,7,1U);
                SuefCandidateSaveFile.Write(envelope,oldRecipe,replay.ToArray(),continuation.ToArray());
                envelope.Position=0;
                var payload=SuefCandidateSaveFile.Read(envelope);
                var restored=payload.Recipe.Compose().RestoreAcceptedPrepared(new MemoryStream(payload.Replay),game.Geography);
                Assert.Equal(oldHash,restored.Session.LatestAccepted!.Hash.HexDigest);
                var intent=SuefPlayerContinuationArchive.Read(new MemoryStream(payload.Continuation),config.World.Physical);
                var player=SuefPlayerSession.RestoreContinuation(restored.Session,config.Human,config.Ai,intent);
                Assert.Equal(game.Player.CaptureContinuation().OpeningHash,player.CaptureContinuation().OpeningHash);
                _output.WriteLine("J6C1C RECIPE_V1_PASS historical_hash=true replay=true continuation=true");
            }
        }
    }
}
