using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSettledGroundCapitalAuditTests
{
    [Fact]
    public void ComparePaidRoadAndNaturalCrossingUsingActualHybridReceipts()
    {
        const ulong u=1_000_000UL;
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var genesis=source.Current;
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        ulong maximumMoney=rb.CreateLadder(2,4,1,4).Levels[0];
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(rb.CreateLadder(2,4,1,2).Levels[0],u/2));
        var ground=consumers.CreateGroundCoast();
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var opening=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        // Use a real founder with earned savings. The original source
        // remains unmodified; no artificial cash, workforce or territory.
        var worker=genesis.Workers.Workers.OrderBy(w=>w.Id.Value).First();
        var owner=worker.Owner;var origin=worker.TacticalTileId!.Value;
        var maximumDebit=GlobalArenaMoneyScale.FromMoneyMicro(maximumMoney);
        while(opening.State.Revision<20UL&&opening.State.Treasury.Get(owner).CashScaled<maximumDebit)
            opening=opening.Advance();
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=maximumDebit);
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var choices=scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue)
            .Select(t=>(Tile:t,Edge:scout.KnownLandEdgeAt(origin,t)!.Value,
                Yield:provider.Primary.Crops.Values.Max(c=>provider.Primary.Quote(t,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)))
            .Where(r=>r.Yield>0UL&&provider.Logistics.HasFinanceableEdge(r.Edge)&&
                time.DurationPhysicalMicro(provider.GroundEffort(r.Edge))<u)
            .OrderBy(r=>r.Yield).ThenBy(r=>r.Tile.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(choices);

        // Natural control spends the same two closes waiting, instead
        // of reserving and building a road. Select a real used crossing,
        // not an invented freight load. This is conditional on traffic,
        // not an unbiased estimate of road use across the planet.
        var controlOpening=opening.Advance().Advance();
        ulong Cargo(SuefProvinceStationaryPublication close,SuefTradeTraversal key)
            =>close.State.Civilizations.Civilizations.SelectMany(o=>close.ReadPlayerTradeLoads(o))
                .Where(r=>r.Traversal==key).Aggregate(0UL,(sum,r)=>checked(sum+r.CargoMicro));
        SuefProvinceStationaryPublication? control=null;
        SuefFounderStep? step=null;
        PhysicalTacticalEdgeId edge=default;
        SuefTradeTraversal traversal=default;
        foreach(var choice in choices)
        {
            var move=new SuefFounderStep(owner,worker.Id,origin,choice.Tile);
            var trial=controlOpening.Advance(new[]{move});
            var key=SuefTradeTraversal.Canonical(FoundationMixedLocation.Ground(origin.FineStrategicCellId),
                FoundationMixedLocation.Ground(choice.Tile.FineStrategicCellId),FoundationMixedFreightLinkKind.Ground);
            if(Cargo(trial,key)==0UL)continue;
            control=trial;step=move;edge=choice.Edge;traversal=key;break;
        }
        Assert.NotNull(control);Assert.NotNull(step);
        var selected=step??throw new InvalidOperationException("No receipt-backed control movement selected.");
        var naturalClose=control!;
        var row=ground.NaturalStock(edge);
        ulong k=row.NaturalConstructionCostMoneyMicro!.Value;
        // Same actual opening, crossing, worker, waiting time and move
        // for every price. Compare normalized and RB-denominated scales
        // without equating the technical reference to a canonical fee.
        var prices=new[]{(Label:"k",Money:k),(Label:"4k",Money:checked(4UL*k)),
            (Label:"16k",Money:checked(16UL*k)),(Label:"64k",Money:checked(64UL*k)),
            (Label:"rb_over_64",Money:rb.CreateLadder(2,4,1,64).Levels[0]),
            (Label:"quarter_rb",Money:maximumMoney)};
        var naturalTail=naturalClose;
        BigInteger naturalFreight=naturalClose.Finance.FreightScaled;
        ulong naturalCargo=Cargo(naturalClose,traversal);
        for(int t=0;t<4;t++)
        {
            naturalTail=naturalTail.Advance();
            naturalFreight+=naturalTail.Finance.FreightScaled;
            naturalCargo=checked(naturalCargo+Cargo(naturalTail,traversal));
        }
        foreach(var scale in prices)
        {
            ulong money=scale.Money;
            var debit=GlobalArenaMoneyScale.FromMoneyMicro(money);
            Assert.True(opening.State.Treasury.Get(owner).CashScaled>=debit);
            var order=new SuefEdgeFundingOrder(owner,edge,money);
            var pending=opening.Advance(edgeFunding:new[]{order});
            var project=Assert.Single(pending.State.Constructions.Projects);
            Assert.False(project.IsActivated);
            Assert.Equal(debit,pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
            var built=pending.Advance(edgeConstruction:new[]{assignment});
            Assert.Equal(built.Hash,pending.Advance(edgeConstruction:new[]{assignment}).Hash);
            Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
            Assert.Equal(controlOpening.State.Revision,built.State.Revision);
            var stock=built.State.SuefCapitalTracking!.Read(new SuefCapitalAssetKey(owner,null,edge,null),money);
            Assert.Equal(money,stock.SurvivingMoneyMicro);
            var improved=built.Advance(new[]{selected});
            Assert.Equal(improved.Hash,built.Advance(new[]{selected}).Hash);
            Assert.Equal(naturalClose.Hash,controlOpening.Advance(new[]{selected}).Hash);
            Assert.Equal(naturalClose.State.Revision,improved.State.Revision);
            Assert.Equal(debit,improved.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Equal(BigInteger.Zero,naturalClose.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Equal(selected.Target,improved.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
            Assert.Equal(selected.Target,naturalClose.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
            var naturalProfile=SuefPreparedLandFreight.GroundProfile(row,rules.Logistics.Sensitivity.GroundMicro);
            var installedProfile=SuefPreparedLandFreight.GroundProfile(row with {OwnershipKind=PhysicalTransportOwnershipKind.Owned,
                InfrastructureOwner=owner,CommittedInvestmentMoneyMicro=stock.SurvivingMoneyMicro},rules.Logistics.Sensitivity.GroundMicro);
            Assert.True(installedProfile.ForwardFreeHalfMicro<naturalProfile.ForwardFreeHalfMicro);
            var resource=naturalProfile.Resource;
            ulong oldLoad=Cargo(naturalClose,traversal),newLoad=Cargo(improved,traversal);
            Assert.True(oldLoad>0UL);
            FoundationLogisticsResourceQuote Quote(FoundationLogisticsResourceProfile profile,ulong load)
                =>FoundationLogisticsResourceCongestionPreview.Next(new[]{profile},
                    new[]{new FoundationLogisticsResourceLoad(profile.Resource,load)},1U).Single();
            var naturalTarget=Quote(naturalProfile,oldLoad);
            var sameLoadTarget=Quote(installedProfile,oldLoad);
            var installedTarget=Quote(installedProfile,newLoad);
            Assert.True(sameLoadTarget.ForwardNextRateHalfMicro<naturalTarget.ForwardNextRateHalfMicro);
            // Verify shared lagged congestion memory against the actual
            // receipt-backed load; no reset on investment and no load cap.
            void Verify(SuefProvinceStationaryPublication prior,SuefProvinceStationaryPublication close,
                FoundationLogisticsResourceProfile profile,ulong cargo)
            {
                ulong previous=prior.History.ReadExactSurcharges().GetValueOrDefault(resource).Forward.ToUInt64();
                ulong expected=FoundationCapitalSensitiveCongestionPreview.NextSurcharge(profile.ForwardFreeHalfMicro,previous,cargo,
                    Quote(profile,cargo).EffectiveReferenceCargoMicro,profile.PrimitiveSensitivityMicro,policy.CongestionRelaxation,
                    profile.ActivatedCapitalMoneyMicro,profile.ReferenceConstructionMoneyMicro);
                Assert.Equal(expected,close.History.ReadExactSurcharges().GetValueOrDefault(resource).Forward.ToUInt64());
                Assert.Equal(close.Finance.GrossScaled,close.Finance.FreightScaled+
                    close.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.TotalScaled));
                Assert.Equal(close.Hash,new CanonicalWorldStateHasher().Compute(close.State));
            }
            Verify(controlOpening,naturalClose,naturalProfile,oldLoad);
            Verify(built,improved,installedProfile,newLoad);
            Assert.Same(genesis,source.Current);
            if(scale.Label=="quarter_rb")
            Console.WriteLine($"GA_ECON_CAPITAL04B2 seed={seed} cycle={improved.State.Revision} rb={rb.RevenueMicro} investment={money} work={project.RequiredWorkMicro} edge={edge.FineStrategicEdgeId.Value} k={row.NaturalConstructionCostMoneyMicro} old_load={oldLoad} new_load={newLoad} old_capacity={naturalTarget.EffectiveReferenceCargoMicro} new_capacity={installedTarget.EffectiveReferenceCargoMicro} old_free={naturalProfile.ForwardFreeHalfMicro} new_free={installedProfile.ForwardFreeHalfMicro} old_target={naturalTarget.ForwardNextRateHalfMicro} same_load_target={sameLoadTarget.ForwardNextRateHalfMicro} new_target={installedTarget.ForwardNextRateHalfMicro} natural_total_freight={naturalClose.Finance.FreightScaled} improved_total_freight={improved.Finance.FreightScaled} natural_cash={naturalClose.State.Treasury.Get(owner).CashScaled} improved_cash={improved.State.Treasury.Get(owner).CashScaled} replay=true");
            // A cheap installation can also imply a tiny work duration and
            // a tiny maintenance basket. Observe those consequences, rather
            // than imposing a preferred rate reduction or return.
            var tail=improved;
            BigInteger freight=improved.Finance.FreightScaled;
            ulong cargoSum=newLoad;
            var initialH=improved.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro;
            for(int t=0;t<4;t++)
            {
                var next=tail.Advance();
                Assert.Equal(next.Finance.GrossScaled,next.Finance.FreightScaled+
                    next.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.TotalScaled));
                Assert.Equal(debit,next.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
                var remaining=next.State.SuefCapitalTracking!.Read(new SuefCapitalAssetKey(owner,null,edge,null),money);
                Assert.Equal(money,remaining.SurvivingMoneyMicro+remaining.CumulativeLossMoneyMicro);
                freight+=next.Finance.FreightScaled;
                cargoSum=checked(cargoSum+Cargo(next,traversal));
                if(t==3)Assert.Equal(next.Hash,tail.Advance().Hash);
                tail=next;
            }
            Assert.Equal(naturalTail.State.Revision,tail.State.Revision);
            Assert.Equal(tail.Hash,new CanonicalWorldStateHasher().Compute(tail.State));
            var final=tail.State.SuefCapitalTracking!.Read(new SuefCapitalAssetKey(owner,null,edge,null),money);
            var finalH=tail.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro;
            var controlH=naturalTail.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro;
            var claims=tail.Consequences.Consumption.Maintenance!.Buckets.SelectMany(b=>b.Shares)
                .Where(a=>a.Asset.Edge==edge&&a.Asset.Owner==owner).ToArray();
            ulong maintenance=claims.Aggregate(0UL,(sum,a)=>checked(sum+a.Asset.DemandMicro));
            Console.WriteLine($"GA_ECON_CAPITAL05B_ROAD seed={seed} case={scale.Label} edge={edge.FineStrategicEdgeId.Value} rb={rb.RevenueMicro} k={k} paid={money} work={project.RequiredWorkMicro} old_free={naturalProfile.ForwardFreeHalfMicro} free={installedProfile.ForwardFreeHalfMicro} capacity={installedTarget.EffectiveReferenceCargoMicro} load_first={newLoad} control_load_first={oldLoad} same_load_target={sameLoadTarget.ForwardNextRateHalfMicro} horizon={tail.State.Revision} cargo_total={cargoSum} control_cargo_total={naturalCargo} freight_total={freight} control_freight_total={naturalFreight} cash={tail.State.Treasury.Get(owner).CashScaled} control_cash={naturalTail.State.Treasury.Get(owner).CashScaled} h_first={initialH} h_final={finalH} control_h_final={controlH} surviving={final.SurvivingMoneyMicro} loss={final.CumulativeLossMoneyMicro} maintenance_demand={maintenance} replay=true");
        }
        Assert.Same(genesis,source.Current);
    }
}
