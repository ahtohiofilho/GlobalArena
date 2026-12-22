using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedEconomicCloseTests
{
    [Fact]
    public void ActualMarketReconcilesGoodsMoneyAndHistoryFromPrivateCalendar()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var session=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();var rules=config.Rules;
        var time=rules.Time with {PhysicalGroundEffort=true};
        var genesis=session.Current;
        var worker=genesis.Workers.Workers.First();
        var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var target=scout.KnownTiles.First(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue);
        var step=new SuefFounderStep(worker.Owner,worker.Id,origin,target);
        SuefRecomposedEconomicClose Close(params SuefFounderStep[] commands)=>
            SuefRecomposedEconomicClose.Evaluate(session,commands,time,provider,rules.Settlement,rules.Cycle);
        var stationary=Close();var moved=Close(step);var replay=Close(step);
        foreach(var proposal in new[]{stationary,moved,replay})
        {
            var result=proposal.Economic.Result;
            Assert.Equal(1UL,proposal.Economic.Ordinal);
            Assert.Equal(proposal.Physical.Calendar.TotalProductionMicro,result.Market.SoldGoodsMicro);
            Assert.Equal(result.Market.GrossScaled,result.Market.FreightScaled+result.Market.TreasuryCreditScaled);
            Assert.Equal(result.Market.TreasuryCreditScaled,proposal.Credits.Values.Aggregate(BigInteger.Zero,(a,b)=>a+b));
            Assert.True(result.Market.SoldGoodsMicro>0UL);
            Assert.True(result.Market.TreasuryCreditScaled>0);
            Assert.Equal(config.Roster.Civilizations.Count,proposal.Credits.Count);
            Assert.Equal(consumers.Binding,proposal.Economic.History.RecomposedBinding);
            Assert.Equal(0UL,proposal.Physical.Ending.Revision);
            Assert.False(proposal.Physical.Ending.Treasury.IsInitialized);
            var ownWork=proposal.Physical.Timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
            Assert.Equal(ownWork,proposal.ClosedWork.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)));
        }
        Assert.Equal(moved.Physical.After,replay.Physical.After);
        Assert.Equal(moved.Physical.Timeline.ToArray(),replay.Physical.Timeline.ToArray());
        Assert.Equal(moved.Economic.Result.Accounting.Lines.ToArray(),replay.Economic.Result.Accounting.Lines.ToArray());
        Assert.Equal(moved.Economic.Result.Accounting.Accounts.ToArray(),replay.Economic.Result.Accounting.Accounts.ToArray());
        Assert.Equal(moved.ClosedWork.ToArray(),replay.ClosedWork.ToArray());
        Assert.Equal(moved.Economic.History.ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Economic.History.ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Equal(moved.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Economic.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Same(genesis,session.Current);Assert.Empty(session.AcceptedSteps);
        Assert.Throws<InvalidOperationException>(()=>moved.Physical.Ending.AdvanceRevision());
        // Force a carried proposal using an explicit diagnostic clock.
        // It must still settle the actual origin presence, not destination.
        var slow=time with {EffortUnitsPerTurn=1U};
        var carry=SuefRecomposedEconomicClose.Evaluate(session,new[]{step},slow,provider,rules.Settlement,rules.Cycle);
        var pending=Assert.Single(carry.Physical.Ending.EdgeTravels.Pending);
        Assert.Equal(origin,pending.Source);
        Assert.Equal(origin,carry.Physical.Ending.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.DoesNotContain(carry.ClosedWork,w=>w.Owner==worker.Owner&&w.Node==target);
        Assert.Equal(carry.Physical.Calendar.TotalProductionMicro,carry.Economic.Result.Market.SoldGoodsMicro);
        Assert.Same(genesis,session.Current);
        Console.WriteLine($"GA_FAULT_MARKET stationary_goods={stationary.Economic.Result.Market.SoldGoodsMicro} moved_goods={moved.Economic.Result.Market.SoldGoodsMicro} moved_sales={moved.Economic.Result.Accounting.Lines.Count} carry_goods={carry.Economic.Result.Market.SoldGoodsMicro} credits={moved.Economic.Result.Market.TreasuryCreditScaled}");
    }
}
