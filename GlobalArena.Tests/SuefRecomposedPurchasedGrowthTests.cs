using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedPurchasedGrowthTests
{
    [Fact]
    public void ActualPurchasedBirthsUseEarnedCashAndJoinOnlyTheNextMarket()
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
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        Assert.True(first.State.PurchasedDemography.IsInitialized);
        Assert.Empty(first.GrowthReservations);
        Assert.All(first.State.PurchasedDemography.Accounts,row=>Assert.Equal(0UL,row.PurchasedWorkers));
        var owner=first.State.Treasury.Accounts.OrderByDescending(a=>a.CashScaled).First().Civilization;
        var unit=new BigInteger(rules.Growth.InitialMoneyMicro);
        var debit=unit*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var opening=first;
        // Use only real economic receipts; do not inject a cash fixture
        // or lower the configured gameplay price to force a purchase.
        for(int turn=0;turn<32&&opening.State.Treasury.Get(owner).CashScaled<3*debit;turn++)
            opening=opening.Advance(empty);
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=3*debit);
        var originalCount=opening.State.Workers.Workers.Count;
        var before=opening.Hash;
        var openingNames=SuefPersonalNameAssignment.Workers(opening.State,world);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(empty,
            growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,ulong.MaxValue)}));
        Assert.Equal(before,opening.Hash);
        var baseline=opening.Advance(empty);
        var bought=opening.Advance(empty,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        var split=opening.Advance(empty,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL),
            new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(bought.Hash,split.Hash);
        var boughtNames=SuefPersonalNameAssignment.Workers(bought.State,world);
        var splitNames=SuefPersonalNameAssignment.Workers(split.State,world);
        Assert.Equal(bought.State.Workers.Workers.Count,boughtNames.Count);
        Assert.All(openingNames,p=>Assert.Equal(p.Value,boughtNames[p.Key]));
        Assert.All(boughtNames,p=>Assert.Equal(p.Value,splitNames[p.Key]));
        var reservation=Assert.Single(bought.GrowthReservations);
        Assert.Equal(0UL,reservation.PreviousPurchases);
        Assert.Equal(3*unit,reservation.MoneyMicro);
        Assert.Equal(2,reservation.Parents.Count);
        // The final adoption boundary must reconstruct the origin from
        // the verified purchase reservation, not trust the newborn record.
        Assert.Throws<ArgumentException>(()=>bought.Close.Physical.ForkPublished(bought.State));
        var verifiedFork=bought.Close.Physical.ForkPublished(bought.State,
            verifiedGrowth:bought.GrowthReservations);
        Assert.True(verifiedFork.Current.SuefExploration!.SameWorkerKnowledge(bought.State.SuefExploration!));
        var missingParent=reservation with
        {
            Parents=Array.AsReadOnly(reservation.Parents.Select(p=>p with
            {Worker=new PhysicalWorkerId(ulong.MaxValue)}).ToArray())
        };
        Assert.Throws<InvalidOperationException>(()=>bought.Close.Physical.ForkPublished(bought.State,
            verifiedGrowth:new[]{missingParent}));
        Assert.Equal(2UL,bought.State.PurchasedDemography.Get(owner).PurchasedWorkers);
        Assert.Equal(originalCount+2,bought.State.Workers.Workers.Count);
        Assert.Equal(originalCount,bought.Close.Physical.Ending.Workers.Workers.Count);
        Assert.Equal(baseline.Close.Physical.Timeline.ToArray(),bought.Close.Physical.Timeline.ToArray());
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-3*debit,
            bought.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(3*debit,bought.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(bought.State.Treasury.Get(owner).CashScaled,
            bought.Sustainability!.Finances.Single(row=>row.Owner==owner).NetBalanceScaled);
        var children=bought.State.Workers.Workers.Skip(originalCount).ToArray();
        for(int i=0;i<children.Length;i++)
        {
            var child=children[i];var parent=reservation.Parents[i];
            Assert.Equal(owner,child.Owner);
            Assert.Equal(openingNames[parent.Worker].Matrix,boughtNames[child.Id].Matrix);
            Assert.Equal(parent.Node,child.TacticalTileId!.Value);
            Assert.Equal(child.TacticalTileId,child.NatalNode);
            Assert.Equal(PhysicalWorkerActivity.Other,child.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,child.Occupation!.Value);
            Assert.Null(child.BirthWaitTurns);
            var observation=bought.State.SuefExploration!.Observations.Single(row=>row.Worker==child.Id);
            var parentObservation=opening.State.SuefExploration!.Observations.Single(row=>row.Worker==parent.Worker);
            Assert.Equal(owner,observation.AcquisitionOwner);
            Assert.Equal(parentObservation.LinguisticOriginOwner,observation.LinguisticOriginOwner);
            Assert.Equal(0,observation.StepCount);
            Assert.Equal(parent.Node,observation.Position);
            var inherited=bought.State.HumanEfficiency!.Inherited.Single(row=>row.Worker==child.Id);
            Assert.Equal(parent.Worker,inherited.Origin);
            Assert.Equal(bought.State.HumanEfficiency.Records.Single(row=>row.Worker==parent.Worker).EfficiencyMicro,
                inherited.EfficiencyMicro);
        }
        var next=bought.Advance(empty);
        Assert.Equal(next.Hash,bought.Advance(empty).Hash);
        var nextNames=SuefPersonalNameAssignment.Workers(next.State,world);
        Assert.All(boughtNames,p=>Assert.Equal(p.Value,nextNames[p.Key]));
        Assert.Empty(next.State.HumanEfficiency!.Inherited);
        foreach(var child in children)
        {
            Assert.Contains(next.Close.Physical.Timeline,row=>row.Worker==child.Id);
            Assert.Contains(next.State.HumanEfficiency.Records,row=>row.Worker==child.Id);
        }
        Assert.Equal(4*unit,rules.Growth.QuoteBatchWithinBudget(
            next.State.PurchasedDemography.Get(owner),1UL,4*unit)!.Value);
        Assert.Null(rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit-1));
        Assert.Equal(before,opening.Hash);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_GROWTH funded={reservation.MoneyMicro} births={children.Length} revision={bought.State.Revision} next={next.State.Revision}");
    }
}
