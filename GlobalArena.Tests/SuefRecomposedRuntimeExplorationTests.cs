using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedRuntimeExplorationTests
{
    [Fact]
    public void VerifiedMovementAndProviderCaptureShareActualOpeningKnowledge()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var session=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var hasher=new CanonicalWorldStateHasher();
        var genesis=session.Current;
        Assert.Equal(hasher.Compute(SuefNewGame.ComposeFaultGenesis(consumers,founders,config.Roster,config.Rules.Nutrition)),hasher.Compute(genesis));
        var provider=consumers.CreateLogisticsOpening();
        // Cold query before the planetary land index can be created.
        // Assert the old two-stage result exactly, including order, then
        // repeat after movement and on the reconstructed branch.
        AssertLocalConstruction(session,world);
        AssertLocalChoices(session);
        var before=provider.CaptureSessionOpening(session);
        var worker=genesis.Workers.Workers.First();
        var owner=worker.Owner;var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var target=scout.KnownTiles.First(t=>scout.KnownStepEffort(origin,t).HasValue);
        var invalid=scout.KnownTiles.FirstOrDefault(t=>world.SurfaceAt(t.FineStrategicCellId)!=FoundationFineSurfaceKind.Land);
        if(invalid.IsValid)
        {
            Assert.Equal(SuefExplorationStepResult.WaterBlocked,session.TryStep(new(owner,worker.Id,origin,invalid)));
            Assert.Same(genesis,session.Current);
        }
        var step=new SuefFounderStep(owner,worker.Id,origin,target);
        Assert.Equal(SuefExplorationStepResult.Moved,scout.TryStep(target));
        Assert.Equal(SuefExplorationStepResult.Moved,session.TryStep(step));
        Assert.Equal(0UL,session.Current.Revision);
        Assert.Equal(target,session.Position(owner,worker.Id));
        Assert.Equal(scout.KnownTiles.ToArray(),session.Knowledge(owner).KnownTiles.ToArray());
        Assert.Equal(scout.EffortSpent,session.Current.SuefExploration!.Observations.Single(r=>r.Worker==worker.Id).EffortSpent);
        Assert.NotEqual(hasher.Compute(genesis),hasher.Compute(session.Current));
        Assert.Equal(step,Assert.Single(session.AcceptedSteps));
        Assert.Throws<InvalidOperationException>(()=>session.Current.AdvanceRevision());
        Assert.Throws<InvalidOperationException>(()=>session.SpendTimedCrossing(step,1UL,1U));
        var fork=session.Fork();
        Assert.Equal(hasher.Compute(session.Current),hasher.Compute(fork.Current));
        Assert.Equal(session.AcceptedSteps.ToArray(),fork.AcceptedSteps.ToArray());
        Assert.True(fork.Knowledge(owner).BelongsToFault(world));
        AssertLocalConstruction(fork,world);
        AssertLocalChoices(session);
        AssertLocalChoices(fork);
        var after=provider.CaptureSessionOpening(session);
        after.Shared.RequireCyclePolicy(config.Rules.Cycle);
        Assert.Equal(session.KnownLand(owner).Land.ToArray(),after.Land[owner].KnownLand.ToArray());
        Assert.All(before.Land[owner].KnownLand,t=>Assert.Contains(t,after.Land[owner].KnownLand));
        var quotes=after.Shared.Freeze(after.Land,config.Rules.Cycle.ReferenceAutonomyHalfEdges,config.Rules.Cycle.AutonomyLaw);
        Assert.All(quotes.Sellers.Values,q=>Assert.DoesNotContain(q.Autonomy.Graph.Links,l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess));
        Assert.Throws<ArgumentException>(()=>provider.CaptureSessionOpening(
            WorldState.SuefGenesisExploration.Create(donor,config.Roster,
                SuefNewGame.PlaceFounders(donor,new SuefPrimaryProduction(donor,config.Rules.Production,
                    GlobalArena.Foundation.Agriculture.CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U)),
                    new CommodityId(1U),new CommodityId(2U)),config.Roster,true,config.Rules.FounderMinimumCropOutputMicro))));
        Console.WriteLine($"GA_FAULT_RUNTIME_EXPLORATION workers={genesis.Workers.Workers.Count} known_before={before.Land[owner].KnownLandCount} known_after={after.Land[owner].KnownLandCount} steps={session.AcceptedSteps.Count}");
    }

    private static void AssertLocalConstruction(WorldState.SuefGenesisExploration session,SuefPreparedFaultWorld world)
    {
        var state=session.Current;
        var topology=world.Topology;
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        int checkedSites=0;
        foreach(var worker in state.Workers.Workers)
        {
            var owner=worker.Owner;
            var node=worker.TacticalTileId!.Value;
            var known=session.Knowledge(owner).KnownTiles;
            // Include known-edge incidence and one completely unknown edge.
            var candidates=known.SelectMany(t=>topology.Cells[checked((int)t.FineStrategicCellId.Value-1)].IncidentEdgeIds)
                .Distinct().ToList();
            var unknown=topology.Edges.First(e=>e.IncidentCellIds.All(c=>!known.Contains(Tile(c))));
            candidates.Add(unknown.Id);
            // Collect actuals before materializing the reference land index.
            var rows=new List<(StrategicEdgeId Id,PhysicalTacticalTileId? Worker,StrategicCellId? Bank,bool Actual)>();
            foreach(var id in candidates)
            {
                var edge=topology.Edges[checked((int)id.Value-1)];
                foreach(PhysicalTacticalTileId? labor in new PhysicalTacticalTileId?[]{null,node,Tile(edge.IncidentCellIds[0]),Tile(edge.IncidentCellIds[1])}.Distinct())
                    foreach(StrategicCellId? bank in new StrategicCellId?[]{null,edge.IncidentCellIds[0],edge.IncidentCellIds[1]})
                    {
                        long before=GC.GetAllocatedBytesForCurrentThread();
                        bool actual=session.IsKnownConstructionSite(owner,new(topology.Parameters,id),labor,bank);
                        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                        Assert.InRange(bytes,0L,65_536L);
                        rows.Add((id,labor,bank,actual));
                    }
            }
            var land=session.KnownLand(owner).Crossings;
            foreach(var row in rows)
            {
                var edge=topology.Edges[checked((int)row.Id.Value-1)];
                var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
                var sa=world.SurfaceAt(a);var sb=world.SurfaceAt(b);
                bool expected=false;
                if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)
                {
                    bool bankOk=row.Bank is not { } bank||
                        edge.IncidentCellIds.Contains(bank)&&(!row.Worker.HasValue||row.Worker.Value.FineStrategicCellId==bank)&&
                        world.Rivers.Rivers.Any(r=>r.Edge==row.Id);
                    expected=bankOk&&land.Any(c=>c.Edge==new PhysicalTacticalEdgeId(topology.Parameters,row.Id)&&
                        (!row.Worker.HasValue||c.A==row.Worker.Value||c.B==row.Worker.Value));
                }
                else if(!row.Bank.HasValue&&((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                    (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater)))
                {
                    var shore=Tile(sa==FoundationFineSurfaceKind.Land?a:b);
                    expected=(!row.Worker.HasValue||row.Worker.Value==shore)&&known.Contains(Tile(a))&&known.Contains(Tile(b));
                }
                Assert.Equal(expected,row.Actual);
                checkedSites++;
            }
        }
        Assert.Same(state,session.Current);
        Console.WriteLine($"GA_ECON_PERF01C_SITES checks={checkedSites} parity=true cold_bound=true");
    }

    internal static void AssertLocalChoices(WorldState.SuefGenesisExploration session)
    {
        var state=session.Current;
        foreach(var worker in state.Workers.Workers)
        {
            var origin=worker.TacticalTileId!.Value;
            // Includes the first (cold) call; generous guard, not a time
            // benchmark. Old G48 planetary preparation alone is ~30 MB.
            long before=GC.GetAllocatedBytesForCurrentThread();
            var actual=SuefRecomposedFirstPublication.ReadPlayerMoveChoicesCore(session,worker.Owner,worker.Id);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.InRange(bytes,0L,65_536L);
            var expected=new List<PhysicalTacticalTileId>();
            if(worker.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other &&
                !state.EdgeTravels.Pending.Any(p=>p.Worker==worker.Id))
                foreach(var target in session.KnownLand(worker.Owner).Crossings.Where(c=>c.A==origin||c.B==origin)
                    .Select(c=>c.A==origin?c.B:c.A).Distinct().OrderBy(n=>n.FineStrategicCellId.Value))
                {
                    try{session.RequireKnownTimedEdge(new(worker.Owner,worker.Id,origin,target));}
                    catch(ArgumentException){continue;}
                    expected.Add(target);
                }
            Assert.Equal(expected.ToArray(),actual.ToArray());
            foreach(var target in actual)
                Assert.True(session.RequireKnownTimedEdge(new(worker.Owner,worker.Id,origin,target)).IsValid);
            Assert.Same(state,session.Current);
            Console.WriteLine($"GA_ECON_PERF01B_LOCAL worker={worker.Id.Value} choices={actual.Count} alloc={bytes} parity=true");
        }
    }
}
