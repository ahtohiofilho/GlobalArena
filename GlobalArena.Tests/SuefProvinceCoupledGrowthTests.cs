using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceCoupledGrowthTests
{
    [Fact]
    public void EarnedProvincialCashPurchasesBirthsOnlyAfterClosingMarket()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var policy=rules.Cycle with {ExactCivilianMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096);
        Assert.True(first.State.PurchasedDemography.IsInitialized);
        Assert.Empty(first.GrowthReservations);
        Assert.All(first.State.PurchasedDemography.Accounts,a=>Assert.Equal(0UL,a.PurchasedWorkers));
        var owner=first.State.Treasury.Accounts.OrderByDescending(a=>a.CashScaled).First().Civilization;
        var unit=new BigInteger(rules.Growth.InitialMoneyMicro);
        var debit=unit*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var opening=first;
        for(int turn=0;turn<32&&opening.State.Treasury.Get(owner).CashScaled<3*debit;turn++)
            opening=opening.Advance();
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=3*debit);
        var before=opening.Hash;
        var oldCount=opening.State.Workers.Workers.Count;
        var oldNames=SuefPersonalNameAssignment.Workers(opening.State,world);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(
            growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,ulong.MaxValue)}));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));

        // Funding and births must compete for the same pre-sale cash.
        // Consume all whole money micro available to the selected owner
        // with a valid productive investment, then try to buy a worker.
        var worker=opening.State.Workers.Workers.First(w=>w.Owner==owner);
        var target=FoundationTerritorialProductionPolicy.Target(worker.TacticalTileId!.Value,worker.Occupation!.Value,worker.Commodity);
        ulong affordable=checked((ulong)(opening.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        // Leave just less than one purchase price; avoid enormous work
        // requirements by using the actual affordable amount in this fixture.
        ulong funding=checked(affordable-rules.Growth.InitialMoneyMicro+1UL);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(
            productiveFunding:new[]{new SuefProductiveFundingOrder(owner,target,funding)},
            growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)}));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));

        var baseline=opening.Advance();
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        var player=new SuefProvincePlayerSession(opening,owner);
        var priorView=player.Read();
        Assert.True(priorView.CanPurchaseWorker);
        Assert.Equal(unit,priorView.NextWorkerPriceMoneyMicro!.Value);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(opening.Hash,Array.Empty<SuefFounderStep>(),purchases:ulong.MaxValue));
        Assert.Same(priorView,player.Read());
        var purchased=player.Submit(opening.Hash,Array.Empty<SuefFounderStep>(),purchases:2UL);
        Assert.Equal(bought.Hash,purchased.OpeningHash);
        Assert.Equal(priorView.Snapshot.Workers.Count+2,purchased.Snapshot.Workers.Count);
        var split=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL),new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(bought.Hash,split.Hash);
        var reservation=Assert.Single(bought.GrowthReservations);
        Assert.Equal(0UL,reservation.PreviousPurchases);
        Assert.Equal(3*unit,reservation.MoneyMicro);
        Assert.Equal(2,reservation.Parents.Count);
        Assert.Equal(2UL,bought.State.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(oldCount+2,bought.State.Workers.Workers.Count);
        Assert.Equal(oldCount,bought.Consequences.Consumption.Nutrition!.Records.Count);
        Assert.Equal(baseline.Consequences.Consumption.Nutrition!.Records.ToArray(),
            bought.Consequences.Consumption.Nutrition.Records.ToArray());
        Assert.Equal(baseline.Finance.GrossScaled,bought.Finance.GrossScaled);
        Assert.Equal(baseline.Finance.FreightScaled,bought.Finance.FreightScaled);
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-3*debit,bought.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(3*debit,bought.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        foreach(var finance in bought.Consequences.Sustainability!.Finances)
            Assert.Equal(finance.NetBalanceScaled,bought.State.Treasury.Get(finance.Owner).CashScaled);
        var children=bought.State.Workers.Workers.Skip(oldCount).ToArray();
        var names=SuefPersonalNameAssignment.Workers(bought.State,world);
        Assert.All(oldNames,p=>Assert.Equal(p.Value,names[p.Key]));
        for(int i=0;i<children.Length;i++)
        {
            var child=children[i];var parent=reservation.Parents[i];
            Assert.Equal(owner,child.Owner);
            Assert.Equal(parent.Node,child.TacticalTileId!.Value);
            Assert.Equal(child.TacticalTileId,child.NatalNode);
            Assert.Equal(PhysicalWorkerActivity.Other,child.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,child.Occupation!.Value);
            Assert.Null(child.BirthWaitTurns);
            Assert.Equal(oldNames[parent.Worker].Matrix,names[child.Id].Matrix);
            var observation=bought.State.SuefExploration!.Observations.Single(o=>o.Worker==child.Id);
            var parentObservation=opening.State.SuefExploration!.Observations.Single(o=>o.Worker==parent.Worker);
            Assert.Equal(owner,observation.AcquisitionOwner);
            Assert.Equal(parentObservation.LinguisticOriginOwner,observation.LinguisticOriginOwner);
            Assert.Equal(parent.Node,observation.Position);
            var inherited=bought.State.HumanEfficiency!.Inherited.Single(row=>row.Worker==child.Id);
            Assert.Equal(parent.Worker,inherited.Origin);
            Assert.Equal(bought.State.HumanEfficiency.Records.Single(row=>row.Worker==parent.Worker).EfficiencyMicro,inherited.EfficiencyMicro);
        }
        var next=bought.Advance();
        Assert.Equal(next.Hash,bought.Advance().Hash);
        Assert.Empty(next.State.HumanEfficiency!.Inherited);
        foreach(var child in children)
            Assert.Contains(next.Consequences.Consumption.Nutrition!.Records,row=>row.Worker==child.Id);
        Assert.Equal(4*unit,rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit)!.Value);
        Assert.Null(rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit-1));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.Fork().Current));
        // Three actual residents after earned births. Conversion must
        // change the whole site, not just the selected worker.
        var converter=new SuefProvincePlayerSession(next,owner);
        var conversionBefore=converter.Read();
        var conversionMap=converter.Map(1L);
        var people=next.State.Workers.Workers.Where(w=>w.Owner==owner).ToArray();
        Assert.Equal(3,people.Length);
        var choice=converter.ConversionChoices(worker.Id).First();
        var orders=next.PrepareCollectiveConversion(owner,choice);
        Assert.Equal(3,orders.Length);
        Assert.All(people,p=>Assert.Contains(choice,converter.ConversionChoices(p.Id)));
        var foreignResident=next.State.Workers.Workers.First(w=>w.Owner!=owner);
        Assert.Empty(converter.ConversionChoices(foreignResident.Id));
        Assert.Throws<ArgumentException>(()=>converter.Submit(next.Hash,Array.Empty<SuefFounderStep>(),
            conversion:choice with {Node=foreignResident.TacticalTileId!.Value}));
        Assert.Throws<ArgumentException>(()=>next.Advance(occupationOrders:orders.Take(1).ToArray()));
        Assert.Throws<ArgumentException>(()=>converter.Submit(next.Hash,Array.Empty<SuefFounderStep>(),
            purchases:1UL,conversion:choice));
        Assert.Same(conversionBefore,converter.Read());
        Assert.Same(conversionMap,converter.Map(1L));
        var converted=next.Advance(occupationOrders:orders);
        Assert.Equal(converted.Hash,next.Advance(occupationOrders:orders.Reverse().ToArray()).Hash);
        var view=converter.Submit(next.Hash,Array.Empty<SuefFounderStep>(),conversion:choice);
        Assert.Equal(converted.Hash,view.OpeningHash);
        Assert.Equal(choice.Commodity,converted.Specialization.Read(choice.Node)!.Item);
        Assert.All(view.Snapshot.Workers,w=>Assert.Equal(choice.Commodity,w.Commodity));
        Assert.Equal(conversionBefore.Snapshot.Workers.Select(w=>w.DisplayName).ToArray(),
            view.Snapshot.Workers.Select(w=>w.DisplayName).ToArray());
        Assert.Equal(oldCount+2,converted.Consequences.Consumption.Nutrition!.Records.Count);
        Assert.Throws<InvalidOperationException>(()=>converter.Submit(next.Hash,Array.Empty<SuefFounderStep>(),conversion:choice));
        Assert.Same(view,converter.Read());
        Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
        var continued=converted.Advance();
        Assert.Equal(converted.State.Revision+1UL,continued.State.Revision);
        Assert.Equal(continued.Hash,converter.Submit(converted.Hash,Array.Empty<SuefFounderStep>()).OpeningHash);
        Assert.Equal(converted.Hash,new CanonicalWorldStateHasher().Compute(converted.State));
        Console.WriteLine($"GA_PROVINCE_PLAYER03_COLLECTIVE workers={orders.Length} item={choice.Commodity.Value} exact=true foreign_rejected=true partial_rejected=true");
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_PROVINCE_ECON07F4_GROWTH funded={reservation.MoneyMicro} births={children.Length} revision={bought.State.Revision} next={next.State.Revision} own_cash=true replay=true split_equivalent=true");
    }
}
