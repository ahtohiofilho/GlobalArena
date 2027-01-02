using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Actual independent closed trajectories, same opening and commands.
// No balancing controller, new default policy or altered production law.
public sealed class SuefBasalDemandNormalizationAuditTests
{
    private const ulong U=1_000_000UL;

    private static FoundationActivityCommodityDemandPolicy Normalize(
        FoundationActivityCommodityDemandPolicy original,ulong target,out ulong actual)
    {
        var profiles=Enum.GetValues<FoundationPhysicalDemandProfile>();
        var items=original.Commodities;
        var reference=items.Select(i=>original.IntensityMicroPerWorker(
            FoundationPhysicalDemandProfile.AgricultureProduction,i)).ToArray();
        // Preserve each commodity's exact original ratio in integer microgoods.
        // Select the nearest lower representable common multiple, not a
        // per-item rounding rule that separates equal crop intensities.
        var gcd=reference.Aggregate(BigInteger.Zero,(g,r)=>BigInteger.GreatestCommonDivisor(g,r));
        var weights=reference.Select(r=>checked((ulong)(r/gcd))).ToArray();
        ulong sum=weights.Aggregate(0UL,(s,r)=>checked(s+r));
        ulong unit=target/sum;
        Assert.True(unit>0);
        actual=checked(unit*sum);
        Assert.True(actual<=target&&target-actual<sum);
        var rows=new List<FoundationActivityCommodityDemandCoefficient>();
        foreach(var p in profiles)
        for(int i=0;i<items.Count;i++)
        {
            Assert.Equal(reference[i],original.IntensityMicroPerWorker(p,items[i]));
            ulong scaled=checked(weights[i]*unit);
            Assert.Equal((BigInteger)reference[i]*actual,(BigInteger)scaled*reference.Aggregate(0UL,(s,r)=>checked(s+r)));
            rows.Add(new(p,items[i],scaled));
        }
        return new(items,rows);
    }

    [Fact]
    public void FixedBasalScaleReclearsActualD1H10Founders()
    {
        // Reuse an established inexpensive G48 integration fixture.
        // This is not a replay of the G96 geographic reference test.
        const ulong seed=104729UL;
        const ulong horizon=12UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true)
            .WithCurrentMaritimeLaw();
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(U,U/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
                {{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true,humanConditionInertia:new FoundationHumanConditionResponse.Inertia(1,10));
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var original=rules.Settlement.Demand;
        ulong originalTotal=original.Commodities.Aggregate(0UL,(s,i)=>checked(s+
            original.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)));
        Assert.Equal(10_100_000UL,originalTotal);
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var orders=genesis.Workers.Workers.Select(w=>{
            var tile=w.TacticalTileId!.Value;
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
        }).ToArray();
        int closes=0;
        foreach(ulong target in new[]{originalTotal,U,750_000UL,500_000UL})
        {
            var demand=Normalize(original,target,out ulong actual);
            var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,rules.Settlement.Cargo,rules.Settlement.TaxRates);
            Console.WriteLine($"GA_ECON_BASAL_POLICY seed={seed} target_micro={target} actual_micro={actual} basket={string.Join(",",demand.Commodities.Select(i=>$"{i.Value}:{demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)}"))}");
            var current=SuefProvinceStationaryPublication.Publish(source.Fork(),time,provider,settlement,policy,4096,
                hybridRegional:true,laborCultivation:ids);
            for(ulong turn=1;turn<=horizon;turn++)
            {
                if(turn==2)current=current.Advance(occupationOrders:orders);
                else if(turn>2)current=current.Advance();
                Assert.Equal(turn,current.State.Revision);
                Assert.Same(genesis,source.Current);
                Assert.Equal(ids.Length,current.State.Workers.Workers.Count);
                var maintenance=current.Consequences.Consumption.Maintenance!;
                var sustainability=current.Consequences.Sustainability!;
                var nutrition=current.Consequences.Consumption.Nutrition!;
                Assert.Equal(turn,maintenance.SourceCycle);
                Assert.Equal(current.Finance.GrossScaled,current.Finance.FreightScaled+
                    current.Finance.Treasuries.Aggregate(BigInteger.Zero,(s,r)=>s+r.TotalScaled));
                foreach(var w in current.State.Workers.Workers)
                {
                    var finance=sustainability.Finances.Single(f=>f.Owner==w.Owner);
                    var cash=current.State.Treasury.Get(w.Owner).CashScaled;
                    Assert.Equal(finance.NetBalanceScaled,cash);
                    var rows=maintenance.Buckets.Where(b=>b.Owner==w.Owner).ToArray();
                    Assert.Equal(finance.BurdenScaled,rows.Aggregate(BigInteger.Zero,(s,r)=>s+r.Market.BurdenScaled));
                    var intake=nutrition.Intake.Where(r=>r.Worker==w.Id)
                        .Aggregate(BigInteger.Zero,(s,r)=>s+r.ConsumedMicro);
                    var h=nutrition.Records.Single(r=>r.Worker==w.Id).EfficiencyMicro;
                    var farm=current.State.ProductiveInfrastructure.Read(new FoundationProductiveTarget(
                        w.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture));
                    ulong capital=SuefCapitalRead.Productive(current.State,farm);
                    var goods=current.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==w.Owner)
                        .Aggregate(BigInteger.Zero,(s,r)=>s+r.Dispatch.GoodsMicro);
                    Console.WriteLine($"GA_ECON_BASAL_CLOSE target={target} actual={actual} turn={turn} owner={w.Owner.Value} goods_sold_micro={goods} food_intake_micro={intake} h_micro={h} farm_surviving_micro={capital} credit_scaled={finance.CreditScaled} burden_scaled={finance.BurdenScaled} result_scaled={finance.OperatingResultScaled} cash_scaled={cash}");
                }
                if(turn is 1UL or 2UL or 6UL or 12UL)
                foreach(var group in maintenance.Buckets.GroupBy(b=>b.Item).OrderBy(g=>g.Key.Value))
                {
                    var rows=group.ToArray();
                    BigInteger Sum(Func<FoundationRealizedMaintenanceReading,BigInteger> f)=>rows.Aggregate(BigInteger.Zero,(s,b)=>s+f(b.Market));
                    Assert.Equal(Sum(r=>r.DemandMicro),Sum(r=>r.MaintainedMicro)+Sum(r=>r.UnmetMicro));
                    Assert.Equal(Sum(r=>r.ReceivedMicro),Sum(r=>r.MaintainedMicro)+Sum(r=>r.ExcessMicro));
                    Console.WriteLine($"GA_ECON_BASAL_ITEM target={target} turn={turn} commodity={group.Key.Value} demand_micro={Sum(r=>r.DemandMicro)} received_micro={Sum(r=>r.ReceivedMicro)} maintained_micro={Sum(r=>r.MaintainedMicro)} unmet_micro={Sum(r=>r.UnmetMicro)} excess_micro={Sum(r=>r.ExcessMicro)} burden_scaled={Sum(r=>r.BurdenScaled)} priced_buckets={rows.Count(b=>b.PriceMicro.HasValue)}");
                }
                closes++;
            }
        }
        Assert.Equal(48,closes);
    }

    [Fact]
    public void RootMaintenancePublishesActualUpgradeWithBoundPolicyAndRealLoss()
    {
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true)
            .WithCurrentMaritimeLaw();
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        SuefRecomposedCalendarProvider Provider(bool root)=>new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(U,U/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
                {{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true,humanConditionInertia:new FoundationHumanConditionResponse.Inertia(1,10),rootMaintenanceExperiment:root);
        var provider=Provider(false);
        var rootProvider=Provider(true);
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var original=rules.Settlement.Demand;
        ulong originalTotal=original.Commodities.Aggregate(0UL,(s,i)=>checked(s+
            original.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)));
        Assert.Equal(10_100_000UL,originalTotal);
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var orders=genesis.Workers.Workers.Select(w=>{
            var tile=w.TacticalTileId!.Value;
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
        }).ToArray();

        var demand=Normalize(original,U,out var actual);
        Assert.Equal(999900UL,actual);
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,rules.Settlement.Cargo,rules.Settlement.TaxRates);
        SuefProvinceStationaryPublication Open(SuefRecomposedCalendarProvider p)
            =>SuefProvinceStationaryPublication.Publish(source.Fork(),time,p,settlement,policy,4096,
                hybridRegional:true,laborCultivation:ids);
        var control=Open(provider);
        var root=Open(rootProvider);
        Assert.Equal(root.Hash,Open(rootProvider).Hash);
        Assert.NotEqual(control.Hash,root.Hash);
        Assert.Equal(control.Finance.GrossScaled,root.Finance.GrossScaled);
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.EvaluateRecomposed(root.Fork(),
            Array.Empty<SuefFounderStep>(),time,demand,provider,root));
        control=control.Advance(occupationOrders:orders);
        root=root.Advance(occupationOrders:orders);
        var worker=genesis.Workers.Workers.OrderBy(w=>w.Id.Value).First();
        var owner=worker.Owner;
        var farm=new FoundationProductiveTarget(worker.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture);
        var debit=GlobalArenaMoneyScale.FromMoneyMicro(U);
        // Earn the cost naturally; no free cash or manufactured receipts.
        while(root.State.Revision<12UL&&root.State.Treasury.Get(owner).CashScaled<debit)
        {
            root=root.Advance();control=control.Advance();
        }
        Assert.True(root.State.Treasury.Get(owner).CashScaled>=debit);
        Assert.Equal(control.State.Treasury.Get(owner).CashScaled,root.State.Treasury.Get(owner).CashScaled);
        SuefProvinceStationaryPublication Upgrade(SuefProvinceStationaryPublication opening)
        {
            ulong id=checked(opening.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
            var built=opening.Advance(productiveFunding:new[]{new SuefProductiveFundingOrder(owner,farm,U)},
                productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(worker.Id,id)});
            Assert.True(built.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==id).IsActivated);
            return built;
        }
        var builtRoot=Upgrade(root);var builtControl=Upgrade(control);
        Assert.Equal(builtRoot.Hash,Upgrade(root).Hash);
        Assert.Equal(builtControl.Hash,Upgrade(control).Hash);
        Assert.Equal(2*U,builtRoot.State.ProductiveInfrastructure.Read(farm).ActivatedCapitalMoneyMicro);
        var stock=SuefCapitalRead.Productive(builtRoot.State,builtRoot.State.ProductiveInfrastructure.Read(farm));
        Assert.True(stock>U&&stock<=2*U);
        var installed=rootProvider.ReadInstalled(builtRoot.State)!;
        var legacy=provider.ReadInstalled(builtRoot.State)!;
        Assert.All(installed.Contributions.Where(r=>r.Target==farm),r=>Assert.Equal(stock,r.InstalledMoneyMicro));
        ulong Need(SuefInstalledDemand.Reading r)=>r.Contributions.Where(x=>x.Target==farm)
            .Aggregate(0UL,(sum,x)=>checked(sum+x.DemandMicro));
        Assert.True(Need(installed)<Need(legacy));
        var operated=builtRoot.Advance();var oldOperated=builtControl.Advance();
        Assert.Equal(operated.Hash,builtRoot.Advance().Hash);
        Assert.Equal(oldOperated.Hash,builtControl.Advance().Hash);
        Assert.NotEqual(operated.Hash,oldOperated.Hash);
        var materials=operated.Consequences.Sustainability!.Materials;
        var loss=rootProvider.LossPolicy!;
        var evidence=SuefCapitalLossAudit.ReadEvidence(installed,operated.State.Revision,materials,loss.Weights,loss.Inertia);
        var key=new SuefCapitalAssetKey(owner,farm,null,null);
        var before=builtRoot.State.SuefCapitalTracking!.Read(key,2*U);
        var step=SuefCapitalDegradationResponse.Advance(stock,evidence.Assets.Single(a=>a.Asset.Target==farm).Response,
            loss.Inertia,new(before.ResidualNumerator,builtRoot.State.SuefCapitalTracking.ResidualDenominator));
        Assert.Equal(step.SurvivingCapitalMicro,operated.State.SuefCapitalTracking!.Read(key,2*U).SurvivingMoneyMicro);
        foreach(var close in new[]{operated,oldOperated})
        {
            Assert.Equal(close.Finance.GrossScaled,close.Finance.FreightScaled+
                close.Finance.Treasuries.Aggregate(BigInteger.Zero,(s,r)=>s+r.TotalScaled));
            foreach(var row in close.Consequences.Sustainability!.Finances)
                Assert.Equal(row.NetBalanceScaled,close.State.Treasury.Get(row.Owner).CashScaled);
        }
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_ROOT_CLOSE seed={seed} turn={operated.State.Revision} stock_micro={stock} root_need_micro={Need(installed)} legacy_need_micro={Need(legacy)} surviving_micro={step.SurvivingCapitalMicro} replay=true accounting=true");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WoodEntrySeparatesExistingNeedsFromRealizedBurdenInNormalizedEconomy(bool primitiveBasket)
    {
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true)
            .WithCurrentMaritimeLaw();
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var selected=consumers;
        if(primitiveBasket)
        {
            var primitive=SuefProgressiveInventoryDemand.Basic(U,U);
            var primitiveLoss=new SuefCapitalLossPreviewPolicy(
                primitive.Coefficients.Select(r=>(r.Source,r.Commodity))
                    .Concat(primitive.Transitions.Select(r=>(r.Source,r.Commodity))).Distinct()
                    .Select(r=>new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1UL)),
                rules.CapitalLossPolicy!.Inertia,applyExperimentalLoss:true);
            selected=new SuefPreparedFaultConsumers(world,
                rules with {InventoryDemand=primitive,CapitalLossPolicy=primitiveLoss},100_000,
                allowVerifiedTierHydrology:true,allowConservedLakes:true);
        }
        string basket=primitiveBasket?"primitive":"legacy";
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        SuefRecomposedCalendarProvider Provider(bool root)=>new SuefRecomposedCalendarProvider(selected,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(U,U/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
                {{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true,humanConditionInertia:new FoundationHumanConditionResponse.Inertia(1,10),rootMaintenanceExperiment:root);
        var provider=Provider(true);
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var original=rules.Settlement.Demand;
        ulong originalTotal=original.Commodities.Aggregate(0UL,(s,i)=>checked(s+
            original.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)));
        Assert.Equal(10_100_000UL,originalTotal);
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var orders=genesis.Workers.Workers.Select(w=>{
            var tile=w.TacticalTileId!.Value;
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
        }).ToArray();


        var demand=Normalize(original,U,out var actual);
        Assert.Equal(999900UL,actual);
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,rules.Settlement.Cargo,rules.Settlement.TaxRates);
        var opening=SuefProvinceStationaryPublication.Publish(source.Fork(),time,provider,settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids).Advance(occupationOrders:orders);
        var wood=new CommodityId(1U);
        var threshold=GlobalArenaMoneyScale.FromMoneyMicro(checked(rules.Growth.InitialMoneyMicro+2*U));
        bool Candidate(PhysicalWorkerRuntimeRecord w,WorldState state)
            =>state.Treasury.Get(w.Owner).CashScaled>=threshold&&
              provider.Primary.SupportsTarget(new(w.TacticalTileId!.Value,FoundationProductiveActivity.Forestry))&&
              provider.Primary.Quote(w.TacticalTileId!.Value,PhysicalWorkerOccupation.Forestry,wood).WholeTurnOutput>0;
        // Freeze the actual #2128/#2129 control decision, rather than
        // selecting the wealthiest founder independently in each policy.
        // Both experiments have to earn the same actual costs; if the
        // candidate cannot afford this schedule, the fixture is blocked.
        while(opening.State.Revision<10UL)opening=opening.Advance();
        var parent=opening.State.Workers.Workers.Single(w=>w.Owner.Value==1UL);
        Assert.True(Candidate(parent,opening.State));
        Assert.Equal(20716UL,parent.TacticalTileId!.Value.FineStrategicCellId.Value);
        var owner=parent.Owner;
        var node=parent.TacticalTileId!.Value;
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var forest=new FoundationProductiveTarget(node,FoundationProductiveActivity.Forestry);
        var bought=opening.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        var child=bought.State.Workers.Workers.Single(w=>w.Owner==owner&&w.Id!=parent.Id);
        Assert.Equal(node,child.TacticalTileId!.Value);
        var farmOrder=new SuefLocalOccupationOrder(owner,child.Id,node,PhysicalWorkerOccupation.Agriculture,
            orders.Single(o=>o.Worker==parent.Id).Commodity);
        var woodOrder=new SuefLocalOccupationOrder(owner,child.Id,node,PhysicalWorkerOccupation.Forestry,wood);
        var choice=Assert.Single(bought.WorkerContextChoices(owner,child.Id),c=>
            c.Action==SuefWorkerContextAction.Upgrade&&c.Target==forest);
        Assert.True(choice.Affordable);
        Assert.Equal(U,choice.MoneyMicro);
        ulong projectId=checked(bought.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
        var assignment=new FoundationProductiveWorkerAssignment(child.Id,projectId);
        var building=bought.Advance(productiveFunding:new[]{new SuefProductiveFundingOrder(owner,forest,U)},
            productiveConstruction:new[]{assignment});
        var noBuild=bought.Advance(occupationOrders:new[]{farmOrder});
        int constructionCloses=1;
        while(!building.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==projectId).IsActivated)
        {
            Assert.True(constructionCloses<8);
            building=building.Advance(productiveConstruction:new[]{assignment});
            noBuild=noBuild.Advance();
            constructionCloses++;
        }
        Assert.Equal(building.State.Revision,noBuild.State.Revision);
        var readyHash=building.Hash;
        var woodPath=building.Advance(occupationOrders:new[]{woodOrder});
        var idleForest=building.Advance(occupationOrders:new[]{farmOrder});
        noBuild=noBuild.Advance();
        Assert.Equal(woodPath.Hash,building.Advance(occupationOrders:new[]{woodOrder}).Hash);
        Assert.Equal(idleForest.Hash,building.Advance(occupationOrders:new[]{farmOrder}).Hash);
        Assert.Equal(readyHash,building.Hash);
        BigInteger Demand(SuefProvinceStationaryPublication close)
            =>close.Consequences.Consumption.Maintenance!.Buckets.Where(b=>b.Item==wood)
                .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.DemandMicro);
        BigInteger Receipts(SuefProvinceStationaryPublication close)
            =>close.Consequences.Consumption.Maintenance!.Buckets.Where(b=>b.Item==wood)
                .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ReceivedMicro);
        // Same opening, workforce, node and commissioned assets. Only
        // occupation differs, and worker basket is invariant by activity.
        Assert.True(Demand(idleForest)>0);
        Assert.Equal(Demand(idleForest),Demand(woodPath));
        if(primitiveBasket)
        {
            Assert.Equal(792_000UL,(ulong)Demand(woodPath));
            Assert.Equal(198_000UL,woodPath.Consequences.Consumption.Maintenance!.Buckets
                .Where(b=>b.Owner==owner&&b.Item==wood)
                .Aggregate(0UL,(sum,b)=>checked(sum+b.Market.DemandMicro)));
        }
        Assert.Equal(BigInteger.Zero,Receipts(idleForest));
        Assert.True(Receipts(woodPath)>0);
        Assert.Equal(Receipts(woodPath),woodPath.Finance.Producers.Where(r=>r.Dispatch.Lot.Commodity==wood)
            .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro));
        Assert.Contains(woodPath.Finance.Producers,r=>r.Dispatch.Lot.Owner==owner&&r.Dispatch.Lot.Commodity==wood);
        void Observe(string scenario,SuefProvinceStationaryPublication close,FoundationProductiveTarget? remoteForest=null)
        {
            var report=SuefOwnEconomicReading.Report(close,owner);
            var finance=close.Consequences.Sustainability!.Finances.Single(f=>f.Owner==owner);
            var buckets=close.Consequences.Consumption.Maintenance!.Buckets;
            if(primitiveBasket)
            {
                // Every commissioned asset in this fixture is L1.
                // Explicitly absent material needs must not become
                // phantom receipts, hidden repairs or loss.
                Assert.Empty(provider.ReadInstalled(close.State)!.Contributions);
                Assert.DoesNotContain(close.Consequences.Sustainability!.Materials,r=>r.Asset.Target.HasValue||r.Asset.Edge.HasValue);
                foreach(var (key,commissioned) in SuefSurvivingCapitalLedger.Commissioned(
                    close.State.Constructions,close.State.ProductiveInfrastructure))
                {
                    Assert.Equal(U,commissioned);
                    Assert.Equal(commissioned,close.State.SuefCapitalTracking!.Read(key,commissioned).SurvivingMoneyMicro);
                }
            }
            Assert.Equal(finance.NetBalanceScaled,report.Close.CashScaled);
            Assert.Equal(finance.OperatingResultScaled,report.OperatingResultScaled);
            Assert.Equal(close.Finance.GrossScaled,close.Finance.FreightScaled+
                close.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
            foreach(var b in buckets)
            {
                Assert.Equal(b.Market.DemandMicro,b.Market.MaintainedMicro+b.Market.UnmetMicro);
                Assert.Equal(b.Market.ReceivedMicro,b.Market.MaintainedMicro+b.Market.ExcessMicro);
            }
            foreach(var group in buckets.GroupBy(b=>b.Item).OrderBy(g=>g.Key.Value))
            foreach(bool own in new[]{false,true})
            {
                var rows=group.Where(b=>!own||b.Owner==owner).ToArray();
                if(rows.Length==0)continue;
                BigInteger Sum(Func<FoundationRealizedMaintenanceReading,BigInteger> f)
                    =>rows.Aggregate(BigInteger.Zero,(sum,b)=>sum+f(b.Market));
                var shares=rows.SelectMany(b=>b.Shares).ToArray();
                var workerNeed=shares.Where(x=>x.Asset.Worker.HasValue)
                    .Aggregate(BigInteger.Zero,(sum,x)=>sum+x.Asset.DemandMicro);
                var assetNeed=shares.Where(x=>!x.Asset.Worker.HasValue)
                    .Aggregate(BigInteger.Zero,(sum,x)=>sum+x.Asset.DemandMicro);
                Assert.Equal(Sum(m=>m.DemandMicro),workerNeed+assetNeed);
                var prices=string.Join(",",rows.Where(b=>b.PriceMicro.HasValue)
                    .Select(b=>b.PriceMicro!.Value).Distinct().OrderBy(x=>x));
                Console.WriteLine($"GA_ECON_WOOD_ITEM basket={basket} scenario={scenario} turn={close.State.Revision} scope={(own?"owner":"world")} item={group.Key.Value} worker_need_micro={workerNeed} asset_need_micro={assetNeed} demand_micro={Sum(m=>m.DemandMicro)} received_micro={Sum(m=>m.ReceivedMicro)} maintained_micro={Sum(m=>m.MaintainedMicro)} unmet_micro={Sum(m=>m.UnmetMicro)} excess_micro={Sum(m=>m.ExcessMicro)} burden_scaled={Sum(m=>m.BurdenScaled)} prices_micro={prices}");
                if(group.Key==wood&&Receipts(close).IsZero)
                    Assert.Equal(BigInteger.Zero,Sum(m=>m.BurdenScaled));
            }
            ulong Stock(FoundationProductiveTarget target)=>SuefCapitalRead.Productive(close.State,
                close.State.ProductiveInfrastructure.Read(target));
            var soldWood=report.Sales.SingleOrDefault(r=>r.Commodity==wood);
            var conditions=string.Join(",",close.State.HumanEfficiency!.Records.Where(r=>r.Owner==owner)
                .OrderBy(r=>r.Worker.Value).Select(r=>r.EfficiencyMicro));
            Console.WriteLine($"GA_ECON_WOOD_CLOSE basket={basket} scenario={scenario} turn={close.State.Revision} owner={owner.Value} tile={node.FineStrategicCellId.Value} workers={close.State.Workers.Workers.Count(w=>w.Owner==owner)} wood_sold_micro={soldWood?.SoldMicro??BigInteger.Zero} gross_scaled={report.Close.GrossScaled} credit_scaled={report.Close.CreditScaled} freight_toll_scaled={report.Close.FreightAndTollScaled} burden_scaled={report.BookedMaintenanceScaled} operating_scaled={report.OperatingResultScaled} cash_scaled={report.Close.CashScaled} invest_total_scaled={report.Close.InvestmentTotalScaled} farm_stock_micro={Stock(farm)} forest_stock_micro={Stock(remoteForest??forest)} h_micro={conditions}");
        }
        // One-close diagnostic on real accepted receipts. Preserve canonical
        // equal link weights and monetary loss; alternative weight/basket
        // readings are NOT market counterfactuals or new published stock.
        void AuditWear(string scenario,SuefProvinceStationaryPublication prior,SuefProvinceStationaryPublication close)
        {
            Assert.Equal(prior.State.Revision+1,close.State.Revision);
            var installed=provider.ReadInstalled(prior.State)!;
            var materials=close.Consequences.Sustainability!.Materials;
            var policyLoss=provider.LossPolicy!;
            var evidence=SuefCapitalLossAudit.ReadEvidence(installed,close.State.Revision,materials,
                policyLoss.Weights,policyLoss.Inertia);
            if(primitiveBasket)
            {
                Assert.Empty(installed.Contributions);
                Assert.Empty(evidence.Assets);
                // Observe below checks the actual committed stock, not
                // merely an empty diagnostic result.
                return;
            }
            var gross= SuefSurvivingCapitalLedger.Commissioned(prior.State.Constructions,prior.State.ProductiveInfrastructure);
            foreach(var asset in evidence.Assets.Where(a=>a.Asset.Owner==owner&&a.Asset.Target.HasValue))
            {
                var key=new SuefCapitalAssetKey(owner,asset.Asset.Target,null,null);
                var stock=prior.State.SuefCapitalTracking!.Read(key,gross[key]);
                var actual=close.State.SuefCapitalTracking!.Read(key,gross[key]);
                var carry=new SuefCapitalDegradationResponse.Carry(stock.ResidualNumerator,
                    prior.State.SuefCapitalTracking.ResidualDenominator);
                var step=SuefCapitalDegradationResponse.Advance(stock.SurvivingMoneyMicro,
                    asset.Response,policyLoss.Inertia,carry);
                Assert.Equal(step.SurvivingCapitalMicro,actual.SurvivingMoneyMicro);
                Assert.Equal(step.Residual.Numerator,actual.ResidualNumerator);
                Assert.Equal(stock.SurvivingMoneyMicro,asset.Step.OpeningCapitalMicro);
                var rows=materials.Where(m=>m.Asset==asset.Asset).ToArray();
                var rates=provider.InventoryDemand!.Coefficients.Where(r=>r.Source==asset.Source)
                    .ToDictionary(r=>r.Commodity,r=>r.MicroGoodsPerWholeCapital);
                // Illustrative weights proportional to primitive unit-price
                // reference coefficients, NOT physical substitutability or
                // measured importance. All these L1 stocks lie below maturity.
                var rateWeights=rows.Select(r=>new SuefCapitalDegradationResponse.Weight(r.Item,rates[r.Item])).ToArray();
                var rated=SuefCapitalDegradationResponse.Evaluate(rows,rateWeights);
                var basic=rows.Where(r=>r.Item.Value is 1U or 2U).ToArray();
                var basicOnly=SuefCapitalDegradationResponse.Evaluate(basic,
                    basic.Select(r=>new SuefCapitalDegradationResponse.Weight(r.Item,1)));
                ulong Loss(SuefCapitalDegradationResponse.Response response)
                    =>SuefCapitalDegradationResponse.Advance(stock.SurvivingMoneyMicro,response,
                        policyLoss.Inertia,carry).LostCapitalMicro;
                foreach(var row in rows)
                {
                    var weight=policyLoss.Weights.Single(w=>w.Source==asset.Source&&w.Item==row.Item).Value;
                    Console.WriteLine($"GA_ECON_WEAR_LINK basket={basket} scenario={scenario} turn={close.State.Revision} source={asset.Source} tile={asset.Asset.Target!.Value.Node.FineStrategicCellId.Value} item={row.Item.Value} primitive_rate={rates[row.Item]} need_micro={row.DemandMicro} actual_fulfillment={row.FulfilledNumerator}/{row.Denominator} current_weight={weight}");
                }
                if(rows.Length>0&&rows.All(r=>r.FulfilledNumerator.IsZero))
                {
                    Assert.Equal(asset.Response,rated);
                    Assert.Equal(Loss(asset.Response),Loss(rated));
                }
                Console.WriteLine($"GA_ECON_WEAR_ASSET basket={basket} scenario={scenario} turn={close.State.Revision} source={asset.Source} tile={asset.Asset.Target!.Value.Node.FineStrategicCellId.Value} opening_micro={stock.SurvivingMoneyMicro} actual_loss_micro={step.LostCapitalMicro} actual_surviving_micro={actual.SurvivingMoneyMicro} actual_fulfillment={asset.Response.FulfilledNumerator}/{asset.Response.FulfilledDenominator} rate_weight_loss_micro={Loss(rated)} basic_only_diagnostic_loss_micro={Loss(basicOnly)}");
            }
        }
        Observe("before_birth",opening);
        Observe("after_birth",bought);
        Observe("commissioned",building);
        var priorWood=building;
        var priorIdle=building;
        for(int step=0;step<5;step++)
        {
            if(step>0)
            {
                priorWood=woodPath;priorIdle=idleForest;
                woodPath=woodPath.Advance();idleForest=idleForest.Advance();noBuild=noBuild.Advance();
            }
            AuditWear("wood",priorWood,woodPath);
            AuditWear("idle_forest",priorIdle,idleForest);
            Assert.Equal(woodPath.State.Revision,idleForest.State.Revision);
            Assert.Equal(woodPath.State.Revision,noBuild.State.Revision);
            Assert.Equal(2,woodPath.State.Workers.Workers.Count(w=>w.Owner==owner));
            Assert.Equal(2,idleForest.State.Workers.Workers.Count(w=>w.Owner==owner));
            Assert.Equal(2,noBuild.State.Workers.Workers.Count(w=>w.Owner==owner));
            Observe("wood",woodPath);
            Observe("idle_forest",idleForest);
            Observe("no_build",noBuild);
        }
        Assert.Equal(readyHash,building.Hash);
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_WOOD_COMPARE basket={basket} seed={seed} build_closes={constructionCloses} turn={woodPath.State.Revision} wood_vs_idle_cash_scaled={woodPath.State.Treasury.Get(owner).CashScaled-idleForest.State.Treasury.Get(owner).CashScaled} wood_vs_no_build_cash_scaled={woodPath.State.Treasury.Get(owner).CashScaled-noBuild.State.Treasury.Get(owner).CashScaled} same_opening_demand=true earned=true replay=true");

        // Same earned worker-purchase opening; actual disclosed adjacent
        // site, actual journey and construction, no invented freight.
        var spatial=bought.ReadSpatialDevelopment(owner,child.Id)!;
        Assert.Equal(bought.Hash,spatial.Opening);
        var occupied=bought.State.Workers.Workers.Select(w=>w.TacticalTileId).ToHashSet();
        var destination=Assert.Single(spatial.Neighbors,n=>n.Natural.Tile.FineStrategicCellId.Value==20762UL);
        Assert.DoesNotContain((PhysicalTacticalTileId?)destination.Natural.Tile,occupied);
        Assert.True(destination.Natural.WoodMicro>0&&destination.Natural.CropMicro>0&&destination.EstimatedArrivalTurn<=8);
        var distantForest=new FoundationProductiveTarget(destination.Natural.Tile,FoundationProductiveActivity.Forestry);
        var move=new SuefFounderStep(owner,child.Id,node,destination.Natural.Tile);
        var beforeSpatial=bought.Hash;
        Console.WriteLine($"GA_ECON_WOOD_SPATIAL_PLAN basket={basket} origin={node.FineStrategicCellId.Value} destination={destination.Natural.Tile.FineStrategicCellId.Value} origin_wood={spatial.Origin.WoodMicro} destination_wood={destination.Natural.WoodMicro} travel_micro={destination.CrossingTimeMicro} natural_freight_micro={destination.NaturalFreightMicroPerWholeCargo}");
        var dispersed=bought.Advance(new[]{move});
        Assert.Equal(dispersed.Hash,bought.Advance(new[]{move}).Hash);
        ulong travelCloses=1;
        Observe("dispersed_travel",dispersed,distantForest);
        while(dispersed.State.EdgeTravels.Pending.Any(p=>p.Worker==child.Id))
        {
            Assert.True(travelCloses<destination.EstimatedArrivalTurn);
            dispersed=dispersed.Advance();
            travelCloses++;
            Observe("dispersed_travel",dispersed,distantForest);
        }
        Assert.Equal(destination.EstimatedArrivalTurn,travelCloses);
        Assert.Equal(destination.Natural.Tile,dispersed.State.Workers.Workers.Single(w=>w.Id==child.Id).TacticalTileId!.Value);
        var distantChoice=Assert.Single(dispersed.WorkerContextChoices(owner,child.Id),c=>
            c.Action==SuefWorkerContextAction.Upgrade&&c.Target==distantForest);
        Assert.True(distantChoice.Affordable);
        Assert.Equal(choice.MoneyMicro,distantChoice.MoneyMicro);
        dispersed=dispersed.AdvanceWorkerContext(owner,distantChoice);
        var distantProject=Assert.Single(dispersed.State.ProductiveInfrastructure.Projects,p=>p.Target==distantForest);
        int distantConstructionCloses=1;
        Observe("dispersed_build",dispersed,distantForest);
        while(!dispersed.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==distantProject.Id).IsActivated)
        {
            Assert.True(distantConstructionCloses<8);
            dispersed=dispersed.Advance(productiveConstruction:new[]{
                new FoundationProductiveWorkerAssignment(child.Id,distantProject.Id)});
            distantConstructionCloses++;
            Observe("dispersed_build",dispersed,distantForest);
        }
        var distantOrder=new SuefLocalOccupationOrder(owner,child.Id,destination.Natural.Tile,PhysicalWorkerOccupation.Forestry,wood);
        var distantReady=dispersed;
        dispersed=distantReady.Advance(occupationOrders:new[]{distantOrder});
        Assert.Equal(dispersed.Hash,distantReady.Advance(occupationOrders:new[]{distantOrder}).Hash);
        Assert.Contains(dispersed.Finance.Producers,r=>r.Dispatch.Lot.Owner==owner&&
            r.Dispatch.Lot.Commodity==wood&&r.Dispatch.Lot.Tile==destination.Natural.Tile);
        var priorDispersed=distantReady;
        for(int step=0;step<5;step++)
        {
            if(step>0){priorDispersed=dispersed;dispersed=dispersed.Advance();}
            AuditWear("dispersed_wood",priorDispersed,dispersed);
            Observe("dispersed_wood",dispersed,distantForest);
        }
        // Match calendar horizon, not time spent operating: travel and
        // construction are real opportunity costs. No required winner.
        while(woodPath.State.Revision<dispersed.State.Revision)
        {
            woodPath=woodPath.Advance();idleForest=idleForest.Advance();noBuild=noBuild.Advance();
        }
        Assert.Equal(dispersed.State.Revision,woodPath.State.Revision);
        Assert.Equal(2,dispersed.State.Workers.Workers.Count(w=>w.Owner==owner));
        var localReport=SuefOwnEconomicReading.Report(woodPath,owner);
        var remoteReport=SuefOwnEconomicReading.Report(dispersed,owner);
        Assert.Equal(localReport.Close.InvestmentTotalScaled,remoteReport.Close.InvestmentTotalScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(U),remoteReport.Close.InvestmentTotalScaled-
            bought.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(beforeSpatial,bought.Hash);
        Assert.Same(genesis,source.Current);
        Observe("matched_local",woodPath);
        Observe("matched_no_build",noBuild);
        Console.WriteLine($"GA_ECON_WOOD_SPATIAL_COMPARE basket={basket} turn={dispersed.State.Revision} travel_closes={travelCloses} construction_closes={distantConstructionCloses} local_cash_scaled={localReport.Close.CashScaled} remote_cash_scaled={remoteReport.Close.CashScaled} local_freight_toll_scaled={localReport.Close.FreightAndTollScaled} remote_freight_toll_scaled={remoteReport.Close.FreightAndTollScaled} remote_operating_scaled={remoteReport.OperatingResultScaled} local_operating_scaled={localReport.OperatingResultScaled} same_investment=true same_population=true replay=true");

        // Extend only the qualified primitive trajectory. Keep the previous
        // matched legacy comparison and all its assertions unchanged.
        if(!primitiveBasket)return;
        var stone=new CommodityId(2U);
        var quarry=new FoundationProductiveTarget(node,FoundationProductiveActivity.Mining);
        Assert.True(provider.Primary.SupportsTarget(quarry));
        Assert.True(provider.Primary.Quote(node,PhysicalWorkerOccupation.Mining,stone).WholeTurnOutput>0);
        Assert.Equal(19UL,woodPath.State.Revision);
        Assert.True(woodPath.State.Treasury.Get(owner).CashScaled>=threshold);
        var thirdBirth=woodPath.Advance(growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        var miner=thirdBirth.State.Workers.Workers.Single(w=>w.Owner==owner&&w.Id!=parent.Id&&w.Id!=child.Id);
        Assert.Equal(node,miner.TacticalTileId!.Value);
        Assert.Equal(3,thirdBirth.State.Workers.Workers.Count(w=>w.Owner==owner));
        var quarryChoice=Assert.Single(thirdBirth.WorkerContextChoices(owner,miner.Id),c=>
            c.Action==SuefWorkerContextAction.Upgrade&&c.Target==quarry);
        Assert.True(quarryChoice.Affordable);
        Assert.Equal(U,quarryChoice.MoneyMicro);
        ulong quarryId=checked(thirdBirth.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
        var quarryWork=new FoundationProductiveWorkerAssignment(miner.Id,quarryId);
        var quarryReady=thirdBirth.Advance(productiveFunding:new[]{new SuefProductiveFundingOrder(owner,quarry,U)},
            productiveConstruction:new[]{quarryWork});
        int quarryCloses=1;
        while(!quarryReady.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==quarryId).IsActivated)
        {
            Assert.True(quarryCloses<8);
            quarryReady=quarryReady.Advance(productiveConstruction:new[]{quarryWork});
            quarryCloses++;
        }
        var grain=orders.Single(o=>o.Worker==parent.Id).Commodity;
        var parentOrder=new SuefLocalOccupationOrder(owner,parent.Id,node,PhysicalWorkerOccupation.Agriculture,grain);
        var stoneOrder=new SuefLocalOccupationOrder(owner,miner.Id,node,PhysicalWorkerOccupation.Mining,stone);
        var allOrders=new[]{parentOrder,woodOrder,stoneOrder};
        var chain=quarryReady.Advance(occupationOrders:allOrders);
        Assert.Equal(chain.Hash,quarryReady.Advance(occupationOrders:allOrders.Reverse().ToArray()).Hash);
        ulong ChainStock(SuefProvinceStationaryPublication p,FoundationProductiveTarget target)
            =>SuefCapitalRead.Productive(p.State,p.State.ProductiveInfrastructure.Read(target));
        void ObserveChain(string scenario,SuefProvinceStationaryPublication close,bool requireAllGoods)
        {
            var report=SuefOwnEconomicReading.Report(close,owner);
            Assert.Equal(3,close.State.Workers.Workers.Count(w=>w.Owner==owner));
            Assert.Equal(report.Close.CashScaled,close.Consequences.Sustainability!.Finances.Single(f=>f.Owner==owner).NetBalanceScaled);
            Assert.Equal(close.Finance.GrossScaled,close.Finance.FreightScaled+
                close.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
            Assert.Equal(U,ChainStock(close,forest));
            Assert.Equal(U,ChainStock(close,quarry));
            var buckets=close.Consequences.Consumption.Maintenance!.Buckets;
            foreach(var b in buckets)
            {
                Assert.Equal(b.Market.DemandMicro,b.Market.MaintainedMicro+b.Market.UnmetMicro);
                Assert.Equal(b.Market.ReceivedMicro,b.Market.MaintainedMicro+b.Market.ExcessMicro);
            }
            foreach(var item in new[]{grain,wood,stone})
            {
                var sold=report.Sales.SingleOrDefault(r=>r.Commodity==item)?.SoldMicro??BigInteger.Zero;
                // This witness qualifies actual three-good operation; no
                // required cash, health, full fulfillment or profit result.
                if(requireAllGoods)Assert.True(sold>0);
                var globalSold=close.Finance.Producers.Where(r=>r.Dispatch.Lot.Commodity==item)
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.GoodsMicro);
                Assert.Equal(globalSold,buckets.Where(b=>b.Item==item)
                    .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ReceivedMicro));
                var own=buckets.Where(b=>b.Owner==owner&&b.Item==item).ToArray();
                var prices=string.Join(",",own.Where(b=>b.PriceMicro.HasValue).Select(b=>b.PriceMicro!.Value).Distinct().OrderBy(p=>p));
                Console.WriteLine($"GA_ECON_CHAIN_ITEM scenario={scenario} turn={close.State.Revision} item={item.Value} sold_micro={sold} received_micro={own.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ReceivedMicro)} excess_micro={own.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.ExcessMicro)} burden_scaled={own.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled)} prices_micro={prices}");
            }
            var conditions=string.Join(",",close.State.HumanEfficiency!.Records.Where(r=>r.Owner==owner).OrderBy(r=>r.Worker.Value).Select(r=>r.EfficiencyMicro));
            Console.WriteLine($"GA_ECON_CHAIN_CLOSE scenario={scenario} turn={close.State.Revision} owner={owner.Value} workers=3 farm_stock_micro={ChainStock(close,farm)} forest_stock_micro={ChainStock(close,forest)} quarry_stock_micro={ChainStock(close,quarry)} gross_scaled={report.Close.GrossScaled} freight_toll_scaled={report.Close.FreightAndTollScaled} burden_scaled={report.BookedMaintenanceScaled} operating_scaled={report.OperatingResultScaled} cash_scaled={report.Close.CashScaled} invest_total_scaled={report.Close.InvestmentTotalScaled} h_micro={conditions}");
        }
        Assert.Equal(U,ChainStock(chain,farm));
        Assert.Empty(provider.ReadInstalled(chain.State)!.Contributions);
        ObserveChain("three_goods_l1",chain,true);
        // Same earned three-worker opening. Compare upgrade against
        // continued L1 operation, charging the actual work and investment.
        Assert.True(chain.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(U));
        ulong upgradeId=checked(chain.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
        var upgradeWork=new FoundationProductiveWorkerAssignment(parent.Id,upgradeId);
        var upgraded=chain.Advance(productiveFunding:new[]{new SuefProductiveFundingOrder(owner,farm,U)},
            productiveConstruction:new[]{upgradeWork});
        var continued=chain.Advance();
        int upgradeCloses=1;
        while(!upgraded.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==upgradeId).IsActivated)
        {
            Assert.True(upgradeCloses<8);
            upgraded=upgraded.Advance(productiveConstruction:new[]{upgradeWork});
            continued=continued.Advance();
            upgradeCloses++;
        }
        Assert.Equal(2*U,ChainStock(upgraded,farm));
        Assert.Equal(upgraded.State.Revision,continued.State.Revision);
        var upgradeOpening=upgraded;
        var initialClaims=provider.ReadInstalled(upgradeOpening.State)!.Contributions.Where(r=>r.Target==farm).ToArray();
        Assert.Equal(new uint[]{1,2},initialClaims.Select(r=>r.Commodity.Value).OrderBy(v=>v).ToArray());
        Assert.All(initialClaims,r=>Assert.Equal(41_421UL,r.DemandMicro));
        for(int step=0;step<5;step++)
        {
            var prior=upgraded;
            // Explicit re-admission after construction: unlike the
            // earlier L2 wear gate, the farm actually operates.
            upgraded=step==0?upgraded.Advance(occupationOrders:allOrders):upgraded.Advance();
            continued=continued.Advance();
            if(step==0)Assert.Equal(upgraded.Hash,upgradeOpening.Advance(occupationOrders:allOrders).Hash);
            Assert.Equal(upgraded.State.Revision,continued.State.Revision);
            ObserveChain("l2_operation",upgraded,true);
            ObserveChain("l1_control",continued,true);
            Assert.Equal(U,ChainStock(continued,farm));
            Assert.Equal(2*U,upgraded.State.ProductiveInfrastructure.Read(farm).ActivatedCapitalMoneyMicro);
            var installed=provider.ReadInstalled(prior.State)!;
            var loss=provider.LossPolicy!;
            var materials=upgraded.Consequences.Sustainability!.Materials;
            var evidence=SuefCapitalLossAudit.ReadEvidence(installed,upgraded.State.Revision,materials,loss.Weights,loss.Inertia);
            var key=new SuefCapitalAssetKey(owner,farm,null,null);
            var before=prior.State.SuefCapitalTracking!.Read(key,2*U);
            var row=evidence.Assets.SingleOrDefault(a=>a.Asset.Target==farm);
            var response=row?.Response??SuefCapitalDegradationResponse.FromFulfillment(1,1);
            var expected= SuefCapitalDegradationResponse.Advance(before.SurvivingMoneyMicro,response,
                loss.Inertia,new(before.ResidualNumerator,prior.State.SuefCapitalTracking.ResidualDenominator));
            Assert.Equal(expected.SurvivingCapitalMicro,ChainStock(upgraded,farm));
            foreach(var material in materials.Where(m=>m.Asset.Target==farm))
                Console.WriteLine($"GA_ECON_CHAIN_MATERIAL turn={upgraded.State.Revision} item={material.Item.Value} need_micro={material.DemandMicro} fulfilled={material.FulfilledNumerator}/{material.Denominator}");
            Console.WriteLine($"GA_ECON_CHAIN_LOSS turn={upgraded.State.Revision} opening_micro={before.SurvivingMoneyMicro} loss_micro={expected.LostCapitalMicro} surviving_micro={expected.SurvivingCapitalMicro}");
        }
        var advancedReport=SuefOwnEconomicReading.Report(upgraded,owner);
        var baseReport=SuefOwnEconomicReading.Report(continued,owner);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(U),advancedReport.Close.InvestmentTotalScaled-baseReport.Close.InvestmentTotalScaled);
        Assert.Equal(chain.Hash,quarryReady.Advance(occupationOrders:allOrders).Hash);
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_CHAIN_COMPARE turn={upgraded.State.Revision} quarry_closes={quarryCloses} upgrade_closes={upgradeCloses} l2_cash_scaled={advancedReport.Close.CashScaled} l1_cash_scaled={baseReport.Close.CashScaled} l2_operating_scaled={advancedReport.OperatingResultScaled} l1_operating_scaled={baseReport.OperatingResultScaled} same_population=true earned=true replay=true");
    }

    [Fact]
    public void ExplicitPrimitiveBasketKeepsL1AndRestoresMaterialDependenceAboveL1()
    {
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true)
            .WithCurrentMaritimeLaw();
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic).PrepareConservedLakes();
        var primitive=SuefProgressiveInventoryDemand.Basic(U,U);
        var primitiveLoss=new SuefCapitalLossPreviewPolicy(
            primitive.Coefficients.Select(r=>(r.Source,r.Commodity))
                .Concat(primitive.Transitions.Select(r=>(r.Source,r.Commodity))).Distinct()
                .Select(r=>new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1UL)),
            rules.CapitalLossPolicy!.Inertia,applyExperimentalLoss:true);
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var primitiveConsumers=new SuefPreparedFaultConsumers(world,
            rules with {InventoryDemand=primitive,CapitalLossPolicy=primitiveLoss},100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        SuefRecomposedCalendarProvider Provider(SuefPreparedFaultConsumers prepared)=>new SuefRecomposedCalendarProvider(prepared,enableMaintenance:true,enableGrowth:true,
            naturalCollectionCandidate:true,laborCultivation:new(U,U/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
                {{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
            continuousTerritorialExperiment:true,humanConditionInertia:new FoundationHumanConditionResponse.Inertia(1,10),rootMaintenanceExperiment:true);
        var provider=Provider(consumers);
        var primitiveProvider=Provider(primitiveConsumers);
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var original=rules.Settlement.Demand;
        ulong originalTotal=original.Commodities.Aggregate(0UL,(s,i)=>checked(s+
            original.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,i)));
        Assert.Equal(10_100_000UL,originalTotal);
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var orders=genesis.Workers.Workers.Select(w=>{
            var tile=w.TacticalTileId!.Value;
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            return new SuefLocalOccupationOrder(w.Owner,w.Id,tile,PhysicalWorkerOccupation.Agriculture,crop);
        }).ToArray();


        var demand=Normalize(original,U,out var actual);
        Assert.Equal(999900UL,actual);
        var settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand,rules.Settlement.Cargo,rules.Settlement.TaxRates);
        SuefProvinceStationaryPublication Open(SuefRecomposedCalendarProvider p)
            =>SuefProvinceStationaryPublication.Publish(source.Fork(),time,p,settlement,policy,4096,
                hybridRegional:true,laborCultivation:ids);
        var control=Open(provider);
        var candidate=Open(primitiveProvider);
        Assert.NotEqual(control.Hash,candidate.Hash);
        Assert.Equal(candidate.Hash,Open(primitiveProvider).Hash);
        Assert.Equal(control.Finance.GrossScaled,candidate.Finance.GrossScaled);
        var worker=genesis.Workers.Workers.OrderBy(w=>w.Id.Value).First();
        var owner=worker.Owner;
        var farm=new FoundationProductiveTarget(worker.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture);
        ulong Stock(SuefProvinceStationaryPublication p)=>SuefCapitalRead.Productive(p.State,p.State.ProductiveInfrastructure.Read(farm));
        void Observe(string branch,SuefProvinceStationaryPublication p)
        {
            var report=SuefOwnEconomicReading.Report(p,owner);
            Assert.Equal(report.Close.CashScaled,p.Consequences.Sustainability!.Finances.Single(f=>f.Owner==owner).NetBalanceScaled);
            Assert.Equal(p.Finance.GrossScaled,p.Finance.FreightScaled+
                p.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
            var materials=p.Consequences.Sustainability!.Materials.Where(r=>r.Asset.Target==farm).ToArray();
            Console.WriteLine($"GA_ECON_PRIMITIVE_CLOSE branch={branch} turn={p.State.Revision} farm_stock_micro={Stock(p)} cash_scaled={report.Close.CashScaled} operating_scaled={report.OperatingResultScaled} capital_links={materials.Length} h_micro={p.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro}");
            foreach(var row in materials)
                Console.WriteLine($"GA_ECON_PRIMITIVE_LINK branch={branch} turn={p.State.Revision} item={row.Item.Value} need_micro={row.DemandMicro} fulfilled={row.FulfilledNumerator}/{row.Denominator}");
        }
        for(ulong turn=1;turn<=12;turn++)
        {
            if(turn==2){control=control.Advance(occupationOrders:orders);candidate=candidate.Advance(occupationOrders:orders);}
            else if(turn>2){control=control.Advance();candidate=candidate.Advance();}
            Assert.Equal(turn,candidate.State.Revision);
            Assert.Equal(U,Stock(candidate));
            Assert.Empty(primitiveProvider.ReadInstalled(candidate.State)!.Contributions);
            Assert.DoesNotContain(candidate.Consequences.Sustainability!.Materials,r=>r.Asset.Target.HasValue||r.Asset.Edge.HasValue);
            Observe("legacy_basket",control);
            Observe("primitive",candidate);
        }
        // Reuse actual earned capital, no grants or alteration to the
        // worker basket. Same loss law must respond above primitive stock.
        Assert.True(candidate.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(U));
        var opening=candidate;
        ulong id=checked(opening.State.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL);
        SuefProvinceStationaryPublication Upgrade()=>opening.Advance(
            productiveFunding:new[]{new SuefProductiveFundingOrder(owner,farm,U)},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(worker.Id,id)});
        var built=Upgrade();
        Assert.Equal(built.Hash,Upgrade().Hash);
        Assert.True(built.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==id).IsActivated);
        Assert.Equal(2*U,Stock(built));
        var installed=primitiveProvider.ReadInstalled(built.State)!;
        var needs=installed.Contributions.Where(r=>r.Target==farm).OrderBy(r=>r.Commodity.Value).ToArray();
        Assert.Equal(new uint[]{1,2},needs.Select(r=>r.Commodity.Value).ToArray());
        Assert.All(needs,r=>{Assert.Equal(2*U,r.InstalledMoneyMicro);Assert.Equal(41_421UL,r.DemandMicro);});
        var operated=built.Advance();
        Assert.Equal(operated.Hash,built.Advance().Hash);
        var materials=operated.Consequences.Sustainability!.Materials.Where(r=>r.Asset.Target==farm).ToArray();
        Assert.Equal(2,materials.Length);
        Assert.All(materials,r=>Assert.Equal(BigInteger.Zero,r.FulfilledNumerator));
        Assert.Equal(1_800_000UL,Stock(operated));
        Assert.Equal(2*U,operated.State.ProductiveInfrastructure.Read(farm).ActivatedCapitalMoneyMicro);
        Observe("primitive_upgrade",operated);
        Assert.Same(genesis,source.Current);
        Console.WriteLine("GA_ECON_PRIMITIVE_GATE l1_empty=true l2_positive=true l2_loss_money_micro=200000 replay=true");
    }
}
