using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLaborGenesisGrowthTests
{
    [Fact]
    public void EarnedCashPurchasesWorkersWithoutDuplicatingLocalExplorationTime()
    {
        const ulong seed=104729UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var initial=new CanonicalWorldStateHasher().Compute(genesis);
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        Assert.True(first.State.PurchasedDemography.IsInitialized);
        Assert.Empty(first.GrowthReservations);
        Assert.All(first.State.PurchasedDemography.Accounts,row=>Assert.Equal(0UL,row.PurchasedWorkers));
        var unit=new BigInteger(rules.Growth.InitialMoneyMicro);
        var debit=unit*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var opening=first;
        // Use an actual affordable two-worker batch, no grants or altered
        // growth price. Select the first eligible close, then stable owner.
        for(int t=0;t<40&&!opening.State.Treasury.Accounts.Any(a=>a.CashScaled>=3*debit);t++)
            opening=opening.Advance();
        var owner=opening.State.Treasury.Accounts.Where(a=>a.CashScaled>=3*debit)
            .OrderBy(a=>a.Civilization.Value).First().Civilization;
        var parent=opening.State.Workers.Workers.Single(w=>w.Owner==owner);
        var node=parent.TacticalTileId!.Value;
        var before=opening.Hash;
        var names=SuefPersonalNameAssignment.Workers(opening.State,world);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,ulong.MaxValue)}));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        var baseline=opening.Advance();
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        var split=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL),new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(bought.Hash,split.Hash);
        Assert.Equal(bought.Hash,new CanonicalWorldStateHasher().Compute(bought.State));
        Assert.Equal(baseline.Finance.GrossScaled,bought.Finance.GrossScaled);
        Assert.Equal(baseline.Finance.FreightScaled,bought.Finance.FreightScaled);
        Assert.Equal(baseline.Finance.Treasuries.ToArray(),bought.Finance.Treasuries.ToArray());
        Assert.Equal(baseline.Consequences.Consumption.Nutrition!.Records.ToArray(),bought.Consequences.Consumption.Nutrition!.Records.ToArray());
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-3*debit,bought.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(3*debit,bought.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(2UL,bought.State.PurchasedDemography.Get(owner).PurchasedWorkers);
        var reservation=Assert.Single(bought.GrowthReservations);
        Assert.Equal(3*unit,reservation.MoneyMicro);Assert.Equal(2,reservation.Parents.Count);
        Assert.All(reservation.Parents,p=>{Assert.Equal(parent.Id,p.Worker);Assert.Equal(node,p.Node);});
        var children=bought.State.Workers.Workers.Skip(genesis.Workers.Workers.Count).ToArray();
        Assert.Equal(2,children.Length);
        Assert.Equal(genesis.Workers.Workers.Count,bought.Consequences.Consumption.Nutrition.Records.Count);
        var afterNames=SuefPersonalNameAssignment.Workers(bought.State,world);
        Assert.All(names,p=>Assert.Equal(p.Value,afterNames[p.Key]));
        foreach(var child in children)
        {
            Assert.Equal(owner,child.Owner);Assert.Equal(node,child.TacticalTileId!.Value);
            Assert.Equal(PhysicalWorkerActivity.Other,child.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,child.Occupation!.Value);
            Assert.Equal(names[parent.Id].Matrix,afterNames[child.Id].Matrix);
            var inherited=bought.State.HumanEfficiency!.Inherited.Single(r=>r.Worker==child.Id);
            Assert.Equal(parent.Id,inherited.Origin);
            Assert.Equal(bought.State.HumanEfficiency.Records.Single(r=>r.Worker==parent.Id).EfficiencyMicro,inherited.EfficiencyMicro);
            Assert.Single(bought.State.SuefExploration!.Observations.Single(r=>r.Worker==child.Id).VisitedTiles);
        }
        ulong Age(WorldState state)=>state.SuefExploration!.Passive!.Clocks.Single(c=>c.Origin.Owner==owner&&c.Origin.Tile==node).AgeMicro;
        Assert.Equal(Age(opening.State)+u,Age(bought.State));
        Assert.Equal(Age(baseline.State),Age(bought.State));
        Assert.Equal(baseline.State.SuefExploration!.KnownByOwner(owner).ToArray(),bought.Fork().Knowledge(owner).KnownTiles.ToArray());
        var nextPhysical=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,bought);
        foreach(var child in children)
        {
            Assert.Equal(u,nextPhysical.Timeline.Where(r=>r.Worker==child.Id).Aggregate(0UL,(sum,r)=>checked(sum+r.DurationMicro)));
            Assert.Contains(nextPhysical.Calendar.Presence.WorkerDemandContributions!,r=>r.Worker==child.Id);
        }
        var next=bought.Advance();
        Assert.Equal(next.Hash,bought.Advance().Hash);
        Assert.Equal(Age(bought.State)+u,Age(next.State));
        Assert.Empty(next.State.HumanEfficiency!.Inherited);
        Assert.All(children,c=>Assert.Contains(next.State.HumanEfficiency.Records,r=>r.Worker==c.Id));
        Assert.Equal(4*unit,rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit)!.Value);
        Assert.Null(rules.Growth.QuoteBatchWithinBudget(next.State.PurchasedDemography.Get(owner),1UL,4*unit-1));
        Assert.Equal(next.Finance.GrossScaled,next.Finance.FreightScaled+
            next.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Same(genesis,source.Current);Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(genesis));
        var output=nextPhysical.Calendar.Production.Where(r=>r.Owner==owner).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
        Console.WriteLine($"GA_ECON_GROWTH01 seed={seed} owner={owner.Value} reserve_close={bought.State.Revision} next_close={next.State.Revision} initial_price={unit} paid={reservation.MoneyMicro} children={children.Length} next_price={4*unit} local_age_before={Age(opening.State)} local_age_after={Age(bought.State)} local_age_next={Age(next.State)} next_output={output} replay=true");
    }
}
