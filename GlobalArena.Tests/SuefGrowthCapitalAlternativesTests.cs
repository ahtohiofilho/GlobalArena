using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGrowthCapitalAlternativesTests
{
    [Fact]
    public void CompareEqualCashBudgetsForCapitalAndDemographicInvestment()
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
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        ulong Stock(WorldState state)=>SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(target));
        var baseline=opening.Advance();
        var grown=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        Assert.Equal(3*debit,grown.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(u,provider.QuoteAgriculturalUpgrade(opening.State,owner,target)!.AdditionalMoneyMicro);
        var firstOrder=new SuefProductiveFundingOrder(owner,target,u);
        var pending=opening.Advance(productiveFunding:new[]{firstOrder});
        Assert.Equal(pending.Hash,opening.Advance(productiveFunding:new[]{firstOrder}).Hash);
        var firstProject=Assert.Single(pending.State.ProductiveInfrastructure.Projects,p=>p.Target==target&&!p.IsActivated);
        Assert.Equal(u,firstProject.RequiredWorkMicro);
        Assert.Equal(Stock(baseline.State),Stock(pending.State));
        Assert.Equal(baseline.Finance.GrossScaled,pending.Finance.GrossScaled);
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-debit,pending.State.Treasury.Get(owner).CashScaled);
        var oneAssignment=new FoundationProductiveWorkerAssignment(parent.Id,firstProject.Id);
        var mixed=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)},
            productiveFunding:new[]{firstOrder});
        Assert.Equal(debit,mixed.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(debit,mixed.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var mixedChild=Assert.Single(mixed.State.Workers.Workers,w=>w.Owner==owner&&w.Id!=parent.Id);
        var mixedProject=Assert.Single(mixed.State.ProductiveInfrastructure.Projects,p=>p.Target==target&&!p.IsActivated);
        var mixedAssignment=new FoundationProductiveWorkerAssignment(mixedChild.Id,mixedProject.Id);
        foreach(var scenario in new[]{(Label:"control",Start:baseline),(Label:"two_births",Start:grown),
            (Label:"capital",Start:pending),(Label:"mixed",Start:mixed)})
        {
            var current=scenario.Start;
            BigInteger cumulativeFood=0,cumulativeIntake=0,cumulativeBurden=0;
            int completedUpgrades=0;
            ulong? secondId=null;
            for(int step=1;step<=12;step++)
            {
                var funding=Array.Empty<SuefProductiveFundingOrder>();
                var assignments=Array.Empty<FoundationProductiveWorkerAssignment>();
                if(scenario.Label=="capital"&&step==1)assignments=new[]{oneAssignment};
                if(scenario.Label=="mixed"&&step==1)assignments=new[]{mixedAssignment};
                // Second increment requires two earned money units and
                // two full worker-turns. Censor if never affordable.
                if(scenario.Label=="capital"&&step>=2&&completedUpgrades==1&&secondId is null&&
                    current.State.Treasury.Get(owner).CashScaled>=2*debit)
                {
                    Assert.Equal(2*u,provider.QuoteAgriculturalUpgrade(current.State,owner,target)!.AdditionalMoneyMicro);
                    funding=new[]{new SuefProductiveFundingOrder(owner,target,2*u)};
                }
                else if(scenario.Label=="capital"&&secondId is { } projectId&&completedUpgrades==1)
                    assignments=new[]{new FoundationProductiveWorkerAssignment(parent.Id,projectId)};
                var physical=SuefPhysicalCalendar.EvaluateRecomposed(current.Fork(),Array.Empty<SuefFounderStep>(),time,
                    rules.Settlement.Demand,provider,current,funding,assignments);
                var next=current.Advance(productiveFunding:funding,productiveConstruction:assignments);
                Assert.Equal(current.State.Revision+1UL,next.State.Revision);
                if(step==1||step==12||funding.Length>0||assignments.Length>0)
                    Assert.Equal(next.Hash,current.Advance(productiveFunding:funding,productiveConstruction:assignments).Hash);
                Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
                Assert.Equal(next.Finance.GrossScaled,next.Finance.FreightScaled+
                    next.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
                var asset=next.State.ProductiveInfrastructure.Read(target);
                if(funding.Length>0)
                {
                    var second=Assert.Single(next.State.ProductiveInfrastructure.Projects,p=>p.Target==target&&!p.IsActivated);
                    Assert.Equal(2*u,second.RequiredWorkMicro);Assert.Equal(0UL,second.CompletedWorkMicro);
                    secondId=second.Id;
                }
                foreach(var assignment in assignments)
                {
                    var project=next.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==assignment.ProjectId);
                    var slice=Assert.Single(physical.Timeline,t=>t.Worker==assignment.Worker&&t.ProductiveProjectId==project.Id);
                    Assert.Equal(u,(ulong)slice.DurationMicro);
                    Assert.DoesNotContain(physical.Timeline,t=>t.Worker==assignment.Worker&&t.Activity==PhysicalWorkerActivity.Producing);
                    Assert.DoesNotContain(physical.NaturalCollection,r=>r.Worker==assignment.Worker);
                    if(project.IsActivated)completedUpgrades++;
                }
                Assert.Equal((ulong)(completedUpgrades==0?1:completedUpgrades==1?2:4)*u,asset.ActivatedCapitalMoneyMicro);
                var openingStock=Stock(current.State);
                var people=current.State.Workers.Workers.Where(w=>w.Owner==owner).ToDictionary(w=>w.Id);
                var rows=physical.Calendar.Production.Where(r=>r.Owner==owner).ToArray();
                Assert.All(rows,r=>Assert.Equal(node,r.Node));
                // A fully degraded farm may fall back to natural collection.
                // Keep that outcome visible and do not double count it.
                var collection=physical.NaturalCollection.Where(r=>r.Owner==owner).ToArray();
                var collectors=collection.Select(r=>(r.Worker,r.Node)).ToHashSet();
                var ordinary=rows.Where(r=>!collectors.Contains((r.Worker,r.Node))).ToArray();
                foreach(var row in collection)
                {
                    Assert.Equal(row.CollectedMicro,Assert.Single(rows,r=>r.Worker==row.Worker&&r.Node==row.Node).ProducedMicro);
                    Assert.Equal((BigInteger)row.NaturalWholeTurnOutputMicro*row.DurationMicro*row.EfficiencyMicro/(2*(BigInteger)u*u),
                        new BigInteger(row.CollectedMicro));
                }
                var slices=physical.Timeline.Where(t=>people.ContainsKey(t.Worker)&&t.Activity==PhysicalWorkerActivity.Producing).ToArray();
                BigInteger n=slices.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.DurationMicro);
                BigInteger work=slices.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.DurationMicro*
                    current.State.HumanEfficiency!.ReadProductionEfficiency(people[t.Worker],current.State.Treasury.LastSettledEconomicCycleOrdinal));
                BigInteger q=ordinary.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro);
                if(ordinary.Length!=0)
                {
                    var item=ordinary[0].Commodity;
                    Assert.All(ordinary,r=>Assert.Equal(item,r.Commodity));
                    var input=provider.Primary.TileProductivityInputs(current.State,owner,node,PhysicalWorkerOccupation.Agriculture,item);
                    Assert.Equal(openingStock,input.Surviving);
                    BigInteger r=input.Reference,a=r+input.Surviving,g=input.Natural,scale=u;
                    BigInteger numerator=g*g*2*n*scale*a*work*work;
                    BigInteger denominator=(a*scale*scale+r*n*n)*scale*scale*scale*scale;
                    Assert.True(q*q*denominator<=numerator&&(q+1)*(q+1)*denominator>numerator);
                }
                else Assert.Equal(BigInteger.Zero,n);
                var diet=next.Consequences.Consumption.Nutrition!;
                var h=diet.Records.Where(r=>people.ContainsKey(r.Worker)).Select(r=>r.EfficiencyMicro).ToArray();
                ulong intake=diet.Intake.Where(r=>people.ContainsKey(r.Worker)&&r.Commodity.Value is >=3U and <=8U)
                    .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
                var account=next.State.Treasury.Get(owner);
                var burden=next.Consequences.Sustainability!.Finances.Single(r=>r.Owner==owner).BurdenScaled;
                BigInteger collected=collection.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.CollectedMicro);
                Assert.Equal(rows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro),q+collected);
                cumulativeFood+=q+collected;cumulativeIntake+=intake;cumulativeBurden+=burden;
                Assert.Equal(current.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled,account.TotalDemographicPurchaseDebitsScaled);
                Assert.True(account.TotalInfrastructureInvestmentScaled+account.TotalDemographicPurchaseDebitsScaled<=3*debit);
                var tracking=next.State.SuefCapitalTracking!.Read(new SuefCapitalAssetKey(owner,target,null,null),asset.ActivatedCapitalMoneyMicro);
                Assert.Equal(asset.ActivatedCapitalMoneyMicro,tracking.SurvivingMoneyMicro+tracking.CumulativeLossMoneyMicro);
                Console.WriteLine($"GA_ECON_GROWTH03_CLOSE case={scenario.Label} turn={next.State.Revision} workers={people.Count} work={work} effort={n} output={q} collected={collected} intake={intake} h_sum={h.Aggregate(BigInteger.Zero,(sum,v)=>sum+v)} h_zero={h.Count(v=>v.IsZero)} nominal={asset.ActivatedCapitalMoneyMicro} stock={Stock(next.State)} loss={tracking.CumulativeLossMoneyMicro} pending={asset.PendingCapitalMoneyMicro} cash={account.CashScaled} capital_debit={account.TotalInfrastructureInvestmentScaled} population_debit={account.TotalDemographicPurchaseDebitsScaled} burden={burden}");
                current=next;
            }
            var final=current.State.Treasury.Get(owner);
            Console.WriteLine($"GA_ECON_GROWTH03_SUMMARY case={scenario.Label} turn={current.State.Revision} goods={cumulativeFood} intake={cumulativeIntake} burden={cumulativeBurden} cash={final.CashScaled} capital_debit={final.TotalInfrastructureInvestmentScaled} population_debit={final.TotalDemographicPurchaseDebitsScaled} upgrades={completedUpgrades} replay=true");
        }
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Same(genesis,source.Current);Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(genesis));
    }
}
