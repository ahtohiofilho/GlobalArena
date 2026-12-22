using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedConsecutiveCivilianTests
{
    [Fact]
    public void ConsecutiveClosesRetainReceiptsNutritionSpecializationAndActualPriorWork()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();var genesis=source.Current;
        var worker=genesis.Workers.Workers.First();var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var target=scout.KnownTiles.First(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue);
        var step=new SuefFounderStep(worker.Owner,worker.Id,origin,target);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var first=SuefRecomposedFirstPublication.Publish(source,new[]{step},time,provider,rules.Settlement,rules.Cycle);
        var second=first.Advance(Array.Empty<SuefFounderStep>());
        var repeat=first.Advance(Array.Empty<SuefFounderStep>());
        var third=second.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(second.Hash,repeat.Hash);
        Assert.Equal(second.Specialization.Rows.ToArray(),repeat.Specialization.Rows.ToArray());
        Assert.Equal(second.Close.Economic.Result.Accounting.Lines.ToArray(),repeat.Close.Economic.Result.Accounting.Lines.ToArray());
        Assert.Equal(second.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            repeat.Close.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Equal(1UL,first.State.Revision);Assert.Equal(2UL,second.State.Revision);Assert.Equal(3UL,third.State.Revision);
        foreach(var (prior,next) in new[]{(first,second),(second,third)})
        {
            Assert.Same(prior.State,next.Close.Physical.Beginning);
            Assert.Equal(next.State.Revision,next.Close.Economic.Ordinal);
            Assert.Equal(next.State.Revision,next.State.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(next.State.Revision,next.State.HumanEfficiency!.SourceCycle);
            Assert.Equal(next.Nutrition!.Records.ToArray(),next.State.HumanEfficiency.Records.ToArray());
            foreach(var owner in config.Roster.Civilizations)
                Assert.Equal(prior.State.Treasury.Get(owner).CashScaled+next.Close.Credits[owner],next.State.Treasury.Get(owner).CashScaled);
            Assert.Equal(next.Close.Physical.Calendar.TotalProductionMicro,next.Close.Economic.Result.Market.SoldGoodsMicro);
            Assert.Equal(consumers.Binding,next.Close.Economic.History.RecomposedBinding);
            var expected=SuefTileProductivityProjection.Project(prior.State,provider.Primary,
                next.Close.Physical.ProductionWorkers.ToDictionary(w=>w.Id),next.Close.Physical.Timeline);
            Assert.Equal(expected,next.Close.Physical.Calendar.Production.ToArray());
            Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.Fork().Current));
            Assert.All(prior.Specialization.Rows,r=>Assert.NotNull(next.Specialization.Read(r.Node)));
            // Independent audit of the real prior-work rights and history
            // against the same accepted ending territory, no invented port.
            var opening=next.Close.Physical.CaptureRecomposedSettlementLogistics(provider.Logistics,prior);
            var history=opening.Shared.Restore(prior.Close.Economic.History);
            var frozen=opening.Shared.Freeze(opening.Land,rules.Cycle.ReferenceAutonomyHalfEdges,
                rules.Cycle.AutonomyLaw,history,rules.Cycle.PenaltyMicro);
            foreach(var (seller,scope) in frozen.Sellers)
            {
                foreach(var link in scope.Autonomy.Graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess))
                {
                    var access=link.PortAccess!.Value;
                    Assert.Contains(prior.Close.ClosedWork,w=>w.Owner==seller&&w.Node.FineStrategicCellId==access.Land);
                }
            }
        }
        Assert.NotNull(third.Specialization.Read(origin)); // dormant founder selection retained
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.EvaluateRecomposed(second.Fork(),
            Array.Empty<SuefFounderStep>(),time,rules.Settlement.Demand,provider,first));
        // Explicit slower diagnostic clock creates a journey that spans
        // two actual closes; it resumes without a repeated command.
        var effort=provider.GroundEffort(scout.KnownLandEdgeAt(origin,target)!.Value);
        uint speed=checked((uint)Math.Max(1UL,(effort+1_999_999UL)/2_000_000UL));
        var slow=time with {EffortUnitsPerTurn=speed};
        Assert.InRange(slow.DurationPhysicalMicro(effort),1_000_001UL,2_000_000UL);
        var carry=SuefRecomposedFirstPublication.Publish(source,new[]{step},slow,provider,rules.Settlement,rules.Cycle);
        var pending=Assert.Single(carry.State.EdgeTravels.Pending);
        var arrival=carry.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(arrival.State.EdgeTravels.Pending);
        Assert.Equal(target,arrival.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Equal((uint)pending.RemainingMicro,Assert.Single(arrival.Close.Physical.Timeline,
            s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Traveling).DurationMicro);
        Assert.Equal(origin,carry.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Same(genesis,source.Current);Assert.Empty(source.AcceptedSteps);
        Assert.Throws<InvalidOperationException>(()=>third.State.AdvanceRevision());
        Console.WriteLine($"GA_FAULT_CONSECUTIVE revisions={first.State.Revision},{second.State.Revision},{third.State.Revision} third_goods={third.Close.Economic.Result.Market.SoldGoodsMicro} selections={third.Specialization.Rows.Count} carried_remaining={pending.RemainingMicro} arrived=true");
    }
}
