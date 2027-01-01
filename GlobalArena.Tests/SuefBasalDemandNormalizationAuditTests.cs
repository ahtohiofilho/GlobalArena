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
}
