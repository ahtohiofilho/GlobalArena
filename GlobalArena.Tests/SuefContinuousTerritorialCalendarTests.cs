using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefContinuousTerritorialCalendarTests
{
    [Fact]
    public void OptInProvinceClosesActualFarmAndWoodOnSameTileWithEarnedCapital()
    {
        const ulong seed=104729UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true);
        Assert.True(provider.TerritorialReferenceArea>0);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        // Same prepared planet and genesis, independent explicit policy.
        // Do not alter the historical D1 economic regression below.
        var inertia=new FoundationHumanConditionResponse.Inertia(1,10);
        var gradualProvider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true,humanConditionInertia:inertia);
        var genesisState=source.Current;
        var gradual=SuefProvinceStationaryPublication.Publish(source.Fork(),time,gradualProvider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:source.Current.Workers.Workers.Select(w=>w.Id).ToArray());
        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:source.Current.Workers.Workers.Select(w=>w.Id).ToArray());
        Assert.True(first.Specialization.MultipleTargets);
        var orders=first.State.Workers.Workers.Select(w=>{
            var tile=w.TacticalTileId!.Value;
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
        }).ToArray();
        var opening=first.Advance(occupationOrders:orders);
        Assert.Equal(opening.Hash,first.Advance(occupationOrders:orders.Reverse().ToArray()).Hash);
        // At the first close H has not yet affected production. Actual
        // food and finance are identical; only next-cycle H differs.
        Assert.Equal(first.Consequences.Consumption.Nutrition!.Intake.ToArray(),
            gradual.Consequences.Consumption.Nutrition!.Intake.ToArray());
        Assert.Equal(first.Finance.GrossScaled,gradual.Finance.GrossScaled);
        Assert.NotEqual(first.Hash,gradual.Hash);
        Assert.Null(first.Consequences.Consumption.HumanCondition);
        void VerifyCondition(WorldState prior,SuefProvinceStationaryPublication next)
        {
            var priorLedger=prior.HumanEfficiency!;
            var reading=next.Consequences.Consumption.Nutrition!;
            var byWorker=reading.Intake.ToLookup(r=>r.Worker);
            foreach(var row in reading.Records)
            {
                var person=prior.Workers.Workers.Single(w=>w.Id==row.Worker);
                var previous=priorLedger.ReadProductionEfficiency(person,prior.Treasury.LastSettledEconomicCycleOrdinal);
                var target=FoundationRootNutritionFixedPoint.Evaluate(u,byWorker[row.Worker].Select(r=>
                    new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,priorLedger.SubsistenceMicroPerWholeGood)),
                    priorLedger.BetaNumerator,priorLedger.BetaDenominator).EfficiencyMicro;
                Assert.Equal(FoundationHumanConditionResponse.Advance(previous,target,inertia),row.EfficiencyMicro);
                var evidence=SuefOwnEconomicReading.Nutrition(next,row.Owner,row.Worker)!;
                Assert.Equal(previous,evidence.PriorConditionMicro!.Value);
                Assert.Equal(target,evidence.DietTargetMicro!.Value);
                Assert.Equal(row.EfficiencyMicro,evidence.EfficiencyMicro);
                Assert.Equal(row.EfficiencyMicro,next.State.HumanEfficiency!.Records.Single(r=>r.Worker==row.Worker).EfficiencyMicro);
                Assert.InRange(row.EfficiencyMicro,BigInteger.Min(previous,target),BigInteger.Max(previous,target));
            }
        }
        VerifyCondition(genesisState,gradual);
        var gradualNext=gradual.Advance(occupationOrders:orders);
        VerifyCondition(gradual.State,gradualNext);
        Assert.Equal(gradualNext.Hash,gradual.Advance(occupationOrders:orders.Reverse().ToArray()).Hash);
        gradual=gradualNext;
        for(int turn=0;turn<8;turn++)
        {
            gradualNext=gradual.Advance();
            VerifyCondition(gradual.State,gradualNext);
            gradual=gradualNext;
        }
        Console.WriteLine($"GA_SUSTAINABILITY01_NATIVE turn={gradual.State.Revision} workers={gradual.State.Workers.Workers.Count} min_h={gradual.State.HumanEfficiency!.Records.Min(r=>r.EfficiencyMicro)} receipts_conserved=true prior_close=true replay=true");
        var threshold=GlobalArenaMoneyScale.FromMoneyMicro(checked(rules.Growth.InitialMoneyMicro+2*u));
        var wood=new CommodityId(1U);
        bool Candidate(PhysicalWorkerRuntimeRecord w,WorldState state)
            =>state.Treasury.Get(w.Owner).CashScaled>=threshold&&
              provider.Primary.SupportsTarget(new(w.TacticalTileId!.Value,FoundationProductiveActivity.Forestry))&&
              provider.Primary.Quote(w.TacticalTileId!.Value,PhysicalWorkerOccupation.Forestry,wood).WholeTurnOutput>0;
        for(int turn=0;turn<80&&!opening.State.Workers.Workers.Any(w=>Candidate(w,opening.State));turn++)
            opening=opening.Advance();
        var parent=opening.State.Workers.Workers.Where(w=>Candidate(w,opening.State)).OrderBy(w=>w.Id.Value).First();
        var owner=parent.Owner;
        var node=parent.TacticalTileId!.Value;
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var forest=new FoundationProductiveTarget(node,FoundationProductiveActivity.Forestry);
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        var child=bought.State.Workers.Workers.Single(w=>w.Owner==owner&&w.Id!=parent.Id);
        Assert.Equal(node,child.TacticalTileId!.Value);
        var choice=Assert.Single(bought.WorkerContextChoices(owner,child.Id),c=>c.Action==SuefWorkerContextAction.Upgrade&&c.Target==forest);
        Assert.True(choice.Affordable);
        Assert.Equal(1,choice.NextLevel);
        Assert.Equal(u,choice.MoneyMicro);
        var funding=new SuefProductiveFundingOrder(owner,forest,choice.MoneyMicro);
        var projectId=checked(bought.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
        var assignment=new FoundationProductiveWorkerAssignment(child.Id,projectId);
        var woodOrder=new SuefLocalOccupationOrder(owner,child.Id,node,PhysicalWorkerOccupation.Forestry,wood);
        // Funding does not authorize productive output before commissioning.
        var before=bought.Hash;
        Assert.Throws<InvalidOperationException>(()=>bought.Advance(occupationOrders:new[]{woodOrder}));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(bought.State));
        var investmentQuote=SuefMarginalActionOracle.Compare(bought,owner,child.Id,new[]{choice});
        Assert.Equal(bought.Hash,investmentQuote.Opening);
        var investmentDelta=Assert.Single(investmentQuote.Alternatives);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),investmentDelta.InvestmentDelta);
        Assert.Equal(investmentDelta.OperatingDelta-investmentDelta.InvestmentDelta,investmentDelta.CashDelta);
        var building=bought.Advance(productiveFunding:new[]{funding},productiveConstruction:new[]{assignment});
        Assert.Equal(building.Hash,investmentDelta.Result.Hash);
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(bought.State));
        Assert.Throws<ArgumentException>(()=>SuefMarginalActionOracle.Compare(bought,owner,child.Id,new[]{choice with {MoneyMicro=u-1}}));
        Assert.Throws<ArgumentException>(()=>SuefMarginalActionOracle.Compare(bought,owner,child.Id,new[]{choice,choice}));
        Assert.Throws<ArgumentException>(()=>SuefMarginalActionOracle.Compare(bought,owner,child.Id,
            Enumerable.Repeat(choice,SuefMarginalActionOracle.MaximumAlternatives+1)));
        Assert.Throws<ArgumentException>(()=>SuefMarginalActionOracle.Compare(bought,
            bought.State.Workers.Workers.First(w=>w.Owner!=owner).Owner,child.Id,new[]{choice}));
        Console.WriteLine($"GA_TERRITORIAL14_INVEST investment={investmentDelta.InvestmentDelta} operating_delta={investmentDelta.OperatingDelta} cash_delta={investmentDelta.CashDelta} replay=true");
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),
            building.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled-bought.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        for(int i=0;i<8&&!building.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId).IsActivated;i++)
            building=building.Advance(productiveConstruction:new[]{assignment});
        Assert.True(building.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId).IsActivated);
        Assert.Contains(building.WorkerContextChoices(owner,child.Id),c=>c.Action==SuefWorkerContextAction.Produce&&c.Target==forest);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(building.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,building,occupationOrders:new[]{woodOrder});
        var rows=physical.Calendar.Production.Where(r=>r.Node==node).ToArray();
        Assert.Contains(rows,r=>r.Worker==parent.Id&&r.ProducedMicro>0&&r.Commodity!=wood);
        Assert.Contains(rows,r=>r.Worker==child.Id&&r.ProducedMicro>0&&r.Commodity==wood);
        Assert.DoesNotContain(physical.NaturalCollection,r=>r.Worker==parent.Id||r.Worker==child.Id);
        var audit=SuefContinuousTerritorialClaimAudit.Read(physical,provider,ladder,provider.TerritorialReferenceArea,provider.TerritorialIntensity!);
        var mixed=Assert.Single(audit,t=>t.Node==node);
        Assert.Equal(2,mixed.Groups.Count);
        Assert.Equal(2,mixed.Workers.Count);
        foreach(var worker in mixed.Workers)
            Assert.Equal(worker.Goods,new BigInteger(Assert.Single(rows,r=>r.Worker==worker.Worker).ProducedMicro));
        // Same opening and same worker: compare genuine local alternatives.
        // No automatic ranking of cash versus food, no fabricated prices.
        var produceWood=Assert.Single(building.WorkerContextChoices(owner,child.Id),c=>
            c.Action==SuefWorkerContextAction.Produce&&c.Target==forest);
        var produceFarm=Assert.Single(building.WorkerContextChoices(owner,child.Id),c=>
            c.Action==SuefWorkerContextAction.Produce&&c.Target==farm);
        var candidates=new[]{produceWood,produceFarm};
        var localTimer=System.Diagnostics.Stopwatch.StartNew();
        var local=SuefLocalMarginalProduction.Compare(building,provider,owner,child.Id,candidates);
        localTimer.Stop();
        var exactTimer=System.Diagnostics.Stopwatch.StartNew();
        var quote=SuefMarginalActionOracle.Compare(building,owner,child.Id,candidates);
        exactTimer.Stop();
        Assert.Equal(building.Hash,local.Opening);
        Assert.Equal(node,local.Node);
        Assert.Equal(2,local.Alternatives.Count);
        var observedSales=SuefOwnEconomicReading.Report(building,owner).Sales.ToDictionary(s=>s.Commodity);
        foreach(var candidate in local.Alternatives)
        {
            var exact=quote.Alternatives.Single(a=>a.Choice==candidate.Choice);
            foreach(var good in candidate.Goods)
            {
                // This earned fixture has only two owned workers on the
                // same developed site, no travel, no natural collection,
                // and complete sale of all output. It qualifies exact
                // local goods parity, not generally exact money estimates.
                Assert.Equal(exact.Sales.Single(s=>s.Item==good.Item).GoodsMicro,good.Delta);
                var observed=observedSales.GetValueOrDefault(good.Item);
                if(observed is null)
                {
                    Assert.Null(good.ObservedGrossDeltaNumerator);
                    Assert.Null(good.ObservedGrossDeltaDenominator);
                }
                else
                {
                    Assert.Equal(good.Delta*observed.GrossScaled,good.ObservedGrossDeltaNumerator);
                    Assert.Equal(observed.SoldMicro,good.ObservedGrossDeltaDenominator);
                }
                Console.WriteLine($"GA_TERRITORIAL15_GOODS action={candidate.Choice.Commodity.Value} item={good.Item.Value} before={good.Before} after={good.After} delta={good.Delta} known_value={good.ObservedGrossDeltaDenominator.HasValue}");
            }
            Assert.All(exact.Sales.Where(s=>s.GoodsMicro!=0),
                s=>Assert.Contains(candidate.Goods,g=>g.Item==s.Item));
        }
        var localWood=local.Alternatives.Single(a=>a.Choice==produceWood);
        Assert.True(localWood.PressureNumerator>local.BaselinePressureNumerator);
        Assert.True(localWood.Goods.Single(g=>g.Item==wood).Delta>0);
        Assert.Contains(localWood.Goods,g=>g.Item!=wood&&g.Delta<0);
        foreach(var projected in localWood.Workers)
            Assert.Equal(projected.Goods,new BigInteger(Assert.Single(rows,r=>r.Worker==projected.Worker).ProducedMicro));
        var reversed=SuefLocalMarginalProduction.Compare(building,provider,owner,child.Id,candidates.Reverse());
        foreach(var alternative in reversed.Alternatives)
        {
            var prior=local.Alternatives.Single(a=>a.Choice==alternative.Choice);
            Assert.Equal(prior.Goods.ToArray(),alternative.Goods.ToArray());
            Assert.Equal(prior.Workers.ToArray(),alternative.Workers.ToArray());
        }
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.Compare(building,provider,owner,child.Id,new[]{produceWood,produceWood}));
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.Compare(building,provider,owner,child.Id,new[]{choice}));
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.Compare(building,provider,
            building.State.Workers.Workers.First(w=>w.Owner!=owner).Owner,child.Id,candidates));
        Assert.Equal(building.Hash,new CanonicalWorldStateHasher().Compute(building.State));
        Console.WriteLine($"GA_TERRITORIAL15_PASS alternatives={local.Alternatives.Count} local_ms={localTimer.Elapsed.TotalMilliseconds:F3} exact_ms={exactTimer.Elapsed.TotalMilliseconds:F3} goods_parity=true readonly=true no_market=true");
        Assert.Equal(building.Hash,quote.Opening);
        Assert.Equal(building.Advance().Hash,quote.Baseline.Hash);
        Assert.Equal(2,quote.Alternatives.Count);
        var woodDelta=quote.Alternatives.Single(r=>r.Choice==produceWood);
        var farmDelta=quote.Alternatives.Single(r=>r.Choice==produceFarm);
        Assert.Equal(BigInteger.Zero,woodDelta.InvestmentDelta);
        Assert.Equal(BigInteger.Zero,farmDelta.InvestmentDelta);
        Assert.True(woodDelta.Sales.Single(r=>r.Item==wood).GoodsMicro>0);
        Assert.DoesNotContain(woodDelta.Efficiency,r=>r.Worker!=child.Id&&r.Worker!=parent.Id);
        Assert.Equal(2,woodDelta.Efficiency.Count);
        Assert.Equal(building.AdvanceWorkerContext(owner,produceFarm).Hash,farmDelta.Result.Hash);
        var closed=building.Advance(occupationOrders:new[]{woodOrder});
        Assert.Equal(closed.Hash,woodDelta.Result.Hash);
        Assert.Equal(closed.State.Treasury.Get(owner).CashScaled-quote.Baseline.Report.Close.CashScaled,woodDelta.CashDelta);
        Assert.Equal(woodDelta.CreditDelta-woodDelta.MaintenanceDelta,woodDelta.OperatingDelta);
        Assert.Equal(woodDelta.OperatingDelta,woodDelta.CashDelta);
        Assert.Equal(building.Hash,new CanonicalWorldStateHasher().Compute(building.State));
        Console.WriteLine($"GA_TERRITORIAL14_ACTION wood_cash_delta={woodDelta.CashDelta} farm_cash_delta={farmDelta.CashDelta} wood_goods_delta={woodDelta.Sales.Single(r=>r.Item==wood).GoodsMicro} wood_freight_toll_delta={woodDelta.FreightAndTollDelta} wood_maintenance_delta={woodDelta.MaintenanceDelta} nutrition_workers={woodDelta.Efficiency.Count} readonly=true replay=true");
        Assert.Equal(closed.Hash,building.Advance(occupationOrders:new[]{woodOrder}).Hash);
        Assert.Equal(closed.Hash,new CanonicalWorldStateHasher().Compute(closed.State));
        Assert.True(closed.Specialization.UsesCapital(farm));
        Assert.True(closed.Specialization.UsesCapital(forest));
        Assert.Equal(2,closed.Specialization.Rows.Count(r=>r.Node==node));
        Assert.Equal(closed.Finance.GrossScaled,closed.Finance.FreightScaled+
            closed.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Contains(closed.Finance.Producers,r=>r.Dispatch.Lot.Owner==owner&&r.Dispatch.Lot.Commodity==wood&&r.Dispatch.GoodsMicro>0);
        // Compare the whole investment sequence, including construction
        // and a fixed number of post-commissioning closes, from the
        // same genuine earned opening. No artificial money or output.
        int commissioning=checked((int)(building.State.Revision-bought.State.Revision));
        int horizon=commissioning+4;
        Assert.InRange(horizon,5,SuefMarginalInvestmentOracle.MaximumTurns);
        var trajectory=SuefMarginalInvestmentOracle.Compare(bought,owner,choice,horizon);
        Assert.Equal(bought.Hash,trajectory.Opening);
        Assert.Equal(horizon,trajectory.Steps.Count);
        Assert.Equal(horizon,trajectory.Baseline.Count);
        Assert.Equal(commissioning,trajectory.CommissionedTurn);
        Assert.Equal(investmentQuote.Baseline.Hash,trajectory.Baseline[0].Hash);
        Assert.Equal(investmentDelta.Result.Hash,trajectory.Steps[0].Outcome.Hash);
        Assert.Equal(building.Hash,trajectory.Steps[commissioning-1].Outcome.Hash);
        Assert.Equal(closed.Hash,trajectory.Steps[commissioning].Outcome.Hash);
        Assert.Equal(SuefMarginalInvestmentOracle.Phase.OperationIntent,trajectory.Steps[commissioning].Action);
        Assert.All(trajectory.Steps.Take(commissioning-1),s=>Assert.False(s.Commissioned));
        Assert.All(trajectory.Steps.Skip(commissioning-1),s=>Assert.True(s.Commissioned));
        Assert.All(trajectory.Steps,s=>Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),s.CumulativeInvestmentDelta));
        foreach(var step in trajectory.Steps)
        {
            Assert.Equal(step.CumulativeOperatingDelta-step.CumulativeInvestmentDelta-step.CumulativeGrowthDelta,step.CashDelta);
            Assert.Equal(step.Outcome.Report.Close.CashScaled-trajectory.Baseline[step.Turn-1].Report.Close.CashScaled,step.CashDelta);
            Console.WriteLine($"GA_TERRITORIAL16_STEP horizon={horizon} turn={step.Turn} phase={step.Action} commissioned={step.Commissioned} cash_delta={step.CashDelta} operating_delta={step.CumulativeOperatingDelta} capital_delta={step.CumulativeInvestmentDelta} maintenance={step.Outcome.Report.BookedMaintenanceScaled} freight_toll={step.Outcome.Report.Close.FreightAndTollScaled}");
        }
        var firstRecovery=trajectory.Steps.FirstOrDefault(s=>s.Commissioned&&s.CashDelta>=0);
        Assert.Equal(firstRecovery?.Turn,trajectory.FirstRecoveryTurn);

        // A competing job is an opportunity cost, distinct from doing
        // nothing. Keep the investment trajectory identical and change
        // only the counterfactual control policy.
        var existingJob=Assert.Single(bought.WorkerContextChoices(owner,child.Id),
            c=>c.Action==SuefWorkerContextAction.Produce&&c.Target==farm);
        var quick=SuefLocalMarginalProduction.CompareInvestments(bought,provider,owner,child.Id,new[]{choice});
        var quickOpportunity=SuefLocalMarginalProduction.CompareInvestments(bought,provider,owner,child.Id,new[]{choice},existingJob);
        var signal=Assert.Single(quick.Alternatives);
        var opportunitySignal=Assert.Single(quickOpportunity.Alternatives);
        Assert.Equal(bought.Hash,quick.Opening);
        Assert.Equal(node,quick.Node);
        Assert.Equal(existingJob,quickOpportunity.BaselineOccupation);
        Assert.Equal(choice.MoneyMicro,signal.FundingMoneyMicro);
        Assert.Equal(choice.WorkMicro,signal.RequiredWorkMicro);
        Assert.Equal((ulong)commissioning,signal.ConstructionTurns);
        Assert.Equal((ulong)commissioning+1UL,signal.FirstOperationTurn);
        Assert.True(signal.WorkerConsumptionContinues&&opportunitySignal.WorkerConsumptionContinues);
        Assert.All(signal.DuringConstructionPerTurn,g=>Assert.Equal(BigInteger.Zero,g.Delta));
        Assert.Contains(opportunitySignal.DuringConstructionPerTurn,g=>g.Item==existingJob.Commodity&&g.Delta<0);
        Assert.True(opportunitySignal.DuringPressureNumerator<opportunitySignal.BaselinePressureNumerator);
        Assert.True(signal.CompletedPressureNumerator>signal.BaselinePressureNumerator);
        Assert.Equal(signal.CompletedPressureNumerator,opportunitySignal.CompletedPressureNumerator);
        Assert.Equal(signal.CompletedPerTurn.Select(g=>(g.Item,g.After)).ToArray(),
            opportunitySignal.CompletedPerTurn.Select(g=>(g.Item,g.After)).ToArray());
        Assert.True(signal.CompletedPerTurn.Single(g=>g.Item==wood).Delta>0);
        Assert.Null(signal.CompletedPerTurn.Single(g=>g.Item==wood).ObservedGrossDeltaNumerator);
        // Actual funding close: work replaces production, not presence
        // or demand. Compare stationary local lost goods to the exact
        // counterfactual, not to an invented wage or cash debit.
        var constructionPhysical=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),Array.Empty<SuefFounderStep>(),
            time,rules.Settlement.Demand,provider,bought,productiveFunding:new[]{funding},productiveConstruction:new[]{assignment});
        Assert.Equal(u,constructionPhysical.Timeline.Where(r=>r.Worker==child.Id)
            .Aggregate(0UL,(sum,r)=>sum+r.DurationMicro));
        Assert.DoesNotContain(constructionPhysical.Calendar.Production,r=>r.Worker==child.Id);
        Assert.Contains(constructionPhysical.Calendar.Presence.WorkerDemandContributions!,
            r=>r.Worker==child.Id&&r.DemandMicro>0);
        var currentJob=Assert.Single(bought.WorkerContextChoices(owner,parent.Id),c=>
            c.Action==SuefWorkerContextAction.Produce&&c.Target==farm);
        // A currently producing worker has the same construction
        // opportunity cost without needing an explicit alternate job.
        var parentUpgrade=Assert.Single(bought.WorkerContextChoices(owner,parent.Id),c=>
            c.Action==SuefWorkerContextAction.Upgrade&&c.Target==forest);
        var activeBuilder=Assert.Single(SuefLocalMarginalProduction.CompareInvestments(bought,provider,
            owner,parent.Id,new[]{parentUpgrade}).Alternatives);
        Assert.Contains(activeBuilder.DuringConstructionPerTurn,g=>g.Item==currentJob.Commodity&&g.Delta<0);
        Assert.True(activeBuilder.WorkerConsumptionContinues);
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.CompareInvestments(bought,provider,
            owner,child.Id,new[]{choice with {MoneyMicro=u-1}}));
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.CompareInvestments(bought,provider,
            owner,child.Id,new[]{existingJob}));
        Assert.Throws<ArgumentException>(()=>SuefLocalMarginalProduction.CompareInvestments(bought,provider,
            owner,child.Id,new[]{choice},currentJob));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(bought.State));
        Console.WriteLine($"GA_TERRITORIAL17_SIGNAL funding={signal.FundingMoneyMicro} work={signal.RequiredWorkMicro} construction_turns={signal.ConstructionTurns} operation_turn={signal.FirstOperationTurn} idle_opportunity=0 farm_opportunity={opportunitySignal.DuringConstructionPerTurn.Single(g=>g.Item==existingJob.Commodity).Delta} active_builder_opportunity={activeBuilder.DuringConstructionPerTurn.Single(g=>g.Item==currentJob.Commodity).Delta} completed_wood={signal.CompletedPerTurn.Single(g=>g.Item==wood).Delta} consumption_continues=true unknown_wood_value=true readonly=true");
        var opportunity=SuefMarginalInvestmentOracle.Compare(bought,owner,choice,horizon,existingJob);
        Assert.Equal(bought.AdvanceWorkerContext(owner,existingJob).Hash,opportunity.Baseline[0].Hash);
        foreach(var good in opportunitySignal.DuringConstructionPerTurn)
        {
            var actual=opportunity.Steps[0].Outcome.Report.Sales.SingleOrDefault(r=>r.Commodity==good.Item)?.SoldMicro??BigInteger.Zero;
            var control=opportunity.Baseline[0].Report.Sales.SingleOrDefault(r=>r.Commodity==good.Item)?.SoldMicro??BigInteger.Zero;
            Assert.Equal(actual-control,good.Delta);
        }
        var actualWood=trajectory.Steps[commissioning].Outcome.Report.Sales.Single(r=>r.Commodity==wood).SoldMicro;
        Console.WriteLine($"GA_TERRITORIAL17_COMMISSIONED frozen_wood={signal.CompletedPerTurn.Single(g=>g.Item==wood).After} actual_wood={actualWood} forecast_exact=false during_goods_parity=true");
        Assert.Equal(trajectory.Steps.Select(s=>s.Outcome.Hash).ToArray(),opportunity.Steps.Select(s=>s.Outcome.Hash).ToArray());
        Assert.Equal(trajectory.CommissionedTurn,opportunity.CommissionedTurn);
        var shortTrial=SuefMarginalInvestmentOracle.Compare(bought,owner,choice,1);
        Assert.Equal(trajectory.Steps[0].Outcome.Hash,Assert.Single(shortTrial.Steps).Outcome.Hash);
        Assert.Equal(commissioning==1?1:(int?)null,shortTrial.CommissionedTurn);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMarginalInvestmentOracle.Compare(bought,owner,choice,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMarginalInvestmentOracle.Compare(bought,owner,choice,
            SuefMarginalInvestmentOracle.MaximumTurns+1));
        Assert.Throws<ArgumentException>(()=>SuefMarginalInvestmentOracle.Compare(bought,owner,choice with {MoneyMicro=u-1},horizon));
        Assert.Throws<ArgumentException>(()=>SuefMarginalInvestmentOracle.Compare(bought,owner,existingJob,horizon));
        Assert.Throws<ArgumentException>(()=>SuefMarginalInvestmentOracle.Compare(bought,owner,choice,horizon,choice));
        Assert.Throws<ArgumentException>(()=>SuefMarginalInvestmentOracle.Compare(bought,
            bought.State.Workers.Workers.First(w=>w.Owner!=owner).Owner,choice,horizon));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(bought.State));
        Console.WriteLine($"GA_TERRITORIAL16_PASS horizon={horizon} commissioned_turn={trajectory.CommissionedTurn} recovery_turn={trajectory.FirstRecoveryTurn?.ToString()??"none"} cash_delta={trajectory.Steps[^1].CashDelta} opportunity_cash_delta={opportunity.Steps[^1].CashDelta} readonly=true replay=true");

        // Same earned opening and worker budget: a real adjacent
        // dispersed installation, not an assumed freight penalty.
        var spatial=bought.ReadSpatialDevelopment(owner,child.Id)!;
        Assert.NotNull(spatial);
        Assert.Equal(bought.Hash,spatial.Opening);
        Assert.Equal(node,spatial.Origin.Tile);
        Assert.True(spatial.ConsumptionContinues);
        Assert.False(spatial.CurrentProductionInterrupted);
        Assert.True(bought.ReadSpatialDevelopment(owner,parent.Id)!.CurrentProductionInterrupted);
        Assert.Null(bought.ReadSpatialDevelopment(bought.State.Workers.Workers.First(w=>w.Owner!=owner).Owner,child.Id));
        var known=bought.State.SuefExploration!.KnownByOwner(owner).ToHashSet();
        var moves=bought.ReadPlayerMoveChoices(owner,child.Id).ToHashSet();
        Assert.NotEmpty(spatial.Neighbors);
        Assert.All(spatial.Neighbors,n=>{
            Assert.Contains(n.Natural.Tile,known);
            Assert.Contains(n.Natural.Tile,moves);
            Assert.True(n.CrossingTimeMicro>0&&n.NaturalFreightMicroPerWholeCargo>0);
            Assert.Equal((n.CrossingTimeMicro+u-1)/u,n.EstimatedArrivalTurn);
            Assert.Equal(n.EstimatedArrivalTurn+1,n.FirstPossibleOperationTurn);
            Assert.True(n.OwnCapitalFreightMicroPerWholeCargo<=n.NaturalFreightMicroPerWholeCargo);
            if(n.CompletedOwnRoadFreightMicroPerWholeCargo is { } improved)
            {
                Assert.NotNull(n.RoadChoice);
                Assert.True(improved<=n.OwnCapitalFreightMicroPerWholeCargo);
            }
        });
        var occupied=bought.State.Workers.Workers.Select(w=>w.TacticalTileId).ToHashSet();
        var destination=spatial.Neighbors.Where(n=>!occupied.Contains(n.Natural.Tile)&&
            n.Natural.WoodMicro>0&&n.Natural.CropMicro>0&&n.EstimatedArrivalTurn<=8)
            .OrderBy(n=>n.EstimatedArrivalTurn).ThenByDescending(n=>n.Natural.WoodMicro)
            .ThenBy(n=>n.Natural.Tile.FineStrategicCellId.Value).First();
        var move=new SuefFounderStep(owner,child.Id,node,destination.Natural.Tile);
        var movingPhysical=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),new[]{move},time,
            rules.Settlement.Demand,provider,bought);
        Assert.Equal(Math.Min(u,destination.CrossingTimeMicro),movingPhysical.Timeline
            .Where(r=>r.Worker==child.Id&&r.Activity==PhysicalWorkerActivity.Traveling)
            .Aggregate(0UL,(sum,r)=>sum+r.DurationMicro));
        Assert.DoesNotContain(movingPhysical.Calendar.Production,r=>r.Worker==child.Id&&r.Node==node);
        Assert.Equal(u,movingPhysical.Timeline.Where(r=>r.Worker==child.Id)
            .Aggregate(0UL,(sum,r)=>sum+r.DurationMicro));
        var dispersed=bought.Advance(new[]{move});
        Assert.Equal(dispersed.Hash,bought.Advance(new[]{move}).Hash);
        ulong travelCloses=1;
        while(dispersed.State.EdgeTravels.Pending.Any(p=>p.Worker==child.Id))
        {
            Assert.True(travelCloses<destination.EstimatedArrivalTurn);
            Assert.Null(dispersed.ReadSpatialDevelopment(owner,child.Id));
            dispersed=dispersed.Advance();
            travelCloses++;
        }
        Assert.Equal(destination.EstimatedArrivalTurn,travelCloses);
        Assert.Equal(destination.Natural.Tile,dispersed.State.Workers.Workers.Single(w=>w.Id==child.Id).TacticalTileId!.Value);
        var distantForest=new FoundationProductiveTarget(destination.Natural.Tile,FoundationProductiveActivity.Forestry);
        var distantChoice=Assert.Single(dispersed.WorkerContextChoices(owner,child.Id),c=>
            c.Action==SuefWorkerContextAction.Upgrade&&c.Target==distantForest);
        Assert.True(distantChoice.Affordable);
        Assert.Equal(choice.MoneyMicro,distantChoice.MoneyMicro);
        dispersed=dispersed.AdvanceWorkerContext(owner,distantChoice);
        var distantProject=Assert.Single(dispersed.State.ProductiveInfrastructure.Projects,p=>p.Target==distantForest);
        int constructionCloses=1;
        while(!dispersed.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==distantProject.Id).IsActivated)
        {
            Assert.True(constructionCloses<8);
            dispersed=dispersed.Advance(productiveConstruction:new[]{
                new FoundationProductiveWorkerAssignment(child.Id,distantProject.Id)});
            constructionCloses++;
        }
        var distantOrder=new SuefLocalOccupationOrder(owner,child.Id,destination.Natural.Tile,PhysicalWorkerOccupation.Forestry,wood);
        dispersed=dispersed.Advance(occupationOrders:new[]{distantOrder});
        for(int i=0;i<3;i++)dispersed=dispersed.Advance();
        var concentrated=closed;
        while(concentrated.State.Revision<dispersed.State.Revision)concentrated=concentrated.Advance();
        Assert.Equal(concentrated.State.Revision,dispersed.State.Revision);
        Assert.Equal(concentrated.State.Workers.Workers.Count(w=>w.Owner==owner),
            dispersed.State.Workers.Workers.Count(w=>w.Owner==owner));
        var combinedReport=SuefOwnEconomicReading.Report(concentrated,owner);
        var dispersedReport=SuefOwnEconomicReading.Report(dispersed,owner);
        Assert.Equal(combinedReport.Close.InvestmentTotalScaled,dispersedReport.Close.InvestmentTotalScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),dispersedReport.Close.InvestmentTotalScaled-
            bought.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.True(dispersed.Specialization.UsesCapital(farm));
        Assert.True(dispersed.Specialization.UsesCapital(distantForest));
        Assert.Equal(dispersed.Finance.GrossScaled,dispersed.Finance.FreightScaled+
            dispersed.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(bought.State));
        Console.WriteLine($"GA_TERRITORIAL18_NEIGHBOR origin={node.FineStrategicCellId.Value} destination={destination.Natural.Tile.FineStrategicCellId.Value} neighbors={spatial.Neighbors.Count} travel_micro={destination.CrossingTimeMicro} travel_closes={travelCloses} natural_freight={destination.NaturalFreightMicroPerWholeCargo} road_freight={destination.CompletedOwnRoadFreightMicroPerWholeCargo?.ToString()??"unknown"} origin_wood={spatial.Origin.WoodMicro} destination_wood={destination.Natural.WoodMicro} readonly=true");
        Console.WriteLine($"GA_TERRITORIAL18_LAYOUT horizon={dispersed.State.Revision-bought.State.Revision} construction_closes={constructionCloses} concentrated_cash={combinedReport.Close.CashScaled} dispersed_cash={dispersedReport.Close.CashScaled} concentrated_freight_toll={combinedReport.Close.FreightAndTollScaled} dispersed_freight_toll={dispersedReport.Close.FreightAndTollScaled} concentrated_wood={combinedReport.Sales.SingleOrDefault(s=>s.Commodity==wood)?.SoldMicro??BigInteger.Zero} dispersed_wood={dispersedReport.Sales.SingleOrDefault(s=>s.Commodity==wood)?.SoldMicro??BigInteger.Zero} same_population=true same_investment=true");

        var next=closed.Advance();
        Assert.Equal(2,next.Specialization.Rows.Count(r=>r.Node==node));
        Assert.Equal(next.Hash,closed.Advance().Hash);
        Console.WriteLine($"GA_TERRITORIAL13_CLOSE owner={owner.Value} tile={node.FineStrategicCellId.Value} turn={closed.State.Revision} farm={rows.Single(r=>r.Worker==parent.Id).ProducedMicro} wood={rows.Single(r=>r.Worker==child.Id).ProducedMicro} pressure_bp={mixed.Response.TotalPressureNumerator*10000/mixed.Response.PressureDenominator} gross={closed.Finance.GrossScaled} freight={closed.Finance.FreightScaled} cash={closed.State.Treasury.Get(owner).CashScaled} earned=true replay=true accounting=true");
    }
}
