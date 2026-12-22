using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedFinalistDecisionTests
{
    [Fact]
    public void ActualMigrationCapitalAndGrowthCompeteOnSameNativeHorizon()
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
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(rules.Growth.InitialMoneyMicro);
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        var amount=rate/2UL;
        Assert.True(amount>0UL);
        var fork=opening.Fork();
        var nominees=opening.State.Workers.Workers.SelectMany(w=>fork.KnownLand(w.Owner).Crossings
            .Where(c=>c.A==w.TacticalTileId||c.B==w.TacticalTileId)
            .Select(c=>(Worker:w,Target:c.A==w.TacticalTileId?c.B:c.A,
                Delay:time.DurationPhysicalMicro(provider.GroundEffort(c.Edge)))))
            .Where(c=>c.Delay<2_000_000UL&&!opening.State.Workers.Workers.Any(w=>w.TacticalTileId==c.Target))
            .OrderByDescending(c=>opening.State.Treasury.Get(c.Worker.Owner).CashScaled)
            .ThenBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Target.FineStrategicCellId.Value).ToArray();
        var nominee=nominees.First();
        var owner=nominee.Worker.Owner;
        for(int turn=0;turn<24&&opening.State.Treasury.Get(owner).CashScaled<
            BigInteger.Max(cost,GlobalArenaMoneyScale.FromMoneyMicro(amount));turn++)
            opening=opening.Advance(none);
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=BigInteger.Max(cost,GlobalArenaMoneyScale.FromMoneyMicro(amount)));
        var worker=opening.State.Workers.Workers.Single(w=>w.Id==nominee.Worker.Id);
        var node=worker.TacticalTileId!.Value;
        var selected=opening.Specialization.Read(node)!;
        var funding=new SuefProductiveFundingOrder(owner,
            FoundationTerritorialProductionPolicy.Target(node,selected.Occupation,selected.Item),amount);
        var investment=new SuefTileInvestmentNomination(worker.CellId,funding,worker.Id);
        var move=new SuefFounderStep(owner,worker.Id,node,nominee.Target);
        var edge=opening.Fork().RequireKnownTimedEdge(move);
        var roadFunding=new SuefEdgeFundingOrder(owner,edge,amount);
        var logistics=new SuefTileLogisticsInvestmentNomination(roadFunding,worker.Id);
        var alternative=provider.Primary.Crops.Values
            .Where(item=>item!=selected.Item&&provider.Primary.Quote(node,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput>0UL)
            .OrderBy(item=>item.Value).First();
        var conversion=new SuefTileConversionNomination(node,PhysicalWorkerOccupation.Agriculture,alternative);
        var orders=opening.PrepareCollectiveConversion(owner,conversion);
        Assert.Equal(worker.Id,Assert.Single(orders).Worker);
        var request=new SuefRecomposedFinalistRequest(owner,2,0,0,
            SuefTileFinalistObjective.CashAndSurvivingCapital,13,move,investment,Logistics:logistics,Conversion:conversion);
        var original=opening.Hash;
        Assert.Throws<SuefTileShortlistBudgetExceededException>(()=>opening.AdvanceWithFinalists(request with {MaxNativeCloses=12}));
        var result=opening.AdvanceWithFinalists(request);
        Assert.Empty(result.Deferred);
        Assert.Equal(5,result.Choices.Count);
        Assert.Equal(1,result.GrowthParentCount);
        Assert.Equal(1,result.GrowthGroups);
        Assert.InRange(result.NativeCloseCount,12,13);
        var baseline=opening.Advance(none);
        var migration=opening.Advance(new[]{move});
        var capital=opening.Advance(none,productiveFunding:new[]{funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(worker.Id,1UL)});
        var player=new SuefRecomposedPlayerSession(new SuefRecomposedCivilianHost(opening,owner,
            new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4)));
        var site=Assert.Single(player.ConstructionChoices(worker.Id),s=>s.Target==funding.Target&&!s.ProjectId.HasValue);
        var intent=new SuefRecomposedConstructionIntent(site,amount);
        var draftOpening=player.Read();
        player.ValidateConstruction(opening.Hash,intent);
        Assert.Same(draftOpening,player.Read());
        var built=player.SubmitConstruction(opening.Hash,intent);
        Assert.Equal(capital.Hash,built.OpeningHash);
        Assert.Contains(player.Map(1).ProductiveAssets,a=>a.Target==funding.Target&&a.Phase==SuefInfrastructurePhase.Active);
        var road=opening.Advance(none,edgeFunding:new[]{roadFunding},
            edgeConstruction:new[]{new FoundationConstructionWorkerAssignment(worker.Id,1UL)});
        var converted=opening.Advance(none,occupationOrders:orders);
        Assert.Equal(alternative,converted.Specialization.Read(node)!.Item);
        Assert.Equal(alternative,converted.State.Workers.Workers.Single(w=>w.Id==worker.Id).Commodity);
        Assert.Equal(converted.Hash,opening.Advance(none,occupationOrders:orders).Hash);
        Assert.Throws<ArgumentException>(()=>opening.Advance(new[]{move},occupationOrders:orders));
        Assert.Throws<ArgumentException>(()=>opening.Advance(none,occupationOrders:new[]{orders[0] with {Owner=opening.State.Civilizations.Civilizations.First(o=>o!=owner)}}));
        Assert.Throws<ArgumentException>(()=>converted.Advance(none,occupationOrders:orders));
        var growth=opening.Advance(none,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        // The actual purchase creates a second resident, not an injected
        // worker. Reject a partial conversion even when that resident is
        // still awaiting ordinary assignment.
        var collective=growth.PrepareCollectiveConversion(owner,conversion);
        Assert.Equal(2,collective.Length);
        Assert.Throws<ArgumentException>(()=>growth.Advance(none,occupationOrders:collective.Take(1).ToArray()));
        var team=growth.Advance(none,occupationOrders:collective.Reverse().ToArray());
        Assert.All(team.State.Workers.Workers.Where(w=>w.Owner==owner),
            w=>Assert.Equal(alternative,w.Commodity));
        Assert.Equal(team.Hash,growth.Advance(none,occupationOrders:collective).Hash);
        BigInteger Terminal(SuefRecomposedFirstPublication p)
        {
            var close=p.Advance(none);
            return close.State.Treasury.Get(owner).CashScaled+SuefTileFinalistCapital.Read(close.State,owner);
        }
        var baseValue=Terminal(baseline);
        var arms=new Dictionary<SuefTileFinalistKind,SuefRecomposedFirstPublication>
        {
            [SuefTileFinalistKind.Migration]=migration,
            [SuefTileFinalistKind.ProductiveCapital]=capital,
            [SuefTileFinalistKind.LogisticsCapital]=road,
            [SuefTileFinalistKind.Specialization]=converted,
            [SuefTileFinalistKind.DemographicGrowth]=growth
        };
        foreach(var choice in result.Choices)
        {
            Assert.Equal(1,choice.Denominator);
            Assert.Equal(Terminal(arms[choice.Kind])-baseValue,choice.Numerator);
        }
        Assert.Equal(SuefTileFinalistCashDecision.Select(result.Choices,0),result.Selected);
        Assert.Equal(result.Selected is { } winner?arms[winner.Kind].Hash:baseline.Hash,result.Publication.Hash);
        Assert.Equal(result.Publication.Hash,opening.AdvanceWithFinalists(request).Publication.Hash);
        var refused=opening.AdvanceWithFinalists(request with {MarginScaled=BigInteger.Pow(10,100)});
        Assert.Null(refused.Selected);
        Assert.Equal(baseline.Hash,refused.Publication.Hash);
        Assert.Equal(original,opening.Hash);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_FINALISTS choices={result.Choices.Count} parents={result.GrowthParentCount} groups={result.GrowthGroups} closes={result.NativeCloseCount} selected={result.Selected?.Kind}");
    }
}
