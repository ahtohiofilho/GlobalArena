using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedCalendarTests
{
    [Fact]
    public void NativeSchedulerUsesRecomposedEffortAndTileProductionWithoutPublication()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var session=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();var demand=config.Rules.Settlement.Demand;
        var time=config.Rules.Time with {PhysicalGroundEffort=true};
        var opening=session.Current;
        var stationary=SuefPhysicalCalendar.EvaluateRecomposed(session,Array.Empty<SuefFounderStep>(),time,demand,provider);
        Assert.Equal((ulong)opening.Workers.Workers.Count*1_000_000UL,stationary.Calendar.TotalPresenceMicro);
        var expected=SuefTileProductivityProjection.Project(opening,provider.Primary,
            opening.Workers.Workers.ToDictionary(w=>w.Id),stationary.Timeline);
        Assert.Equal(expected,stationary.Calendar.Production.ToArray());
        Assert.True(stationary.Calendar.TotalProductionMicro>0UL);
        var collected=SuefNaturalFoodCollection.ReadUninstalledRemainder(stationary,provider.Primary);
        Assert.Equal(opening.Workers.Workers.Count,collected.Count);
        foreach(var row in collected)
        {
            Assert.Equal(1_000_000U,row.DurationMicro);
            Assert.Equal(0U,row.StartMicro);
            Assert.Equal(row.NaturalWholeTurnOutputMicro/2,row.CollectedMicro);
        }
        var worker=opening.Workers.Workers.First();
        var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=opening.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var target=scout.KnownTiles.First(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue);
        var edge=scout.KnownLandEdgeAt(origin,target)!.Value;
        ulong effort=provider.GroundEffort(edge);
        Assert.True(effort>0UL);
        var step=new SuefFounderStep(worker.Owner,worker.Id,origin,target);
        var moved=SuefPhysicalCalendar.EvaluateRecomposed(session,new[]{step},time,demand,provider);
        var again=SuefPhysicalCalendar.EvaluateRecomposed(session,new[]{step},time,demand,provider);
        Assert.Equal(moved.After,again.After);
        Assert.Equal(moved.Timeline.ToArray(),again.Timeline.ToArray());
        Assert.Equal(moved.Calendar.Production.ToArray(),again.Calendar.Production.ToArray());
        ulong duration=time.DurationPhysicalMicro(effort);
        var travel=Assert.Single(moved.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Traveling);
        Assert.Equal((uint)Math.Min(1_000_000UL,duration),travel.DurationMicro);
        if(duration>1_000_000UL)
        {
            var pending=Assert.Single(moved.Ending.EdgeTravels.Pending);
            Assert.Equal(duration-1_000_000UL,pending.RemainingMicro);
            Assert.Equal(origin,moved.Ending.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
            Assert.Equal(opening.SuefExploration!.KnownByOwner(worker.Owner).ToArray(),
                moved.Ending.SuefExploration!.KnownByOwner(worker.Owner).ToArray());
        }
        else
        {
            Assert.Empty(moved.Ending.EdgeTravels.Pending);
            Assert.Equal(target,moved.Ending.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
            Assert.Contains(target,moved.Ending.SuefExploration!.Observations.Single(o=>o.Worker==worker.Id).VisitedTiles);
        }
        // Even a carried configured crossing can be evaluated to completion
        // with an explicit faster diagnostic clock, without mutating policy.
        var fast=time with {EffortUnitsPerTurn=uint.MaxValue};
        var arrived=SuefPhysicalCalendar.EvaluateRecomposed(session,new[]{step},fast,demand,provider);
        Assert.Empty(arrived.Ending.EdgeTravels.Pending);
        Assert.Equal(target,arrived.Ending.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Equal(0UL,arrived.Ending.Revision);
        var arrivalFood=SuefNaturalFoodCollection.ReadUninstalledRemainder(arrived,provider.Primary);
        Assert.Equal(arrivalFood.ToArray(),SuefNaturalFoodCollection.ReadUninstalledRemainder(arrived,provider.Primary).ToArray());
        var remaining=arrived.Timeline.SingleOrDefault(s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        if(remaining is not null)
        {
            var best=provider.Primary.Crops.Values.Select(c=>(Item:c,Output:provider.Primary.Quote(target,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput))
                .OrderByDescending(q=>q.Output).ThenBy(q=>q.Item.Value).First();
            if(best.Output>0UL)
            {
                var food=Assert.Single(arrivalFood,r=>r.Worker==worker.Id);
                Assert.Equal(target,food.Node);Assert.Equal(best.Item,food.Commodity);
                Assert.Equal(remaining.StartMicro,food.StartMicro);
                Assert.Equal(remaining.DurationMicro,food.DurationMicro);
                Assert.Equal(1_000_000UL,(ulong)food.StartMicro+food.DurationMicro);
                Assert.Equal(checked((ulong)((BigInteger)best.Output*remaining.DurationMicro/2_000_000UL)),food.CollectedMicro);
            }
            else Assert.DoesNotContain(arrivalFood,r=>r.Worker==worker.Id);
        }
        else Assert.DoesNotContain(arrivalFood,r=>r.Worker==worker.Id);
        var movedFood=SuefNaturalFoodCollection.ReadUninstalledRemainder(moved,provider.Primary);
        if(duration>=1_000_000UL)Assert.DoesNotContain(movedFood,r=>r.Worker==worker.Id);
        Console.WriteLine($"GA_ECON_CAPITAL03A_COLLECTION stationary={collected.Count} arrival={arrivalFood.Count} travel={travel.DurationMicro} preview_only=true");
        Assert.False(arrived.Ending.Treasury.IsInitialized);
        Assert.Same(opening,session.Current);Assert.Empty(session.AcceptedSteps);
        Assert.Throws<InvalidOperationException>(()=>arrived.Ending.AdvanceRevision());
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.Evaluate(session,new[]{step},time,demand));
        Console.WriteLine($"GA_FAULT_CALENDAR effort={effort} duration={duration} stationary_goods={stationary.Calendar.TotalProductionMicro} moved_goods={moved.Calendar.TotalProductionMicro}");
    }
}
