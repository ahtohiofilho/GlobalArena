using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLaborGenesisGrowthTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarnedCashPurchasesWorkersWithoutDuplicatingLocalExplorationTime(bool explicitAdmission)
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
            passiveExploration:true,explicitProductionAdmission:explicitAdmission,
            wildConstructionCollection:explicitAdmission,wildTravelCollection:explicitAdmission);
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
        if(explicitAdmission)
        {
            // Commissioning is not a production order. Admit all founders
            // immediately on the next close so earned savings are genuine
            // and there is no deliberate idle/starvation close.
            var orders=first.State.Workers.Workers.Select(w=>
            {
                var tile=w.TacticalTileId!.Value;
                var crop=provider.Primary.Crops.Values.OrderByDescending(c=>
                    provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                    .ThenBy(c=>c.Value).First();
                return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
            }).ToArray();
            var calendar=SuefPhysicalCalendar.EvaluateRecomposed(first.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,first,occupationOrders:orders);
            Assert.Contains(calendar.Calendar.Production,r=>r.ProducedMicro>0UL);
            opening=first.Advance(occupationOrders:orders);
            Assert.Equal(opening.Hash,first.Advance(occupationOrders:orders).Hash);
        }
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
            if(explicitAdmission)
            {
                Assert.Contains(node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(bought.State));
                Assert.DoesNotContain(nextPhysical.Calendar.Production,r=>r.Worker==child.Id);
                Assert.DoesNotContain(nextPhysical.NaturalCollection,r=>r.Worker==child.Id);
                Assert.All(nextPhysical.Timeline.Where(r=>r.Worker==child.Id),r=>Assert.Equal(PhysicalWorkerActivity.Other,r.Activity));
            }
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
        if(explicitAdmission)
        {
            // The same accepted purchase can branch into an explicit order
            // or an idle close. Only the selected child joins the established
            // crop; the other remains unassigned and still demands goods.
            var selected=children[0];var waiting=children[1];
            var crop=bought.Specialization.Read(node)!.Item;
            var order=new SuefLocalOccupationOrder(owner,selected.Id,node,PhysicalWorkerOccupation.Agriculture,crop);
            var ordered=SuefPhysicalCalendar.EvaluateRecomposed(bought.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,bought,occupationOrders:new[]{order});
            var childProduction=Assert.Single(ordered.Calendar.Production,r=>r.Worker==selected.Id);
            Assert.Equal(u,(ulong)childProduction.EffortMicro);
            Assert.Equal(crop,childProduction.Commodity);
            Assert.DoesNotContain(ordered.Calendar.Production,r=>r.Worker==waiting.Id);
            Assert.Contains(ordered.Calendar.Production,r=>r.Worker==parent.Id);
            var assigned=bought.Advance(occupationOrders:new[]{order});
            var workerHost=new SuefProvincePlayerSession(bought,owner);
            var chosen=Assert.Single(workerHost.WorkerContextChoices(selected.Id),c=>c.Action==SuefWorkerContextAction.Produce);
            Assert.Equal(crop,chosen.Commodity);
            Assert.Equal(assigned.Hash,workerHost.SubmitWorkerContext(bought.Hash,chosen).OpeningHash);

            // The upgrade choice is an exact tier increment, not a free
            // text monetary amount. Verify real debit and actual project.
            var upgradeHost=new SuefProvincePlayerSession(opening,owner);
            var upgrade=Assert.Single(upgradeHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.Upgrade&&c.Target.Activity==FoundationProductiveActivity.Agriculture);
            Assert.Equal(2,upgrade.NextLevel);Assert.Equal(u,upgrade.MoneyMicro);Assert.True(upgrade.Affordable);
            Assert.Throws<ArgumentException>(()=>upgradeHost.SubmitWorkerContext(opening.Hash,upgrade with {MoneyMicro=u-1}));
            Assert.Equal(opening.Hash,upgradeHost.Read().OpeningHash);
            var upgraded=upgradeHost.SubmitWorkerContext(opening.Hash,upgrade);
            var funding=new SuefProductiveFundingOrder(owner,upgrade.Target,upgrade.MoneyMicro);
            var projectId=checked(opening.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
            var directUpgrade=opening.Advance(productiveFunding:new[]{funding},
                productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(parent.Id,projectId)});
            Assert.Equal(directUpgrade.Hash,upgraded.OpeningHash);
            Assert.Equal(PhysicalWorkerActivity.Other,upgraded.Snapshot.Workers.Single(w=>w.Worker==parent.Id).Activity);
            Assert.Null(upgradeHost.ActiveProductiveOrder(parent.Id));
            Assert.Equal(directUpgrade.Advance().Hash,upgradeHost.Submit(upgraded.OpeningHash,Array.Empty<SuefFounderStep>()).OpeningHash);
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),directUpgrade.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Console.WriteLine($"GA_ECON_GROWTH12_UPGRADE owner={owner.Value} tier={upgrade.NextLevel} paid={upgrade.MoneyMicro} work={upgrade.WorkMicro} replay=true");

            // Same earned opening, no grants. A road is a typed edge,
            // not productive tile capital. Build from the wild bank to
            // force a second close under the automatic subsistence split.
            var roadOriginHost=new SuefProvincePlayerSession(opening,owner);
            var occupied=opening.State.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,node);
            var roadOptions=roadOriginHost.WorkerContextChoices(parent.Id)
                .Where(c=>c.Action==SuefWorkerContextAction.BuildRoad&&c.Affordable&&c.RoadNeighbor.HasValue&&
                    !occupied.Contains(c.RoadNeighbor.Value)&&scout.KnownLandEdgeAt(node,c.RoadNeighbor.Value).HasValue&&
                    time.DurationPhysicalMicro(provider.GroundEffort(c.RoadEdge!.Value))<u&&
                    provider.Primary.Crops.Values.Any(cropId=>provider.Primary.Quote(c.RoadNeighbor.Value,
                        PhysicalWorkerOccupation.Agriculture,cropId).WholeTurnOutput>0UL))
                .OrderBy(c=>c.RoadEdge!.Value.FineStrategicEdgeId.Value).ToArray();
            Assert.NotEmpty(roadOptions);
            var outbound=roadOptions[0];var edge=outbound.RoadEdge!.Value;var wild=outbound.RoadNeighbor!.Value;
            Assert.Equal(1,outbound.NextLevel);Assert.Equal(u,outbound.MoneyMicro);Assert.Equal(u,outbound.WorkMicro);
            var capitalizedRoad=roadOriginHost.SubmitWorkerContext(opening.Hash,outbound);
            Assert.True(Assert.Single(capitalizedRoad.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(roadOriginHost.ActiveRoadOrder(parent.Id));
            Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(capitalizedRoad.Snapshot.Workers).Activity);
            var away=opening.Advance(new[]{new SuefFounderStep(owner,parent.Id,node,wild)});
            Assert.DoesNotContain(wild,SuefProductiveInfrastructureAdmission.CapitalizedTiles(away.State));
            var roadHost=new SuefProvincePlayerSession(away,owner);
            var road=Assert.Single(roadHost.WorkerContextChoices(parent.Id),c=>
                c.Action==SuefWorkerContextAction.BuildRoad&&c.RoadEdge==edge);
            Assert.True(road.Affordable);Assert.Equal(node,road.RoadNeighbor);
            Assert.Throws<ArgumentException>(()=>roadHost.SubmitWorkerContext(away.Hash,road with {MoneyMicro=u-1}));
            Assert.Equal(away.Hash,roadHost.Read().OpeningHash);
            var reservedRoad=roadHost.SubmitWorkerContext(away.Hash,road);
            var pendingRoad=Assert.Single(reservedRoad.Snapshot.OwnGroundProjects);
            Assert.False(pendingRoad.IsActivated);Assert.Equal(u/2,pendingRoad.CompletedWorkMicro);
            Assert.Equal(pendingRoad.Id,roadHost.ActiveRoadOrder(parent.Id));
            Assert.Throws<InvalidOperationException>(()=>roadHost.SubmitWorkerContext(away.Hash,road));
            Assert.Equal(pendingRoad.Id,roadHost.ActiveRoadOrder(parent.Id));
            var roadFunding=new SuefEdgeFundingOrder(owner,edge,u);
            var roadWork=new FoundationConstructionWorkerAssignment(parent.Id,pendingRoad.Id);
            var directRoad=away.Advance(edgeFunding:new[]{roadFunding},edgeConstruction:new[]{roadWork});
            Assert.Equal(directRoad.Hash,reservedRoad.OpeningHash);
            var continuation=Assert.Single(roadHost.WorkerContextChoices(parent.Id),c=>c.Action==SuefWorkerContextAction.ContinueRoad&&c.RoadEdge==edge);
            Assert.Equal(u/2,continuation.WorkMicro);Assert.Equal(0UL,continuation.MoneyMicro);
            var physicalRoad=SuefPhysicalCalendar.EvaluateRecomposed(directRoad.Fork(),Array.Empty<SuefFounderStep>(),time,
                rules.Settlement.Demand,provider,directRoad,edgeConstruction:new[]{roadWork});
            var workSlice=Assert.Single(physicalRoad.Timeline,s=>s.Worker==parent.Id&&s.ProjectId==pendingRoad.Id);
            Assert.Equal(u/2,(ulong)workSlice.DurationMicro);
            Assert.Equal(u,physicalRoad.Timeline.Where(s=>s.Worker==parent.Id).Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
            // Calendar.Production is the market's unified supply: it
            // includes verified natural collection, not just ordinary work.
            Assert.DoesNotContain(physicalRoad.Timeline,s=>s.Worker==parent.Id&&s.Activity==PhysicalWorkerActivity.Producing);
            var collection=Assert.Single(physicalRoad.NaturalCollection,r=>r.Worker==parent.Id);
            Assert.Equal(wild,collection.Node);
            Assert.Equal(u/2,(ulong)collection.StartMicro);
            Assert.Equal(u/2,(ulong)collection.DurationMicro);
            Assert.Equal(SuefNaturalFoodCollection.Quantity(collection.NaturalWholeTurnOutputMicro,
                collection.DurationMicro,collection.EfficiencyMicro),collection.CollectedMicro);
            var supply=Assert.Single(physicalRoad.Calendar.Production,r=>r.Worker==parent.Id);
            Assert.Equal(collection.Node,supply.Node);
            Assert.Equal(collection.Commodity,supply.Commodity);
            Assert.Equal(collection.DurationMicro,supply.EffortMicro);
            Assert.Equal(collection.CollectedMicro,supply.ProducedMicro);
            Console.WriteLine($"GA_ECON_GROWTH17_SUBSISTENCE work={workSlice.DurationMicro} collection_time={collection.DurationMicro} collected={collection.CollectedMicro} ordinary=false");
            var completedRoad=roadHost.Submit(reservedRoad.OpeningHash,Array.Empty<SuefFounderStep>());
            var directCompleted=directRoad.Advance(edgeConstruction:new[]{roadWork});
            Assert.Equal(directCompleted.Hash,completedRoad.OpeningHash);
            Assert.True(Assert.Single(completedRoad.Snapshot.OwnGroundProjects).IsActivated);
            Assert.Null(roadHost.ActiveRoadOrder(parent.Id));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(u),directCompleted.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.DoesNotContain(wild,SuefProductiveInfrastructureAdmission.CapitalizedTiles(directCompleted.State));
            Console.WriteLine($"GA_ECON_GROWTH17_ROAD owner={owner.Value} edge={edge.FineStrategicEdgeId.Value} paid={u} capitalized_closes=1 wild_closes=2 first_work={pendingRoad.CompletedWorkMicro} completed={directCompleted.State.Revision} replay=true");

            Assert.Equal(assigned.Hash,bought.Advance(occupationOrders:new[]{order}).Hash);
            Assert.Equal(assigned.Hash,new CanonicalWorldStateHasher().Compute(assigned.State));
            Assert.Equal(PhysicalWorkerActivity.Producing,assigned.State.Workers.Workers.Single(w=>w.Id==selected.Id).Activity);
            Assert.Equal(PhysicalWorkerActivity.Other,assigned.State.Workers.Workers.Single(w=>w.Id==waiting.Id).Activity);
            Assert.All(children,c=>Assert.Equal(PhysicalWorkerActivity.Other,next.State.Workers.Workers.Single(w=>w.Id==c.Id).Activity));
            Assert.Equal(assigned.Finance.GrossScaled,assigned.Finance.FreightScaled+
                assigned.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
            var persist=assigned.Advance();
            Assert.Equal(persist.Hash,assigned.Advance().Hash);
            Assert.Equal(PhysicalWorkerActivity.Producing,persist.State.Workers.Workers.Single(w=>w.Id==selected.Id).Activity);
            Assert.Equal(PhysicalWorkerActivity.Other,persist.State.Workers.Workers.Single(w=>w.Id==waiting.Id).Activity);
            Console.WriteLine($"GA_ECON_GROWTH11 owner={owner.Value} buy_close={bought.State.Revision} assigned_close={assigned.State.Revision} child_goods={childProduction.ProducedMicro} other_child_idle=true replay=true");
        }
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Same(genesis,source.Current);Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(genesis));
        var output=nextPhysical.Calendar.Production.Where(r=>r.Owner==owner).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
        Console.WriteLine($"GA_ECON_GROWTH01 seed={seed} explicit={explicitAdmission} owner={owner.Value} reserve_close={bought.State.Revision} next_close={next.State.Revision} initial_price={unit} paid={reservation.MoneyMicro} children={children.Length} next_price={4*unit} local_age_before={Age(opening.State)} local_age_after={Age(bought.State)} local_age_next={Age(next.State)} next_output={output} replay=true");
    }
}
