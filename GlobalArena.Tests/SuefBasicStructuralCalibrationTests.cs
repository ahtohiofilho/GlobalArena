using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefBasicStructuralCalibrationTests
{
    [Fact]
    public void FixedPriceAndTechnicalReferenceReachActualConstruction()
    {
        const ulong u=1_000_000UL;
        const ulong seed=104729UL;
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
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        const ulong maximumMoney=u;
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        Assert.Equal(new[]{u,2*u,4*u,8*u},ladder.Levels.ToArray());
        // Preserve the half-turn laboratory genesis duration; paid
        // construction retains the existing one-money-per-work rate.
        var provider=SuefBasicStructuralCalibration.CreateProvider(consumers,4,u/2);
        Assert.Equal(u,provider.LaborCultivation!.NominalCapitalMicro);
        Assert.Equal(u,provider.AgriculturalLadder!.Levels[0]);
        Assert.Equal(u,provider.GroundLadder!.Levels[0]);
        Assert.Equal(u,provider.PaidPrimaryLadders[new CommodityId(1U)].Levels[0]);
        Assert.Equal(u,provider.PaidPrimaryLadders[new CommodityId(2U)].Levels[0]);
        Assert.Equal(2,provider.PaidPrimaryLadders.Count);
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
        while(opening.State.Revision<40UL&&opening.State.Treasury.Get(owner).CashScaled<maximumDebit)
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

        var edge=choices[0].Edge;
        var row=ground.NaturalStock(edge);
        Assert.Equal(u,row.NaturalConstructionCostMoneyMicro!.Value);
        Assert.All(consumers.Logistics.Quotes.Where(q=>q.GroundEffort.HasValue),q=>Assert.Equal(u,q.Capital));
        Assert.All(consumers.Logistics.Quotes.Where(q=>!q.GroundEffort.HasValue),
            q=>Assert.Equal(rules.Logistics.Construction.CoastBaseCostMoneyMicro,q.Capital));
        var natural=SuefPreparedLandFreight.GroundProfile(row,rules.Logistics.Sensitivity.GroundMicro);
        var full=SuefPreparedLandFreight.GroundProfile(row with {OwnershipKind=PhysicalTransportOwnershipKind.Owned,
            InfrastructureOwner=owner,CommittedInvestmentMoneyMicro=u},rules.Logistics.Sensitivity.GroundMicro);
        var free=FoundationLogisticsResourceCongestionPreview.Next(new[]{full},
            new[]{new FoundationLogisticsResourceLoad(full.Resource,0UL)},1U).Single();
        Assert.Equal(1_414_213UL,free.EffectiveReferenceCargoMicro);
        Assert.Equal(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(row.FreePhysicalCostMicroPerWholeCargoUnit,u,u),
            full.ForwardFreeHalfMicro);
        Assert.InRange((decimal)full.ForwardFreeHalfMicro/natural.ForwardFreeHalfMicro,0.70709m,0.70712m);
        var first=provider.QuoteGroundUpgrade(opening.State,owner,edge)!;
        Assert.Equal(u,first.AdditionalMoneyMicro);
        var order=new SuefEdgeFundingOrder(owner,edge,u);
        var pending=opening.Advance(edgeFunding:new[]{order});
        Assert.Equal(pending.Hash,opening.Advance(edgeFunding:new[]{order}).Hash);
        var project=Assert.Single(pending.State.Constructions.Projects);
        Assert.Equal(u,project.FundedMoneyMicro);Assert.Equal(u,project.RequiredWorkMicro);
        Assert.Null(provider.QuoteGroundUpgrade(pending.State,owner,edge));
        var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(pending.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,pending,edgeConstruction:new[]{assignment});
        Assert.Equal(u,physical.Timeline.Where(t=>t.Worker==worker.Id).Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro)));
        Assert.DoesNotContain(physical.Timeline,t=>t.Worker==worker.Id&&t.Activity==PhysicalWorkerActivity.Producing);
        Assert.DoesNotContain(physical.NaturalCollection,t=>t.Worker==worker.Id);
        var built=pending.Advance(edgeConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(edgeConstruction:new[]{assignment}).Hash);
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        var key=new SuefCapitalAssetKey(owner,null,edge,null);
        Assert.Equal(u,built.State.SuefCapitalTracking!.Read(key,u).SurvivingMoneyMicro);
        Assert.Equal(u,provider.QuoteGroundUpgrade(built.State,owner,edge)!.AdditionalMoneyMicro);
        Assert.Equal(maximumDebit,built.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(built.Hash,new CanonicalWorldStateHasher().Compute(built.State));
        Assert.Same(genesis,source.Current);
        // Root candidate on real accepted opening stock, no market replay
        // with substituted receipts. Pending road is excluded, completed
        // road is apportioned to both endpoints. At L1 and below root
        // exposure is identical to the original physical maintenance.
        foreach(var snapshot in new[]{pending,built})
        {
            var oldDemand=provider.ReadInstalled(snapshot.State)!;
            var rootDemand=SuefInstalledDemand.AuditRootRecomposed(snapshot.State,provider);
            Assert.Equal(oldDemand.Demand.ToArray(),rootDemand.Demand.ToArray());
            Assert.Equal(oldDemand.Contributions.Select(c=>c with {Numerator=0}).ToArray(),
                rootDemand.Contributions.Select(c=>c with {Numerator=0}).ToArray());
            Assert.Equal(snapshot.Hash,new CanonicalWorldStateHasher().Compute(snapshot.State));
        }
        var rootBuilt=SuefInstalledDemand.AuditRootRecomposed(built.State,provider);
        var roadClaims=rootBuilt.Contributions.Where(c=>c.Edge==edge).ToArray();
        Assert.NotEmpty(roadClaims);
        Assert.All(roadClaims,c=>Assert.Equal(u,c.InstalledMoneyMicro));
        foreach(var group in roadClaims.GroupBy(c=>c.Commodity))
        {
            Assert.Equal(2,group.Count());
            Assert.Equal(2,group.Select(c=>c.Node).Distinct().Count());
            Assert.Single(group.Select(c=>c.Numerator).Distinct());
        }
        Assert.DoesNotContain(SuefInstalledDemand.AuditRootRecomposed(pending.State,provider).Contributions,c=>c.Edge==edge);
        Console.WriteLine($"GA_ECON_ROOT_OPENING road={edge.FineStrategicEdgeId.Value} claims={roadClaims.Length} pending_excluded=true l1_parity=true hash_unchanged=true");
        var h=built.State.HumanEfficiency!.Records.Single(r=>r.Worker==worker.Id).EfficiencyMicro;
        Console.WriteLine($"GA_ECON_CAPITAL06 seed={seed} rb_measured={rb.RevenueMicro} reference={u} k={row.NaturalConstructionCostMoneyMicro} edge={edge.FineStrategicEdgeId.Value} reserve_turn={pending.State.Revision} built_turn={built.State.Revision} paid={project.FundedMoneyMicro} work={project.RequiredWorkMicro} natural_free={natural.ForwardFreeHalfMicro} installed_free={full.ForwardFreeHalfMicro} capacity={free.EffectiveReferenceCargoMicro} h_close={h} replay=true");
    }
}
