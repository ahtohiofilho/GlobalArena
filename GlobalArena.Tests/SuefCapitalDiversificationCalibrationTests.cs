using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCapitalDiversificationCalibrationTests
{
    [Fact]
    public void CompareFixedDiversificationSitesAndActualMaintenanceAcrossEntryPrices()
    {
        const ulong u=1_000_000UL,seed=104729UL,horizon=24UL;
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
        var labor=new SuefLaborCultivationPolicy(agricultural.Levels[0],u/2);
        var reference=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:labor,agriculturalLadder:agricultural);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var people=genesis.Workers.Workers.ToArray();
        var ids=people.Select(w=>w.Id).ToArray();
        var occupied=people.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        // Select sites once, before any branch generates income. Same
        // workers, geography, crop construction and decision rule in all
        // scenarios; no post-hoc switching to a more affordable founder.
        var candidates=people.SelectMany(w=>
        {
            var origin=w.TacticalTileId!.Value;
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
            return scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue)
                .Select(t=>(Worker:w,Node:t,Travel:time.DurationPhysicalMicro(reference.GroundEffort(scout.KnownLandEdgeAt(origin,t)!.Value)),
                    Wood:reference.Primary.Quote(t,PhysicalWorkerOccupation.Forestry,new CommodityId(1U)).WholeTurnOutput,
                    Stone:reference.Primary.Quote(t,PhysicalWorkerOccupation.Mining,new CommodityId(2U)).WholeTurnOutput,
                    Food:reference.Primary.Crops.Values.Max(c=>reference.Primary.Quote(t,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)))
                .Where(c=>c.Travel<u&&c.Food>0UL);
        }).ToArray();
        var wood=candidates.Where(c=>c.Wood>0UL).OrderByDescending(c=>c.Wood)
            .ThenBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Node.FineStrategicCellId.Value).First();
        var stone=candidates.Where(c=>c.Stone>0UL&&c.Worker.Owner!=wood.Worker.Owner&&c.Node!=wood.Node)
            .OrderByDescending(c=>c.Stone).ThenBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Node.FineStrategicCellId.Value).First();
        var sites=new[]{
            (Worker:wood.Worker,Target:new FoundationProductiveTarget(wood.Node,FoundationProductiveActivity.Forestry),Item:new CommodityId(1U)),
            (Worker:stone.Worker,Target:new FoundationProductiveTarget(stone.Node,FoundationProductiveActivity.Mining),Item:new CommodityId(2U))};
        Console.WriteLine($"GA_ECON_CAPITAL05A_SITES seed={seed} rb={rb.RevenueMicro} wood_owner={wood.Worker.Owner.Value} wood_node={wood.Node.FineStrategicCellId.Value} wood_natural={wood.Wood} wood_travel={wood.Travel} stone_owner={stone.Worker.Owner.Value} stone_node={stone.Node.FineStrategicCellId.Value} stone_natural={stone.Stone} stone_travel={stone.Travel}");
        var observed=new HashSet<CommodityId>();
        foreach(var scenario in new[]{(Label:"control",Denominator:2UL,Enabled:false),
            (Label:"quarter",Denominator:4UL,Enabled:true),(Label:"half",Denominator:2UL,Enabled:true),
            (Label:"one",Denominator:1UL,Enabled:true)})
        {
            var ladder=rb.CreateLadder(2,4,1,scenario.Denominator);
            var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
                laborCultivation:labor,agriculturalLadder:agricultural,paidPrimaryLadders:
                    sites.ToDictionary(s=>s.Item,_=>ladder));
            ulong price=ladder.Levels[0];
            BigInteger debit=GlobalArenaMoneyScale.FromMoneyMicro(price);
            var current=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
                hybridRegional:true,laborCultivation:ids);
            var reserved=new Dictionary<CommodityId,ulong>();
            var operated=new Dictionary<CommodityId,ulong>();
            var firstEligible=new Dictionary<CommodityId,ulong>();
            var maxDecisionCash=new Dictionary<CommodityId,BigInteger>();
            var priorEfficiency=people.ToDictionary(w=>w.Id,_=>new BigInteger(u));
            var cumulative=new Dictionary<CommodityId,BigInteger>();
            BigInteger totalWork=0,totalBurden=0,totalFreight=0;
            for(ulong turn=1;turn<=horizon;turn++)
            {
                Assert.Equal(turn,current.State.Revision);
                Assert.Equal(current.Finance.GrossScaled,current.Finance.FreightScaled+
                    current.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.TotalScaled));
                var nutrition=current.Consequences.Consumption.Nutrition!;
                var maintenance=current.Consequences.Consumption.Maintenance!;
                Assert.Equal(turn,nutrition.SourceCycle);Assert.Equal(turn,maintenance.SourceCycle);
                Assert.Equal(people.Length,nutrition.Records.Count);
                var goods=current.Finance.Producers.GroupBy(r=>r.Dispatch.Lot.Commodity)
                    .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.Dispatch.GoodsMicro)));
                foreach(var row in goods)cumulative[row.Key]=cumulative.GetValueOrDefault(row.Key)+row.Value;
                foreach(var site in sites)
                {
                    var project=current.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Target==site.Target);
                    ulong sold=current.Finance.Producers.Where(r=>r.Dispatch.Lot.Owner==site.Worker.Owner&&r.Dispatch.Lot.Commodity==site.Item)
                        .Aggregate(0UL,(sum,r)=>checked(sum+r.Dispatch.GoodsMicro));
                    var account=current.State.Treasury.Get(site.Worker.Owner);
                    // Record actual decision-window cash independently of the
                    // funding loop. No post-hoc substitution of the founder.
                    if(project is null&&turn<horizon)
                    {
                        if(!maxDecisionCash.TryGetValue(site.Item,out var maximum)||account.CashScaled>maximum)
                            maxDecisionCash[site.Item]=account.CashScaled;
                        if(account.CashScaled>=2*debit)firstEligible.TryAdd(site.Item,turn);
                    }
                    var efficiency=nutrition.Records.Single(r=>r.Worker==site.Worker.Id).EfficiencyMicro;
                    ulong foodIntake=nutrition.Intake.Where(r=>r.Worker==site.Worker.Id&&r.Commodity.Value>=3U&&r.Commodity.Value<=8U)
                        .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
                    if(foodIntake==0UL)Assert.Equal(BigInteger.Zero,efficiency);
                    if(priorEfficiency[site.Worker.Id].IsZero)Assert.Equal(0UL,sold);
                    if(turn==horizon||project is not null&&(!reserved.ContainsKey(site.Item)||
                        efficiency.IsZero!=priorEfficiency[site.Worker.Id].IsZero||sold>0UL))
                        Console.WriteLine($"GA_ECON_CAPITAL05A_SITE seed={seed} case={scenario.Label} turn={turn} item={site.Item.Value} owner={site.Worker.Owner.Value} cash={account.CashScaled} threshold={2*debit} food_intake={foodIntake} h_open={priorEfficiency[site.Worker.Id]} h_close={efficiency} sold={sold} activated={project?.IsActivated}");
                    priorEfficiency[site.Worker.Id]=efficiency;
                    if(sold>0UL)
                    {
                        Assert.NotNull(project);Assert.True(project!.IsActivated);
                        Assert.Equal(site.Item,current.Specialization.Read(site.Target.Node)!.Item);
                        operated.TryAdd(site.Item,turn);observed.Add(site.Item);
                    }
                    if(project is not null)
                    {
                        reserved.TryAdd(site.Item,turn);
                        Assert.Equal(price,project.FundedMoneyMicro);
                        Assert.Equal(0UL,project.LaborCapitalMoneyMicro);
                        Assert.Equal(debit,current.State.Treasury.Get(site.Worker.Owner).TotalInfrastructureInvestmentScaled);
                        if(project.IsActivated)
                        {
                            var stock=current.State.SuefCapitalTracking!.Read(
                                new SuefCapitalAssetKey(site.Worker.Owner,site.Target,null,null),price);
                            Assert.Equal(price,stock.SurvivingMoneyMicro+stock.CumulativeLossMoneyMicro);
                        }
                    }
                    else Assert.Equal(BigInteger.Zero,current.State.Treasury.Get(site.Worker.Owner).TotalInfrastructureInvestmentScaled);
                }
                var burden=current.Consequences.Sustainability!.Finances.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.BurdenScaled);
                totalBurden+=burden;totalFreight+=current.Finance.FreightScaled;
                var farms=current.State.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated&&p.Target.Activity==FoundationProductiveActivity.Agriculture).ToArray();
                ulong farmCapital=farms.Aggregate(0UL,(sum,p)=>checked(sum+SuefCapitalRead.Productive(current.State,current.State.ProductiveInfrastructure.Read(p.Target))));
                var h=nutrition.Records.Select(r=>r.EfficiencyMicro).ToArray();
                ulong Demand(uint id)=>maintenance.Buckets.Where(b=>b.Item.Value==id).Aggregate(0UL,(sum,b)=>checked(sum+b.Market.DemandMicro));
                ulong Maintained(uint id)=>maintenance.Buckets.Where(b=>b.Item.Value==id).Aggregate(0UL,(sum,b)=>checked(sum+b.Market.MaintainedMicro));
                var cash=current.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled);
                ulong food=goods.Where(g=>g.Key.Value>=3U&&g.Key.Value<=8U).Aggregate(0UL,(sum,g)=>checked(sum+g.Value));
                if(turn is 1UL or 6UL or 10UL or 16UL or horizon||reserved.Values.Contains(turn)||operated.Values.Contains(turn))
                    Console.WriteLine($"GA_ECON_CAPITAL05A_CLOSE seed={seed} case={scenario.Label} turn={turn} price={price} food={food} wood={goods.GetValueOrDefault(new CommodityId(1U))} stone={goods.GetValueOrDefault(new CommodityId(2U))} wood_demand={Demand(1)} wood_maintained={Maintained(1)} stone_demand={Demand(2)} stone_maintained={Maintained(2)} farm_capital={farmCapital} h_sum={h.Aggregate(BigInteger.Zero,(sum,v)=>sum+v)} h_zero={h.Count(v=>v.IsZero)} cash_scaled={cash} burden_scaled={burden} freight_scaled={current.Finance.FreightScaled}");
                if(turn==horizon)break;
                var moves=new List<SuefFounderStep>();
                var funding=new List<SuefProductiveFundingOrder>();
                var work=new List<FoundationProductiveWorkerAssignment>();
                if(scenario.Enabled)
                    foreach(var site in sites)
                    {
                        var project=current.State.ProductiveInfrastructure.Projects.SingleOrDefault(p=>p.Target==site.Target);
                        if(project is not null)
                        {
                            if(!project.IsActivated)work.Add(new(site.Worker.Id,project.Id));
                            continue;
                        }
                        // Same two-fee savings buffer as the existing
                        // entry fixture. Affordability is censored at 24,
                        // not bypassed by a grant or assumed credit.
                        if(current.State.Treasury.Get(site.Worker.Owner).CashScaled<2*debit)continue;
                        funding.Add(new(site.Worker.Owner,site.Target,price));
                        moves.Add(new(site.Worker.Owner,site.Worker.Id,site.Worker.TacticalTileId!.Value,site.Target.Node));
                    }
                var next=current.Advance(moves,funding,work);
                // Inspect exactly the two observed transitions into zero H.
                // Reconstruct the same opening and receipt plan off the
                // accepted path, with no new runtime callback or state.
                if((scenario.Label=="quarter"&&turn==7UL)||(scenario.Label=="one"&&turn==9UL))
                {
                    var physical=SuefPhysicalCalendar.EvaluateRecomposed(current.Fork(),moves,time,
                        rules.Settlement.Demand,provider,current,funding,work);
                    SuefDiversificationFoodAccessAudit.Verify(world,provider,physical,current,next,
                        rules.Settlement,policy,stone.Worker.Id,stone.Worker.Owner,stone.Node,scenario.Label);
                }
                if(funding.Count>0||turn==horizon-1UL)
                    Assert.Equal(next.Hash,current.Advance(moves,funding,work).Hash);
                foreach(var a in work)
                {
                    var before=current.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==a.ProjectId);
                    var after=next.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==a.ProjectId);
                    Assert.InRange(after.CompletedWorkMicro-before.CompletedWorkMicro,1UL,u);
                    totalWork+=after.CompletedWorkMicro-before.CompletedWorkMicro;
                }
                foreach(var f in next.Consequences.Sustainability!.Finances)
                {
                    var prior=current.State.Treasury.Get(f.Owner);
                    var account=next.State.Treasury.Get(f.Owner);
                    var spent=funding.Where(o=>o.Investor==f.Owner).Aggregate(BigInteger.Zero,(sum,o)=>sum+GlobalArenaMoneyScale.FromMoneyMicro(o.MoneyMicro));
                    Assert.Equal(prior.CashScaled+next.Consequences.Credits[f.Owner]-spent-f.BurdenScaled,account.CashScaled);
                    Assert.Equal(prior.TotalInfrastructureInvestmentScaled+spent,account.TotalInfrastructureInvestmentScaled);
                }
                current=next;
            }
            Assert.Equal(current.Hash,new CanonicalWorldStateHasher().Compute(current.State));
            if(!scenario.Enabled){Assert.Empty(reserved);Assert.Empty(operated);}
            else foreach(var site in sites)
            {
                // Every affordable entry within the decision window must
                // be reserved at the next close; every censored entry must
                // be explained by insufficient cash under the stated rule.
                ulong eligible=firstEligible.GetValueOrDefault(site.Item);
                ulong actual=reserved.GetValueOrDefault(site.Item);
                Assert.Equal(eligible==0UL?0UL:eligible+1UL,actual);
                if(actual==0UL)
                {
                    Assert.True(maxDecisionCash[site.Item]<2*debit);
                    Assert.False(operated.ContainsKey(site.Item));
                }
                Console.WriteLine($"GA_ECON_CAPITAL05A_ENTRY seed={seed} case={scenario.Label} item={site.Item.Value} owner={site.Worker.Owner.Value} eligible_close={eligible} reserved={actual} max_decision_cash={maxDecisionCash[site.Item]} threshold={2*debit}");
            }
            Console.WriteLine($"GA_ECON_CAPITAL05A_SUMMARY seed={seed} case={scenario.Label} horizon={horizon} wood_reserved={reserved.GetValueOrDefault(new CommodityId(1U))} stone_reserved={reserved.GetValueOrDefault(new CommodityId(2U))} wood_operated={operated.GetValueOrDefault(new CommodityId(1U))} stone_operated={operated.GetValueOrDefault(new CommodityId(2U))} wood_total={cumulative.GetValueOrDefault(new CommodityId(1U))} stone_total={cumulative.GetValueOrDefault(new CommodityId(2U))} work={totalWork} burden_scaled={totalBurden} freight_scaled={totalFreight} replay=true");
        }
        // Require actual diversification evidence, not a successful entry
        // for every selected founder. The separate paid-primary regression
        // still requires both wood and stone to enter and produce.
        Assert.Contains(new CommodityId(2U),observed);
        Assert.Same(genesis,source.Current);Assert.Empty(genesis.ProductiveInfrastructure.Projects);
    }
}
