using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefAgriculturalUpgradeProvincialTests
{
    [Theory]
    [InlineData(104729UL)]
    [InlineData(1618033UL)]
    public void EarnedCashFundsExactNextTierAfterLaborGenesisWithoutResettingLoss(ulong seed)
    {
        const ulong u=1_000_000UL;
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
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        var ladder=rb.CreateLadder(2,4,1,2);
        ulong firstTier=ladder.Levels[0],secondTier=ladder.Levels[1],increment=secondTier-firstTier;
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(firstTier,u/2),agriculturalLadder:ladder,wildConstructionCollection:true);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var opening=source.Current;
        var ids=opening.Workers.Workers.Select(w=>w.Id).ToArray();
        var initial=opening.Workers.Workers.First();
        var virgin=new FoundationProductiveTarget(initial.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture);
        Assert.Null(provider.QuoteAgriculturalUpgrade(opening,initial.Owner,virgin));
        Assert.Throws<ArgumentException>(()=>new SuefRecomposedCalendarProvider(consumers,naturalCollectionCandidate:true,
            laborCultivation:new(firstTier+1,u/2),agriculturalLadder:ladder));
        var close=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:ids);
        var threshold=GlobalArenaMoneyScale.FromMoneyMicro(increment);
        int firstAffordable=0;
        for(int i=1;i<=20;i++)
        {
            if(close.State.Treasury.Accounts.Any(a=>a.CashScaled>=threshold))
            {firstAffordable=i;break;}
            if(i<20)close=close.Advance();
        }
        Assert.InRange(firstAffordable,1,20);
        var worker=close.State.Workers.Workers.OrderByDescending(w=>close.State.Treasury.Get(w.Owner).CashScaled)
            .ThenBy(w=>w.Id.Value).First();
        var target=new FoundationProductiveTarget(worker.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture);
        var owner=worker.Owner;
        var old=close.State.ProductiveInfrastructure.Read(target);
        ulong surviving=SuefCapitalRead.Productive(close.State,old);
        Assert.Equal(firstTier,old.ActivatedCapitalMoneyMicro);
        Assert.InRange(surviving,1UL,firstTier);
        Assert.True(surviving<firstTier);
        var quote=provider.QuoteAgriculturalUpgrade(close.State,owner,target)!;
        Assert.Equal(1,quote.CurrentLevel);Assert.Equal(2,quote.NextLevel);
        Assert.Equal(increment,quote.AdditionalMoneyMicro);
        var cartography=close.CreatePlayerCartography();
        SuefMapProductiveAsset Active(SuefProvinceStationaryPublication publication)
            =>Assert.Single(cartography.ProjectProvincial(publication,owner,1_000_000L).ProductiveAssets,
                a=>a.Target==target&&a.Phase==SuefInfrastructurePhase.Active);
        Assert.Equal(1,Active(close).InstalledLevel);
        var foreign=close.State.Civilizations.Civilizations.First(o=>o!=owner);
        Assert.Null(provider.QuoteAgriculturalUpgrade(close.State,foreign,target));
        var order=new SuefProductiveFundingOrder(owner,target,increment);
        Assert.Throws<InvalidOperationException>(()=>close.Advance(productiveFunding:new[]{order with {MoneyMicro=increment-1UL}}));
        Assert.Throws<InvalidOperationException>(()=>close.Advance(productiveFunding:new[]{order with {MoneyMicro=increment+1UL}}));

        // Reservation is funded from actual opening cash. It does not
        // activate until the existing worker-time calendar completes it.
        var pending=close.Advance(productiveFunding:new[]{order});
        Assert.Equal(pending.Hash,close.Advance(productiveFunding:new[]{order}).Hash);
        var project=Assert.Single(pending.State.ProductiveInfrastructure.Projects,p=>p.Target==target&&!p.IsActivated);
        Assert.Equal(increment,project.FundedMoneyMicro);Assert.Equal(0UL,project.LaborCapitalMoneyMicro);
        Assert.Equal(0UL,project.CompletedWorkMicro);
        Assert.Equal(threshold,pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var reserved=pending.State.ProductiveInfrastructure.Read(target);
        Assert.Equal(firstTier,reserved.ActivatedCapitalMoneyMicro);
        Assert.Equal(increment,reserved.PendingCapitalMoneyMicro);
        Assert.Equal(1,Active(pending).InstalledLevel);
        Assert.Null(Assert.Single(cartography.ProjectProvincial(pending,owner,1_000_000L).ProductiveAssets,
            a=>a.Target==target&&a.Phase==SuefInfrastructurePhase.Funded).InstalledLevel);
        Assert.Null(provider.QuoteAgriculturalUpgrade(pending.State,owner,target));
        Assert.Throws<InvalidOperationException>(()=>pending.Advance(productiveFunding:new[]{order}));
        var assignment=new FoundationProductiveWorkerAssignment(worker.Id,project.Id);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(pending.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,pending,productiveConstruction:new[]{assignment});
        var slice=Assert.Single(physical.Timeline,s=>s.ProductiveProjectId==project.Id);
        Assert.Equal(project.RequiredWorkMicro,(ulong)slice.DurationMicro);
        Assert.Contains(target.Node,SuefProductiveInfrastructureAdmission.CapitalizedTiles(physical.Beginning));
        Assert.DoesNotContain(physical.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.Equal(firstTier,physical.Beginning.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(secondTier,physical.Ending.ProductiveInfrastructure.Read(target).ActivatedCapitalMoneyMicro);
        var built=pending.Advance(productiveConstruction:new[]{assignment});
        Assert.Equal(built.Hash,pending.Advance(productiveConstruction:new[]{assignment}).Hash);
        Assert.Equal(built.Hash,new CanonicalWorldStateHasher().Compute(built.State));
        var commissioned=built.State.ProductiveInfrastructure.Read(target);
        ulong finalSurviving=SuefCapitalRead.Productive(built.State,commissioned);
        Assert.Equal(2,Active(built).InstalledLevel);
        Assert.Equal(secondTier,commissioned.ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,commissioned.PendingCapitalMoneyMicro);
        Assert.Equal(threshold,built.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.InRange(finalSurviving,increment,secondTier-1UL);
        Assert.Equal(ladder.Levels[2]-secondTier,provider.QuoteAgriculturalUpgrade(built.State,owner,target)!.AdditionalMoneyMicro);
        Assert.Same(opening,source.Current);Assert.Empty(opening.ProductiveInfrastructure.Projects);
        Console.WriteLine($"GA_ECON_CAPITAL04A seed={seed} rb={rb.RevenueMicro} affordable_turn={firstAffordable} first={firstTier} surviving_before={surviving} paid={increment} required_work={project.RequiredWorkMicro} nominal_after={secondTier} surviving_after={finalSurviving} cash_after={built.State.Treasury.Get(owner).CashScaled} replay=true");
    }
}
