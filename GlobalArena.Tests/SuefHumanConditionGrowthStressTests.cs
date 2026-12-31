using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Reproduce the manual geography and the reported investment pattern,
// not a byte-for-byte replay of unrecorded human commands. Prepare the
// planet once, hold all laws except the human response fixed.
public sealed class SuefHumanConditionGrowthStressTests
{
    [Fact]
    public void ManualG96SeedComparesImmediateAndGradualNutritionThroughSecondWorker()
    {
        const ulong seed=920218352UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,7,true,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,true,manualRoster:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true};
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var aquatic=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,aquatic,100,100,true).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var profile=SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Seeded,seed);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro,profile);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition,
            mandatoryWarRing:true,unassignedFounders:true);
        var opening=source.Current;
        var hash=new CanonicalWorldStateHasher().Compute(opening);
        var owner=config.Human;
        var parent=opening.Workers.Workers.Single(w=>w.Owner==owner);
        var node=parent.TacticalTileId!.Value;
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var inertia=new FoundationHumanConditionResponse.Inertia(1,10);
        var birthPrice=GlobalArenaMoneyScale.FromMoneyMicro(rules.Growth.InitialMoneyMicro);
        var buildPrice=GlobalArenaMoneyScale.FromMoneyMicro(u);
        const int horizon=24;
        var ends=new List<(int? Birth,int? Fundable,BigInteger Cash,WorldStateHash Hash)>();
        SuefNutritionReading? initialDiet=null;
        BigInteger initialGross=0;
        foreach(bool gradual in new[]{false,true})
        {
            string arm=gradual?"gradual":"immediate";
            var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,enableGrowth:true,
                naturalCollectionCandidate:true,laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
                paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{
                    {new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
                passiveExploration:true,explicitProductionAdmission:true,wildConstructionCollection:true,wildTravelCollection:true,
                continuousTerritorialExperiment:true,humanConditionInertia:gradual?inertia:null);
            var current=SuefProvinceStationaryPublication.Publish(source.Fork(),time,provider,rules.Settlement,policy,4096,
                hybridRegional:true,laborCultivation:new[]{parent.Id});
            var firstDiet=current.Consequences.Consumption.Nutrition!;
            if(initialDiet is null){initialDiet=firstDiet;initialGross=current.Finance.GrossScaled;}
            else
            {
                Assert.Equal(initialDiet.Intake.ToArray(),firstDiet.Intake.ToArray());
                Assert.Equal(initialGross,current.Finance.GrossScaled);
            }
            var crop=provider.Primary.Crops.Values.OrderByDescending(c=>provider.Primary.Quote(node,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
                .ThenBy(c=>c.Value).First();
            int? birth=null,fundable=null;
            for(int turn=1;turn<=horizon;turn++)
            {
                Assert.Equal((ulong)turn,current.State.Revision);
                var own=current.State.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
                var ledger=current.State.HumanEfficiency!;
                var cash=current.State.Treasury.Get(owner).CashScaled;
                var account=SuefOwnEconomicReading.Report(current,owner);
                Assert.All(own,w=>Assert.Equal(node,w.TacticalTileId!.Value));
                Assert.Equal(birth.HasValue?2:1,own.Length);
                Assert.Equal(u,current.State.ProductiveInfrastructure.Read(farm).ActivatedCapitalMoneyMicro);
                Assert.Single(current.State.ProductiveInfrastructure.Projects.Where(p=>p.Investor==owner));
                if(birth.HasValue&&fundable is null&&cash>=buildPrice)fundable=turn;
                var h=own.Select(w=>ledger.ReadProductionEfficiency(w,current.State.Treasury.LastSettledEconomicCycleOrdinal)).ToArray();
                var food=current.Consequences.Consumption.Nutrition!.Intake.Where(r=>own.Any(w=>w.Id==r.Worker))
                    .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ConsumedMicro);
                var sold=account.Sales.SingleOrDefault(r=>r.Commodity==crop)?.SoldMicro??BigInteger.Zero;
                Console.WriteLine($"GA_SUSTAINABILITY02_TURN arm={arm} turn={turn} population={own.Length} cash={cash} operating={account.OperatingResultScaled} crop_sold={sold} food={food} h_parent={h[0]} h_child={(h.Length==2?h[1].ToString():"none")}");
                if(turn==horizon)break;
                // Same simple policy in both arms. Buy once no earlier
                // than closing turn 7, only if actual pre-sale cash can
                // pay. Put the child in the existing crop next turn.
                bool buy=!birth.HasValue&&turn>=7&&cash>=birthPrice;
                var orders=own.Where(w=>w.Activity!=PhysicalWorkerActivity.Producing).Select(w=>
                    new SuefLocalOccupationOrder(owner,w.Id,node,PhysicalWorkerOccupation.Agriculture,crop)).ToArray();
                var next=current.Advance(occupationOrders:orders,
                    growthOrders:buy?new[]{new SuefGrowthPurchaseOrder(owner,1UL)}:null);
                if(buy)
                {
                    birth=turn+1;
                    var child=next.State.Workers.Workers.Single(w=>w.Owner==owner&&w.Id!=parent.Id);
                    Assert.Equal(node,child.TacticalTileId!.Value);
                    Assert.Equal(birthPrice,next.State.Treasury.Get(owner).TotalDemographicPurchaseDebitsScaled);
                    Assert.Equal(next.State.HumanEfficiency!.Records.Single(r=>r.Worker==parent.Id).EfficiencyMicro,
                        next.State.HumanEfficiency.ReadProductionEfficiency(child,next.State.Treasury.LastSettledEconomicCycleOrdinal));
                }
                var report=next.Consequences.Consumption.Nutrition!;
                foreach(var worker in own)
                {
                    var target=FoundationRootNutritionFixedPoint.Evaluate(u,report.Intake.Where(r=>r.Worker==worker.Id)
                        .Select(r=>new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,ledger.SubsistenceMicroPerWholeGood)),
                        ledger.BetaNumerator,ledger.BetaDenominator).EfficiencyMicro;
                    var prior=ledger.ReadProductionEfficiency(worker,current.State.Treasury.LastSettledEconomicCycleOrdinal);
                    Assert.Equal(gradual?FoundationHumanConditionResponse.Advance(prior,target,inertia):target,
                        next.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro);
                }
                Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
                current=next;
            }
            ends.Add((birth,fundable,current.State.Treasury.Get(owner).CashScaled,current.Hash));
            Console.WriteLine($"GA_SUSTAINABILITY02_ARM arm={arm} birth={birth?.ToString()??"none"} fundable={fundable?.ToString()??"none"} cash={ends[^1].Cash}");
        }
        Assert.Equal(hash,new CanonicalWorldStateHasher().Compute(source.Current));
        Assert.NotEqual(ends[0].Hash,ends[1].Hash);
        // No preferred trajectory, artificial liquidity, or expected
        // winner. A blocked purchase/installation is a diagnostic.
        Console.WriteLine($"GA_SUSTAINABILITY02_PASS seed={seed} tiles={world.Topology.Cells.Count} owner={owner.Value} tile={node.FineStrategicCellId.Value} manual_tile_match={node.FineStrategicCellId.Value==29758} horizon={horizon} same_policy=true same_genesis=true readonly=true");
    }
}
