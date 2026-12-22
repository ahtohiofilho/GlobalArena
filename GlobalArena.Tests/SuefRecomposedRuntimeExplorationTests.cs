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
}
