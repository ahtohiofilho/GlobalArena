using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPaidPrimaryEntryTests
{
    [Theory]
    [InlineData(1U)]
    [InlineData(2U)]
    public void EarnedMoneyAndActualWorkEstablishNonAgriculturalSpecialization(uint commodity)
    {
        const ulong u=1_000_000UL,seed=104729UL;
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
        var agricultural=rb.CreateLadder(2,4,1,2);
        var paid=rb.CreateLadder(2,4,1,2);
        var item=new CommodityId(commodity);
        var role=commodity==1U?PhysicalWorkerOccupation.Forestry:PhysicalWorkerOccupation.Mining;
        var activity=commodity==1U?FoundationProductiveActivity.Forestry:FoundationProductiveActivity.Mining;
        var catalog=new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),paid},{new CommodityId(2U),paid}};
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(agricultural.Levels[0],u/2),agriculturalLadder:agricultural,paidPrimaryLadders:catalog);
        catalog.Clear(); // provider owns an immutable snapshot
        Assert.Equal(2,provider.PaidPrimaryLadders.Count);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        Assert.Empty(SuefProductiveInfrastructureAdmission.CapitalizedTiles(genesis));
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var choices=genesis.Workers.Workers.SelectMany(w=>
        {
            var origin=w.TacticalTileId!.Value;
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
            return scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue)
                .Select(t=>(Worker:w,Node:t,Travel:time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(origin,t)!.Value)),
                    Natural:provider.Primary.Quote(t,role,item).WholeTurnOutput,
                    Food:provider.Primary.Crops.Values.Max(c=>provider.Primary.Quote(t,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)))
                .Where(t=>t.Travel<u&&t.Natural>0UL&&t.Food>0UL);
        }).OrderByDescending(t=>t.Natural).ThenBy(t=>t.Worker.Id.Value).ThenBy(t=>t.Node.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(choices);
        var opening=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        Assert.Equal(ids.Length,SuefProductiveInfrastructureAdmission.CapitalizedTiles(opening.State).Count);
        ulong money=paid.Levels[0];
        var debit=GlobalArenaMoneyScale.FromMoneyMicro(money);
        // Require twice the initial fee in actual savings before the
        // relocation; the margin is a laboratory choice, not admission.
        while(opening.State.Revision<20UL&&!choices.Any(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled>=2*debit))
            opening=opening.Advance();
        var site=choices.First(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled>=2*debit);
        var worker=site.Worker;var owner=worker.Owner;
        var target=new FoundationProductiveTarget(site.Node,activity);
        var quote=provider.QuotePaidPrimaryUpgrade(opening.State,owner,target)!;
        Assert.Equal(0,quote.CurrentLevel);Assert.Equal(1,quote.NextLevel);Assert.Equal(money,quote.AdditionalMoneyMicro);
        var order=new SuefProductiveFundingOrder(owner,target,money);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(productiveFunding:new[]{order with {MoneyMicro=money-1UL}}));
        var step=new SuefFounderStep(owner,worker.Id,worker.TacticalTileId!.Value,site.Node);
        // Reserve from opening cash, then actually arrive at virgin site.
        var pending=opening.Advance(new[]{step},productiveFunding:new[]{order});
        Assert.Equal(pending.Hash,opening.Advance(new[]{step},productiveFunding:new[]{order}).Hash);
        var project=Assert.Single(pending.State.ProductiveInfrastructure.Projects,p=>p.Target==target);
        Assert.False(project.IsActivated);Assert.Equal(money,project.FundedMoneyMicro);Assert.Equal(0UL,project.LaborCapitalMoneyMicro);
        Assert.DoesNotContain(site.Node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(pending.State));
        Assert.Contains(worker.TacticalTileId!.Value,SuefProductiveInfrastructureAdmission.CapitalizedTiles(pending.State));
        Assert.Equal(debit,pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Null(pending.Specialization.Read(site.Node));
        Assert.Null(provider.QuotePaidPrimaryUpgrade(pending.State,owner,target));
        Assert.Throws<InvalidOperationException>(()=>pending.Advance(productiveFunding:new[]{order}));
        var assignment=new FoundationProductiveWorkerAssignment(worker.Id,project.Id);
        var work=SuefPhysicalCalendar.EvaluateRecomposed(pending.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,pending,productiveConstruction:new[]{assignment});
        Assert.Equal(project.RequiredWorkMicro,(ulong)Assert.Single(work.Timeline,s=>s.ProductiveProjectId==project.Id).DurationMicro);
        Assert.DoesNotContain(work.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        Assert.Contains(work.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.DoesNotContain(site.Node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(work.Beginning));
        var built=pending.Advance(productiveConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(productiveConstruction:new[]{assignment}).Hash);
        Assert.True(Assert.Single(built.State.ProductiveInfrastructure.Projects,p=>p.Target==target).IsActivated);
        Assert.Contains(site.Node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(built.State));
        Assert.DoesNotContain(site.Node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(pending.State));
        Assert.Null(built.Specialization.Read(site.Node));
        var foreign=built.State.Civilizations.Civilizations.First(o=>o!=owner);
        Assert.Null(provider.QuotePaidPrimaryUpgrade(built.State,foreign,target));
        Assert.Equal(paid.Levels[1]-money,provider.QuotePaidPrimaryUpgrade(built.State,owner,target)!.AdditionalMoneyMicro);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(built.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,built);
        Assert.DoesNotContain(physical.NaturalCollection,r=>r.Worker==worker.Id);
        var goods=Assert.Single(physical.Calendar.Production,r=>r.Worker==worker.Id);
        Assert.Equal(item,goods.Commodity);Assert.True(goods.ProducedMicro>0UL);
        var operated=built.Advance();
        Assert.Equal(operated.Hash,built.Advance().Hash);
        Assert.Equal(item,operated.Specialization.Read(site.Node)!.Item);
        Assert.Equal(debit,operated.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(operated.Finance.GrossScaled,operated.Finance.FreightScaled+
            operated.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Equal(operated.Hash,new CanonicalWorldStateHasher().Compute(operated.State));
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_CAPITAL04C seed={seed} item={commodity} reserve_turn={pending.State.Revision} operated_turn={operated.State.Revision} paid={money} work={project.RequiredWorkMicro} natural={site.Natural} output={goods.ProducedMicro} surviving={SuefCapitalRead.Productive(operated.State,operated.State.ProductiveInfrastructure.Read(target))} replay=true");
    }
}
