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

    [Fact]
    public void CollectiveDiscoveryRotatesOwnersPreservesTailsAndHonorsExplicitOrders()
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
        var opening=SuefRecomposedFirstPublication.Publish(source,none,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var owners=opening.State.Workers.Workers.Select(w=>w.Owner).Distinct().OrderBy(o=>o.Value)
            .Where(o=>opening.DiscoverConversionFinalists(o,0).Length>=2).Take(2).ToArray();
        Assert.Equal(2,owners.Length);
        var firstOwner=owners[0];var secondOwner=owners[1];
        SuefRecomposedDiscoveryRequest Policy(CivilizationId owner)=>new(owner,2,0,BigInteger.Pow(10,100),
            SuefTileFinalistObjective.CashAndSurvivingCapital,1,EnableMigration:false,EnableGrowth:false,EnableConversion:true);
        var request=new SuefRecomposedCollectiveDiscoveryRequest(owners.Reverse().Select(Policy).ToArray(),1);
        var original=opening.Hash;
        var first=opening.AdvanceWithCollectiveDiscovery(request,none);
        Assert.Equal(firstOwner,first.AssessedOwner);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,first.Status);
        Assert.Equal(opening.DiscoverConversionFinalists(firstOwner,0).Length-1,first.Review!.RemainingConversions);
        Assert.Equal(SuefTerritorialAutomationStatus.AwaitingRotation,first.Owners.Single(o=>o.Owner==secondOwner).Status);
        Assert.Equal(opening.Advance(none).Hash,first.Publication.Hash);
        var replay=opening.AdvanceWithCollectiveDiscovery(request with {Owners=request.Owners.Reverse().ToArray()},none);
        Assert.Equal(first.Publication.Hash,replay.Publication.Hash);
        Assert.Equal(first.AssessedOwner,replay.AssessedOwner);
        var second=first.Publication.AdvanceWithCollectiveDiscovery(request,none);
        Assert.Equal(secondOwner,second.AssessedOwner);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,second.Status);
        var third=second.Publication.AdvanceWithCollectiveDiscovery(request,none);
        Assert.Equal(firstOwner,third.AssessedOwner);
        Assert.Equal(first.Review.RemainingConversions-1,third.Review!.RemainingConversions);
        Assert.Equal(opening.State.Revision+3UL,third.Publication.State.Revision);
        // A policy reset submitted for a waiting owner must survive
        // another owner's review and must not clear the other queue.
        var changed=request with {Owners=request.Owners.Select(p=>p with {PlanningInputsChanged=p.Owner==secondOwner}).ToArray()};
        var waiting=second.Publication.AdvanceWithCollectiveDiscovery(changed,none);
        Assert.Equal(firstOwner,waiting.AssessedOwner);
        var reset=waiting.Publication.AdvanceWithCollectiveDiscovery(request,none);
        Assert.Equal(secondOwner,reset.AssessedOwner);
        Assert.Equal(waiting.Publication.DiscoverConversionFinalists(secondOwner,0).Length-1,
            reset.Review!.RemainingConversions);
        // Explicit conversion takes precedence and consumes no rotation.
        var explicitSite=first.Publication.DiscoverConversionFinalists(firstOwner,0).First();
        var orders=first.Publication.PrepareCollectiveConversion(firstOwner,explicitSite);
        var manual=first.Publication.AdvanceWithCollectiveDiscovery(request,none,occupationOrders:orders);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.Null(manual.AssessedOwner);Assert.Null(manual.Review);
        Assert.Equal(first.Publication.Advance(none,occupationOrders:orders).Hash,manual.Publication.Hash);
        Assert.Equal(secondOwner,manual.Publication.AdvanceWithCollectiveDiscovery(request,none).AssessedOwner);
        var disabled=request with {Owners=request.Owners.Select(p=>p with {EnableConversion=false}).ToArray()};
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,opening.AdvanceWithCollectiveDiscovery(disabled,none).Status);
        Assert.Throws<ArgumentException>(()=>opening.AdvanceWithCollectiveDiscovery(request with {MaxNativeCloses=2},none));
        Assert.Throws<ArgumentException>(()=>opening.AdvanceWithCollectiveDiscovery(request with {Owners=new[]{Policy(firstOwner),Policy(firstOwner)}},none));
        // Sufficient budget: direct native decision parity for selected owner.
        var funded=request with {MaxNativeCloses=4,Owners=request.Owners.Select(p=>p with {MaxNativeCloses=4}).ToArray()};
        var actual=opening.AdvanceWithCollectiveDiscovery(funded,none);
        Assert.Equal(firstOwner,actual.AssessedOwner);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,actual.Status);
        Assert.Equal(4,actual.Review!.Decision!.NativeCloseCount);
        var direct=opening.AdvanceWithDiscoveredFinalists(funded.Owners.Single(p=>p.Owner==firstOwner));
        Assert.Equal(direct.Publication.Hash,actual.Publication.Hash);
        Assert.Equal(direct.Decision!.Choices.ToArray(),actual.Review.Decision.Choices.ToArray());
        Assert.Equal(original,opening.Hash);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_COLLECTIVE owners={owners.Length} closes={actual.Review.Decision.NativeCloseCount} retained={third.Review.RemainingConversions}");
    }

}
