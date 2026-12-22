using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedOpportunityDiscoveryTests
{
    [Fact]
    public void ActualDiscoveryNominatesOwnKnownSitesAndRotatesWithoutPartialDecisions()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var none=Array.Empty<SuefFounderStep>();
        var time=rules.Time with {PhysicalGroundEffort=true};
        var opening=SuefRecomposedFirstPublication.Publish(source,none,time,provider,rules.Settlement,rules.Cycle);
        var fork=opening.Fork();
        var nominee=opening.State.Workers.Workers.SelectMany(w=>fork.KnownLand(w.Owner).Crossings
            .Where(c=>c.A==w.TacticalTileId||c.B==w.TacticalTileId)
            .Select(c=>(Worker:w,Target:c.A==w.TacticalTileId?c.B:c.A,
                Delay:time.DurationPhysicalMicro(provider.GroundEffort(c.Edge)))))
            .Where(c=>c.Delay<2_000_000UL&&!opening.State.Workers.Workers.Any(w=>w.TacticalTileId==c.Target))
            .OrderByDescending(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled)
            .ThenBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Target.FineStrategicCellId.Value).First();
        var owner=nominee.Worker.Owner;
        var node=nominee.Worker.TacticalTileId!.Value;
        ulong amount=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value/2UL;
        var cost=BigInteger.Max(GlobalArenaMoneyScale.FromMoneyMicro(amount),
            GlobalArenaMoneyScale.FromMoneyMicro(rules.Growth.InitialMoneyMicro));
        for(int turn=0;turn<24&&opening.State.Treasury.Get(owner).CashScaled<cost;turn++)
            opening=opening.Advance(none);
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=cost);
        // Actual scouting, not injected observations: visit the neighbor
        // and return before the discovery forecast can nominate it.
        opening=opening.Advance(new[]{new SuefFounderStep(owner,nominee.Worker.Id,node,nominee.Target)});
        while(opening.State.EdgeTravels.Pending.Count!=0)opening=opening.Advance(none);
        opening=opening.Advance(new[]{new SuefFounderStep(owner,nominee.Worker.Id,nominee.Target,node)});
        while(opening.State.EdgeTravels.Pending.Count!=0)opening=opening.Advance(none);
        for(int turn=0;turn<24&&opening.State.Treasury.Get(owner).CashScaled<cost;turn++)
            opening=opening.Advance(none);
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=cost);
        var hash=opening.Hash;
        var request=new SuefRecomposedDiscoveryRequest(owner,3,0,BigInteger.Pow(10,100),
            SuefTileFinalistObjective.CashAndSurvivingCapital,19,ProductiveInvestmentMoneyMicro:amount,
            LogisticsInvestmentMoneyMicro:amount,EnableConversion:true);
        var actual=opening.AdvanceWithDiscoveredFinalists(request);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,actual.Status);
        Assert.True(actual.Migration.HasValue);Assert.NotNull(actual.Investment);Assert.True(actual.GrowthNominated);
        var migration=actual.Migration.Value;
        Assert.Equal(owner,migration.Owner);
        Assert.Equal(owner,actual.Investment!.Funding.Investor);
        Assert.True(opening.Fork().RequireKnownTimedEdge(migration).IsValid);
        if(provider.Primary.Minerals is not null)
            Assert.Contains(opening.State.SuefExploration!.Observations.Where(o=>o.Owner==owner),
                o=>o.VisitedTiles.Contains(migration.Target));
        Assert.NotNull(actual.Logistics);
        var logistics=actual.Logistics!;
        Assert.Equal(owner,logistics.Funding.Investor);
        var authorized=opening.DiscoverLogisticsFinalists(owner,amount,0);
        Assert.Contains(logistics,authorized);
        Assert.Equal(authorized.Length-1,actual.RemainingLogistics);
        var alternatives=opening.DiscoverConversionFinalists(owner,0);
        Assert.NotEmpty(alternatives);
        Assert.Equal(alternatives.Length,alternatives.Distinct().Count());
        Assert.All(alternatives,c=>Assert.NotEmpty(opening.PrepareCollectiveConversion(owner,c)));
        Assert.Empty(opening.DiscoverConversionFinalists(owner,opening.State.Treasury.Get(owner).CashScaled+1));
        Assert.NotNull(actual.Conversion);
        Assert.Equal(alternatives[0],actual.Conversion);
        Assert.Equal(alternatives.Length-1,actual.RemainingConversions);
        Assert.Equal(5,actual.Decision!.Choices.Count);
        Assert.Contains(actual.Decision.Choices,c=>c.Kind==SuefTileFinalistKind.Specialization);
        Assert.Contains(actual.Decision.Choices,c=>c.Kind==SuefTileFinalistKind.LogisticsCapital);
        Assert.Null(actual.Decision.Selected);
        Assert.InRange(actual.Decision.NativeCloseCount,18,19);
        var direct=opening.AdvanceWithFinalists(new(owner,3,0,request.MarginScaled,request.Objective,19,
            actual.Migration,actual.Investment,true,logistics,actual.Conversion));
        Assert.Equal(direct.Choices.ToArray(),actual.Decision.Choices.ToArray());
        Assert.Equal(direct.Publication.Hash,actual.Publication.Hash);
        Assert.Equal(actual.Publication.Hash,opening.AdvanceWithDiscoveredFinalists(request).Publication.Hash);
        var disabled=opening.AdvanceWithDiscoveredFinalists(request with
            {EnableMigration=false,EnableGrowth=false,ProductiveInvestmentMoneyMicro=0,LogisticsInvestmentMoneyMicro=0,EnableConversion=false});
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.Equal(opening.Advance(none).Hash,disabled.Publication.Hash);
        var tiny=request with {MaxNativeCloses=1};
        var refused=opening.AdvanceWithDiscoveredFinalists(tiny);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,refused.Status);
        Assert.Null(refused.Decision);
        Assert.Equal(opening.Advance(none).Hash,refused.Publication.Hash);
        var next=refused.Publication.AdvanceWithDiscoveredFinalists(tiny);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,next.Status);
        Assert.True(next.RemainingInvestments<refused.RemainingInvestments);
        // Isolate logistics to verify that its finite queue also advances
        // after a refusal, without consuming an expensive finalist solve.
        var roadsOnly=tiny with {EnableMigration=false,EnableGrowth=false,ProductiveInvestmentMoneyMicro=0,EnableConversion=false};
        var roadRefused=opening.AdvanceWithDiscoveredFinalists(roadsOnly);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,roadRefused.Status);
        Assert.Null(roadRefused.Decision);
        Assert.Equal(authorized.Length-1,roadRefused.RemainingLogistics);
        Assert.Equal(opening.Advance(none).Hash,roadRefused.Publication.Hash);
        if(roadRefused.RemainingLogistics>0)
        {
            var roadNext=roadRefused.Publication.AdvanceWithDiscoveredFinalists(roadsOnly);
            Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,roadNext.Status);
            Assert.Equal(roadRefused.RemainingLogistics-1,roadNext.RemainingLogistics);
        }
        // Isolate conversion to verify independent finite tail and no
        // execution of a partial economic comparison on budget refusal.
        var conversionOnly=roadsOnly with {LogisticsInvestmentMoneyMicro=0,EnableConversion=true};
        var conversionRefused=opening.AdvanceWithDiscoveredFinalists(conversionOnly);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,conversionRefused.Status);
        Assert.Null(conversionRefused.Decision);
        Assert.Equal(alternatives.Length-1,conversionRefused.RemainingConversions);
        Assert.Equal(opening.Advance(none).Hash,conversionRefused.Publication.Hash);
        if(conversionRefused.RemainingConversions>0)
        {
            var conversionNext=conversionRefused.Publication.AdvanceWithDiscoveredFinalists(conversionOnly);
            Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,conversionNext.Status);
            Assert.Equal(conversionRefused.RemainingConversions-1,conversionNext.RemainingConversions);
        }
        Assert.Equal(hash,opening.Hash);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_DISCOVERY choices={actual.Decision.Choices.Count} closes={actual.Decision.NativeCloseCount} deferredRotation={next.RemainingInvestments}");
    }
}
