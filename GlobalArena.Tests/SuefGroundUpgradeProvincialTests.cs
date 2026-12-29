using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGroundUpgradeProvincialTests
{
    [Fact]
    public void EarnedCashFundsExactGroundTierWithoutErasingLoss()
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
        // A deliberately modest RB-based candidate near the 16K
        // sample in the prior diagnostic. No final calibration.
        var ladder=rb.CreateLadder(2,4,1,512);
        var labor=new SuefLaborCultivationPolicy(rb.CreateLadder(2,4,1,2).Levels[0],u/2);
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:labor,groundLadder:ladder);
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

        var edge=choices[0].Edge;
        ulong first=ladder.Levels[0],second=ladder.Levels[1],increment=second-first;
        var quote=provider.QuoteGroundUpgrade(opening.State,owner,edge)!;
        Assert.Equal(0,quote.CurrentLevel);Assert.Equal(1,quote.NextLevel);Assert.Equal(first,quote.AdditionalMoneyMicro);
        Assert.Throws<ArgumentException>(()=>new SuefRecomposedCalendarProvider(consumers,groundLadder:ladder));
        var firstOrder=new SuefEdgeFundingOrder(owner,edge,first);
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(edgeFunding:new[]{firstOrder with {MoneyMicro=first-1UL}}));
        Assert.Throws<InvalidOperationException>(()=>opening.Advance(edgeFunding:new[]{firstOrder with {MoneyMicro=first+1UL}}));
        var pending=opening.Advance(edgeFunding:new[]{firstOrder});
        Assert.Equal(pending.Hash,opening.Advance(edgeFunding:new[]{firstOrder}).Hash);
        Assert.Null(provider.QuoteGroundUpgrade(pending.State,owner,edge));
        Assert.Throws<InvalidOperationException>(()=>pending.Advance(edgeFunding:new[]{firstOrder}));
        var project=Assert.Single(pending.State.Constructions.Projects);
        Assert.False(project.IsActivated);Assert.Equal(first,project.FundedMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(first),pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var assignment=new FoundationConstructionWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(edgeConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(edgeConstruction:new[]{assignment}).Hash);
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        var key=new SuefCapitalAssetKey(owner,null,edge,null);
        Assert.Equal(first,built.State.SuefCapitalTracking!.Read(key,first).SurvivingMoneyMicro);
        var operated=built.Advance();
        var before=operated.State.SuefCapitalTracking!.Read(key,first);
        Assert.True(before.SurvivingMoneyMicro<first);
        Assert.Equal(first,before.SurvivingMoneyMicro+before.CumulativeLossMoneyMicro);
        var upgrade=provider.QuoteGroundUpgrade(operated.State,owner,edge)!;
        Assert.Equal(1,upgrade.CurrentLevel);Assert.Equal(2,upgrade.NextLevel);Assert.Equal(increment,upgrade.AdditionalMoneyMicro);
        var foreign=operated.State.Civilizations.Civilizations.First(o=>o!=owner);
        Assert.Null(provider.QuoteGroundUpgrade(operated.State,foreign,edge));
        var order=new SuefEdgeFundingOrder(owner,edge,increment);
        Assert.Throws<InvalidOperationException>(()=>operated.Advance(edgeFunding:new[]{order with {MoneyMicro=second}}));
        var reserved=operated.Advance(edgeFunding:new[]{order});
        Assert.Null(provider.QuoteGroundUpgrade(reserved.State,owner,edge));
        var nextProject=Assert.Single(reserved.State.Constructions.Projects,p=>!p.IsActivated);
        Assert.Equal(increment,nextProject.FundedMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(second),reserved.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var nextAssignment=new FoundationConstructionWorkerAssignment(worker.Id,nextProject.Id);
        var improved=reserved.Advance(edgeConstruction:new[]{nextAssignment});
        Assert.Equal(improved.Hash,reserved.Advance(edgeConstruction:new[]{nextAssignment}).Hash);
        Assert.Equal(improved.Hash,new CanonicalWorldStateHasher().Compute(improved.State));
        Assert.All(improved.State.Constructions.Projects,p=>Assert.True(p.IsActivated));
        Assert.Equal(second,improved.State.Constructions.Projects.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)));
        var final=improved.State.SuefCapitalTracking!.Read(key,second);
        Assert.Equal(second,final.SurvivingMoneyMicro+final.CumulativeLossMoneyMicro);
        Assert.True(final.CumulativeLossMoneyMicro>=before.CumulativeLossMoneyMicro);
        Assert.InRange(final.SurvivingMoneyMicro,increment,second-1UL);
        Assert.Equal(ladder.Levels[2]-second,provider.QuoteGroundUpgrade(improved.State,owner,edge)!.AdditionalMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(second),improved.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_CAPITAL05C seed={seed} rb={rb.RevenueMicro} edge={edge.FineStrategicEdgeId.Value} first={first} surviving_before={before.SurvivingMoneyMicro} paid_upgrade={increment} nominal_after={second} surviving_after={final.SurvivingMoneyMicro} loss={final.CumulativeLossMoneyMicro} replay=true");
    }
}
