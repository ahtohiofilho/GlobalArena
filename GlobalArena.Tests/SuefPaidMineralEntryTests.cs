using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPaidMineralEntryTests
{
    [Fact]
    public void EarnedMoneyAndActualWorkEstablishTypedMineOnRealDeposit()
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
        var paid=rb.CreateLadder(2,4,1,4);
        const PhysicalWorkerOccupation role=PhysicalWorkerOccupation.Mining;
        var catalog=FoundationMineralCommodityCatalog.Commodities.ToDictionary(c=>c,_=>paid);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(agricultural.Levels[0],u/2),agriculturalLadder:agricultural,paidPrimaryLadders:catalog);
        catalog.Clear(); // provider owns an immutable snapshot
        Assert.Equal(FoundationMineralCommodityCatalog.Commodities.Count,provider.PaidPrimaryLadders.Count);
        var minerals=provider.Primary.Minerals??throw new InvalidOperationException("Expected actual bound mineral field.");
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var ids=genesis.Workers.Workers.Select(w=>w.Id).ToArray();
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        // Detached laboratory site selection, not prospecting or AI.
        // Search up to three actual adjacent food-positive land moves.
        IEnumerable<PhysicalTacticalTileId[]> Paths(PhysicalTacticalTileId origin)
        {
            var visited=new HashSet<PhysicalTacticalTileId>{origin};
            var queue=new Queue<PhysicalTacticalTileId[]>();
            queue.Enqueue(new[]{origin});
            while(queue.Count>0)
            {
                var path=queue.Dequeue();
                if(path.Length==4)continue;
                var at=path[^1];
                var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,at);
                foreach(var next in scout.KnownTiles.OrderBy(t=>t.FineStrategicCellId.Value))
                {
                    if(visited.Contains(next)||occupied.Contains(next)||
                        scout.KnownLandEdgeAt(at,next) is not { } edge||
                        time.DurationPhysicalMicro(provider.GroundEffort(edge))>=u||
                        !provider.Primary.Crops.Values.Any(c=>provider.Primary.Quote(next,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>0UL))
                        continue;
                    visited.Add(next);
                    var route=path.Append(next).ToArray();
                    yield return route;
                    queue.Enqueue(route);
                }
            }
        }
        var choices=genesis.Workers.Workers.SelectMany(w=>Paths(w.TacticalTileId!.Value).SelectMany(path=>
            FoundationMineralCommodityCatalog.Minerals.Select(mineral=>(Worker:w,Path:path,Mineral:mineral,
                Natural:minerals.Quote(path[^1],mineral).WholeTurnOutput,
                Area:minerals.Terrestrial(path[^1],mineral).AreaPico))))
            .Where(c=>c.Area>0L&&c.Natural>0UL)
            .OrderBy(c=>c.Path.Length).ThenByDescending(c=>c.Natural)
            .ThenBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Path[^1].FineStrategicCellId.Value).ThenBy(c=>c.Mineral).ToArray();
        Assert.NotEmpty(choices);
        var opening=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        ulong money=paid.Levels[0];
        var debit=GlobalArenaMoneyScale.FromMoneyMicro(money);
        // Savings buffer is a fixture choice, not admission policy.
        while(opening.State.Revision<20UL&&!choices.Any(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled>=4*debit))
            opening=opening.Advance();
        var site=choices.First(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled>=4*debit);
        var worker=site.Worker;var owner=worker.Owner;
        var node=site.Path[^1];
        var item=FoundationMineralCommodityCatalog.CommodityFor(site.Mineral);
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Mining,site.Mineral);
        for(int i=1;i<site.Path.Length-1;i++)
        {
            var move=new SuefFounderStep(owner,worker.Id,site.Path[i-1],site.Path[i]);
            var next=opening.Advance(new[]{move});
            Assert.Equal(site.Path[i],next.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
            opening=next;
        }
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=debit);
        Assert.Contains(node,opening.Fork().Knowledge(owner).KnownTiles);
        Assert.False(SuefProductiveInfrastructureAdmission.Allows(opening.State,provider.Primary,owner,node,role,item));
        var quote=provider.QuotePaidPrimaryUpgrade(opening.State,owner,target)!;
        Assert.Equal(0,quote.CurrentLevel);Assert.Equal(1,quote.NextLevel);Assert.Equal(money,quote.AdditionalMoneyMicro);
        var order=new SuefProductiveFundingOrder(owner,target,money);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(productiveFunding:new[]{order with {MoneyMicro=money-1UL}}));
        var step=new SuefFounderStep(owner,worker.Id,site.Path[^2],node);
        // Reserve from opening cash, then actually arrive at virgin site.
        var pending=opening.Advance(new[]{step},productiveFunding:new[]{order});
        Assert.Equal(pending.Hash,opening.Advance(new[]{step},productiveFunding:new[]{order}).Hash);
        var project=Assert.Single(pending.State.ProductiveInfrastructure.Projects,p=>p.Target==target);
        Assert.False(project.IsActivated);Assert.Equal(money,project.FundedMoneyMicro);Assert.Equal(0UL,project.LaborCapitalMoneyMicro);
        Assert.Equal(debit,pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Null(pending.Specialization.Read(node));
        Assert.Null(provider.QuotePaidPrimaryUpgrade(pending.State,owner,target));
        Assert.Throws<InvalidOperationException>(()=>pending.Advance(productiveFunding:new[]{order}));
        var assignment=new FoundationProductiveWorkerAssignment(worker.Id,project.Id);
        var work=SuefPhysicalCalendar.EvaluateRecomposed(pending.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,pending,productiveConstruction:new[]{assignment});
        Assert.Equal(project.RequiredWorkMicro,(ulong)Assert.Single(work.Timeline,s=>s.ProductiveProjectId==project.Id).DurationMicro);
        Assert.DoesNotContain(work.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        Assert.Contains(work.NaturalCollection,r=>r.Worker==worker.Id);
        var built=pending.Advance(productiveConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(productiveConstruction:new[]{assignment}).Hash);
        Assert.True(Assert.Single(built.State.ProductiveInfrastructure.Projects,p=>p.Target==target).IsActivated);
        Assert.Null(built.Specialization.Read(node));
        Assert.True(SuefProductiveInfrastructureAdmission.Allows(built.State,provider.Primary,owner,node,role,item));
        Assert.Equal(0UL,provider.Primary.TileProductivityInputs(built.State,owner,node,role,provider.Primary.Stone).Surviving);
        foreach(var other in FoundationMineralCommodityCatalog.Commodities.Where(c=>c!=item))
            Assert.Equal(0UL,provider.Primary.TileProductivityInputs(built.State,owner,node,role,other).Surviving);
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
        Assert.Equal(item,operated.Specialization.Read(node)!.Item);
        var sold=operated.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==owner&&r.Dispatch.Lot.Commodity==item)
            .Aggregate(0UL,(sum,r)=>checked(sum+r.Dispatch.GoodsMicro));
        Assert.Equal(goods.ProducedMicro,sold);
        var claims=operated.Consequences.Consumption.Maintenance!.Buckets.SelectMany(b=>b.Shares)
            .Where(s=>s.Asset.Target==target&&s.Asset.Owner==owner).ToArray();
        Assert.NotEmpty(claims);
        Assert.All(claims,s=>Assert.True(s.Asset.DemandMicro>0UL));
        var stock=operated.State.SuefCapitalTracking!.Read(new SuefCapitalAssetKey(owner,target,null,null),money);
        Assert.Equal(money,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
        Assert.Equal(debit,operated.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(operated.Finance.GrossScaled,operated.Finance.FreightScaled+
            operated.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Equal(operated.Hash,new CanonicalWorldStateHasher().Compute(operated.State));
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_CAPITAL04C2 seed={seed} item={item.Value} mineral={site.Mineral} moves={site.Path.Length-1} deposit_area={site.Area} reserve_turn={pending.State.Revision} operated_turn={operated.State.Revision} paid={money} work={project.RequiredWorkMicro} natural={site.Natural} output={goods.ProducedMicro} sold={sold} maintenance_claims={claims.Length} surviving={stock.SurvivingMoneyMicro} loss={stock.CumulativeLossMoneyMicro} replay=true");
    }
}
