using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGrowthSpatialDynamicsTests
{
    [Fact]
    public void ComparePopulationTerritoryAndPaidAgriculturalCapital()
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
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,2UL)});
        var baseline=opening.Advance();
        var pair=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(baseline.Finance.GrossScaled,pair.Finance.GrossScaled);
        Assert.Equal(baseline.Finance.FreightScaled,pair.Finance.FreightScaled);
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-debit,pair.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(debit,pair.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(pair.Hash,opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)}).Hash);
        var second=Assert.Single(pair.State.Workers.Workers,w=>w.Owner==owner&&w.Id!=parent.Id);
        Assert.Equal(node,second.TacticalTileId!.Value);
        Assert.Equal(baseline.Finance.GrossScaled,bought.Finance.GrossScaled);
        Assert.Equal(baseline.Finance.FreightScaled,bought.Finance.FreightScaled);
        Assert.Equal(baseline.State.Treasury.Get(owner).CashScaled-3*debit,bought.State.Treasury.Get(owner).CashScaled);
        var children=bought.State.Workers.Workers.Where(w=>w.Owner==owner&&w.Id!=parent.Id).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,children.Length);
        Assert.All(children,c=>Assert.Equal(node,c.TacticalTileId!.Value));
        var migrant=children[0];
        var occupied=bought.State.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,node);
        // Fixed viable adjacent site chosen before observing the policy
        // outcomes. Actual movement still uses the authorized calendar.
        var destination=scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(node,t).HasValue)
            .Select(t=>(Tile:t,Travel:time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(node,t)!.Value)),
                Natural:provider.Primary.Crops.Values.Max(c=>provider.Primary.Quote(t,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)))
            .Where(t=>t.Travel<u&&t.Natural>0UL).OrderByDescending(t=>t.Natural).ThenBy(t=>t.Tile.FineStrategicCellId.Value).First();
        var away=destination.Tile;
        var homeTarget=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var awayTarget=new FoundationProductiveTarget(away,FoundationProductiveActivity.Agriculture);
        // At the very same earned-cash decision, reserve the first paid
        // tier instead of buying workers. The first two increments cost
        // 1+2, the same total as the two workers, if both are affordable.
        var firstQuote=provider.QuoteAgriculturalUpgrade(opening.State,owner,homeTarget)!;
        Assert.Equal(u,firstQuote.AdditionalMoneyMicro);
        Assert.Equal(4*u,ladder.Levels[2]);
        var capitalOrder=new SuefProductiveFundingOrder(owner,homeTarget,firstQuote.AdditionalMoneyMicro);
        var capitalStart=opening.Advance(productiveFunding:new[]{capitalOrder});
        Assert.Equal(capitalStart.Hash,opening.Advance(productiveFunding:new[]{capitalOrder}).Hash);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),capitalStart.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(BigInteger.Zero,capitalStart.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
        var initialReserved=capitalStart.State.ProductiveInfrastructure.Read(homeTarget);
        Assert.Equal(u,initialReserved.ActivatedCapitalMoneyMicro);
        Assert.Equal(u,initialReserved.PendingCapitalMoneyMicro);
        var move=new SuefFounderStep(owner,migrant.Id,node,away);
        ulong Stock(WorldState state,FoundationProductiveTarget target)=>
            SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(target));
        ulong Age(WorldState state,PhysicalTacticalTileId tile)=>state.SuefExploration!.Passive!.Clocks
            .FirstOrDefault(c=>c.Origin.Owner==owner&&c.Origin.Tile==tile)?.AgeMicro??0UL;
        Console.WriteLine($"GA_ECON_GROWTH05_SETUP seed={seed} owner={owner.Value} birth_close={bought.State.Revision} paid={3*unit} home={node.FineStrategicCellId.Value} away={away.FineStrategicCellId.Value} travel={destination.Travel} away_natural={destination.Natural} home_stock={Stock(bought.State,homeTarget)}");
        foreach(var scenario in new[]{(Label:"no_growth",Start:baseline),(Label:"concentrated",Start:bought),
            (Label:"expand",Start:bought),(Label:"capital_only",Start:capitalStart),(Label:"concentrated_capital",Start:bought),
            (Label:"pair",Start:pair),(Label:"pair_capital",Start:pair)})
        {
            var current=scenario.Start;
            bool invest=scenario.Label is "capital_only" or "concentrated_capital" or "pair_capital";
            var builder=scenario.Label=="pair_capital"?second.Id:parent.Id;
            BigInteger founderIntake=0,secondIntake=0;
            int constructionCloses=0,founderFoodDuringConstruction=0;
            BigInteger cumulativeGoods=0,cumulativeIntake=0,cumulativeBurden=0;
            for(int step=1;step<=16;step++)
            {
                var moves=scenario.Label=="expand"&&step==1?new[]{move}:Array.Empty<SuefFounderStep>();
                var cultivation=scenario.Label=="expand"&&step==2?new[]{migrant.Id}:Array.Empty<PhysicalWorkerId>();
                var funding=Array.Empty<SuefProductiveFundingOrder>();
                var construction=Array.Empty<FoundationProductiveWorkerAssignment>();
                var oldHome=current.State.ProductiveInfrastructure.Read(homeTarget);
                if(invest)
                {
                    var pending=current.State.ProductiveInfrastructure.Projects.Where(p=>p.Target==homeTarget&&!p.IsActivated).ToArray();
                    Assert.InRange(pending.Length,0,1);
                    if(pending.Length==1)
                        construction=new[]{new FoundationProductiveWorkerAssignment(builder,pending[0].Id)};
                    else if(oldHome.ActivatedCapitalMoneyMicro<ladder.Levels[2])
                    {
                        var quote=provider.QuoteAgriculturalUpgrade(current.State,owner,homeTarget)!;
                        if(current.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(quote.AdditionalMoneyMicro))
                            funding=new[]{new SuefProductiveFundingOrder(owner,homeTarget,quote.AdditionalMoneyMicro)};
                    }
                }
                var physical=SuefPhysicalCalendar.EvaluateRecomposed(current.Fork(),moves,time,
                    rules.Settlement.Demand,provider,current,productiveFunding:funding,productiveConstruction:construction,laborCultivation:cultivation);
                var next=current.Advance(moves,productiveFunding:funding,productiveConstruction:construction,laborCultivation:cultivation);
                Assert.Equal(current.State.Revision+1UL,next.State.Revision);
                if(step is 1 or 2 or 3 or 8 or 16||funding.Length>0||construction.Length>0)
                    Assert.Equal(next.Hash,current.Advance(moves,productiveFunding:funding,productiveConstruction:construction,laborCultivation:cultivation).Hash);
                var newHome=next.State.ProductiveInfrastructure.Read(homeTarget);
                var paidNow=funding.Aggregate(0UL,(sum,o)=>checked(sum+o.MoneyMicro));
                var cumulativePaid=next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled;
                Assert.Equal(current.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled+
                    GlobalArenaMoneyScale.FromMoneyMicro(paidNow),cumulativePaid);
                Assert.True(cumulativePaid>=BigInteger.Zero&&cumulativePaid<=GlobalArenaMoneyScale.FromMoneyMicro(invest?3*u:0UL));
                Assert.Equal(oldHome.ActivatedCapitalMoneyMicro,physical.Beginning.ProductiveInfrastructure.Read(homeTarget).ActivatedCapitalMoneyMicro);
                if(funding.Length>0)
                {
                    var project=Assert.Single(next.State.ProductiveInfrastructure.Projects,p=>p.Target==homeTarget&&!p.IsActivated);
                    Assert.Equal(paidNow,project.FundedMoneyMicro);
                    Assert.Equal(0UL,project.LaborCapitalMoneyMicro);
                    Assert.Equal(0UL,project.CompletedWorkMicro);
                    Assert.Equal(oldHome.ActivatedCapitalMoneyMicro,newHome.ActivatedCapitalMoneyMicro);
                    Assert.Equal(paidNow,newHome.PendingCapitalMoneyMicro);
                    Assert.Null(provider.QuoteAgriculturalUpgrade(next.State,owner,homeTarget));
                    Assert.Equal(Stock(current.State,homeTarget),Stock(physical.Beginning,homeTarget));
                }
                else if(construction.Length>0)
                {
                    var prior=Assert.Single(current.State.ProductiveInfrastructure.Projects,p=>p.Target==homeTarget&&!p.IsActivated);
                    var built=Assert.Single(next.State.ProductiveInfrastructure.Projects,p=>p.Id==prior.Id);
                    var worked=physical.Timeline.Where(t=>t.ProductiveProjectId==prior.Id)
                        .Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro));
                    Assert.True(worked>0);
                    // Native full-residual construction, no voluntary cap.
                    Assert.Equal(Math.Min(prior.RemainingWorkMicro,u),worked);
                    Assert.All(physical.Timeline.Where(t=>t.ProductiveProjectId==prior.Id),t=>Assert.Equal(builder,t.Worker));
                    Assert.Equal(built.CompletedWorkMicro-prior.CompletedWorkMicro,worked);
                    Assert.Equal(oldHome.ActivatedCapitalMoneyMicro+(built.IsActivated?prior.FundedMoneyMicro:0UL),newHome.ActivatedCapitalMoneyMicro);
                    Assert.Equal(built.IsActivated?0UL:prior.FundedMoneyMicro,newHome.PendingCapitalMoneyMicro);
                }
                else Assert.Equal(oldHome.ActivatedCapitalMoneyMicro,newHome.ActivatedCapitalMoneyMicro);
                Assert.True(Stock(next.State,homeTarget)<=newHome.ActivatedCapitalMoneyMicro);
                Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
                Assert.Equal(next.Finance.GrossScaled,next.Finance.FreightScaled+
                    next.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
                Assert.Equal(current.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled,
                    next.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
                var people=current.State.Workers.Workers.ToDictionary(w=>w.Id);
                // Calendar.Production already includes both ordinary output
                // and residual natural collection. Separate the witnessed
                // collection rows exactly; do not apply the ordinary N/K
                // law to them or count collection twice in total supply.
                var allProduction=physical.Calendar.Production.Where(r=>r.Owner==owner).ToArray();
                var collection=physical.NaturalCollection.Where(r=>r.Owner==owner).ToArray();
                var collectors=collection.Select(r=>(r.Worker,r.Node)).ToHashSet();
                foreach(var row in collection)
                {
                    var supplied=Assert.Single(allProduction,r=>r.Worker==row.Worker&&r.Node==row.Node);
                    Assert.Equal(row.Commodity,supplied.Commodity);
                    Assert.Equal(row.CollectedMicro,supplied.ProducedMicro);
                    Assert.DoesNotContain(physical.Timeline,t=>t.Node==row.Node&&t.Activity==PhysicalWorkerActivity.Producing);
                    var expected=(BigInteger)row.NaturalWholeTurnOutputMicro*row.DurationMicro*row.EfficiencyMicro/(2*(BigInteger)u*u);
                    Assert.Equal(expected,new BigInteger(row.CollectedMicro));
                }
                var production=allProduction.Where(r=>!collectors.Contains((r.Worker,r.Node))).ToArray();
                Assert.All(production,r=>Assert.Contains(physical.Timeline,t=>t.Worker==r.Worker&&t.Node==r.Node&&t.Activity==PhysicalWorkerActivity.Producing));
                foreach(var group in production.GroupBy(r=>r.Node))
                {
                    var item=group.First().Commodity;
                    Assert.All(group,r=>Assert.Equal(item,r.Commodity));
                    var slices=physical.Timeline.Where(t=>t.Node==group.Key&&t.Activity==PhysicalWorkerActivity.Producing).ToArray();
                    Assert.All(slices,t=>Assert.Equal(owner,people[t.Worker].Owner));
                    BigInteger n=slices.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.DurationMicro);
                    BigInteger work=slices.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.DurationMicro*
                        current.State.HumanEfficiency!.ReadProductionEfficiency(people[t.Worker],current.State.Treasury.LastSettledEconomicCycleOrdinal));
                    var input=provider.Primary.TileProductivityInputs(current.State,owner,group.Key,PhysicalWorkerOccupation.Agriculture,item);
                    // Independent exact square inequality on actual N,
                    // opening surviving stock and H-weighted work.
                    BigInteger r=input.Reference,a=r+input.Surviving,g=input.Natural,scale=u;
                    BigInteger numerator=g*g*2*n*scale*a*work*work;
                    BigInteger denominator=(a*scale*scale+r*n*n)*scale*scale*scale*scale;
                    BigInteger q=group.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.ProducedMicro);
                    Assert.True(q*q*denominator<=numerator&&(q+1)*(q+1)*denominator>numerator);
                    Console.WriteLine($"GA_ECON_GROWTH05_TILE case={scenario.Label} turn={next.State.Revision} tile={group.Key.FineStrategicCellId.Value} item={item.Value} effort={n} work={work} natural={input.Natural} stock={input.Surviving} reference={input.Reference} output={q}");
                }
                var nutrition=next.Consequences.Consumption.Nutrition!;
                var ownerIds=people.Values.Where(w=>w.Owner==owner).Select(w=>w.Id).ToHashSet();
                var h=nutrition.Records.Where(r=>ownerIds.Contains(r.Worker)).Select(r=>r.EfficiencyMicro).ToArray();
                ulong goods=production.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
                ulong collected=collection.Aggregate(0UL,(sum,r)=>checked(sum+r.CollectedMicro));
                Assert.Equal(allProduction.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),checked(goods+collected));
                ulong intake=nutrition.Intake.Where(r=>ownerIds.Contains(r.Worker)&&r.Commodity.Value is >=3U and <=8U)
                    .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
                ulong Food(PhysicalWorkerId worker)=>nutrition.Intake.Where(r=>r.Worker==worker&&r.Commodity.Value is >=3U and <=8U)
                    .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
                founderIntake+=Food(parent.Id);
                if(scenario.Label is "pair" or "pair_capital")secondIntake+=Food(second.Id);
                if(construction.Length>0)
                {
                    constructionCloses++;
                    if(scenario.Label=="pair_capital")
                    {
                        Assert.DoesNotContain(physical.Timeline,t=>t.Worker==parent.Id&&t.ProductiveProjectId.HasValue);
                        if(physical.Timeline.Any(t=>t.Worker==parent.Id&&t.Activity==PhysicalWorkerActivity.Producing))
                            founderFoodDuringConstruction++;
                        Console.WriteLine($"GA_ECON_GROWTH05_PAIR_WORK turn={next.State.Revision} founder_food={Food(parent.Id)} builder_food={Food(second.Id)} founder_h={nutrition.Records.Single(r=>r.Worker==parent.Id).EfficiencyMicro} builder_h={nutrition.Records.Single(r=>r.Worker==second.Id).EfficiencyMicro} founder_output={allProduction.Where(r=>r.Worker==parent.Id).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro))}");
                    }
                }
                var burden=next.Consequences.Sustainability!.Finances.Single(r=>r.Owner==owner).BurdenScaled;
                cumulativeGoods+=goods+collected;cumulativeIntake+=intake;cumulativeBurden+=burden;
                Assert.Equal(Age(current.State,node)+u,Age(next.State,node));
                if(scenario.Label=="expand")
                {
                    Assert.Equal(away,next.State.Workers.Workers.Single(w=>w.Id==migrant.Id).TacticalTileId!.Value);
                    Assert.Equal((ulong)step*u-destination.Travel,Age(next.State,away));
                    if(step==1)
                    {
                        Assert.Null(next.Specialization.Read(away));Assert.Equal(0UL,Stock(next.State,awayTarget));
                        Assert.DoesNotContain(production,r=>r.Node==away);
                        var gathering=Assert.Single(collection,r=>r.Worker==migrant.Id&&r.Node==away);
                        Assert.Equal(u-destination.Travel,(ulong)gathering.DurationMicro);
                    }
                    if(step==2)
                    {
                        var built=Assert.Single(next.State.ProductiveInfrastructure.Projects,p=>p.Target==awayTarget);
                        Assert.True(built.IsActivated);Assert.Equal(u,built.LaborCapitalMoneyMicro);
                        Assert.Equal(0UL,built.FundedMoneyMicro);
                        Assert.DoesNotContain(production,r=>r.Node==away);
                        var gathering=Assert.Single(collection,r=>r.Worker==migrant.Id&&r.Node==away);
                        Assert.Equal(u/2,(ulong)gathering.DurationMicro);
                    }
                    Assert.Equal(3*debit,next.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
                    Assert.Equal(BigInteger.Zero,next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
                }
                else Assert.Equal(0UL,Age(next.State,away));
                Console.WriteLine($"GA_ECON_GROWTH05_CLOSE case={scenario.Label} turn={next.State.Revision} workers={ownerIds.Count} goods={goods} collected={collected} intake={intake} h_sum={h.Aggregate(BigInteger.Zero,(sum,v)=>sum+v)} h_zero={h.Count(v=>v.IsZero)} home_stock={Stock(next.State,homeTarget)} away_stock={Stock(next.State,awayTarget)} home_age={Age(next.State,node)} away_age={Age(next.State,away)} cash={next.State.Treasury.Get(owner).CashScaled} burden={burden} capital_nominal={newHome.ActivatedCapitalMoneyMicro} capital_pending={newHome.PendingCapitalMoneyMicro} investment={cumulativePaid} funding_now={paidNow} construction_orders={construction.Length}");
                if(step==8)Console.WriteLine($"GA_ECON_GROWTH05_MIDPOINT case={scenario.Label} turn={next.State.Revision} goods={cumulativeGoods} intake={cumulativeIntake} cash={next.State.Treasury.Get(owner).CashScaled} investment={cumulativePaid}");
                current=next;
            }
            var finalHome=current.State.ProductiveInfrastructure.Read(homeTarget);
            // Previously witnessed strategies still must commission. The
            // new pair may fail affordability/survival: report, do not rescue.
            if(invest&&scenario.Label!="pair_capital")Assert.True(finalHome.ActivatedCapitalMoneyMicro>=ladder.Levels[1]);
            if(scenario.Label is "pair" or "pair_capital")
            {
                Assert.Equal(2,current.State.Workers.Workers.Count(w=>w.Owner==owner));
                Assert.Equal(debit,current.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
            }
            Console.WriteLine($"GA_ECON_GROWTH05_SUMMARY case={scenario.Label} turn={current.State.Revision} goods={cumulativeGoods} intake={cumulativeIntake} burden={cumulativeBurden} cash={current.State.Treasury.Get(owner).CashScaled} capital_nominal={finalHome.ActivatedCapitalMoneyMicro} capital_surviving={Stock(current.State,homeTarget)} capital_pending={finalHome.PendingCapitalMoneyMicro} investment={current.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled} demographics={current.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled} founder_food={founderIntake} second_food={secondIntake} construction_closes={constructionCloses} founder_producing_during_construction={founderFoodDuringConstruction} replay=true");
        }
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Same(genesis,source.Current);Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(genesis));
    }
}
