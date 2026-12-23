using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedFirstPublicationTests
{
    [Fact]
    public void FirstClosePublishesActualCashAndNutritionOnVerifiedFork()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();
        var genesis=source.Current;
        var worker=genesis.Workers.Workers.First();var origin=worker.TacticalTileId!.Value;
        var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        var target=scout.KnownTiles.First(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue);
        var step=new SuefFounderStep(worker.Owner,worker.Id,origin,target);
        var time=rules.Time with {PhysicalGroundEffort=true};
        SuefRecomposedFirstPublication Publish(SuefPhysicalCalendarPolicy clock)=>
            SuefRecomposedFirstPublication.Publish(source,new[]{step},clock,provider,rules.Settlement,rules.Cycle);
        var first=Publish(time);var replay=Publish(time);
        Assert.Equal(first.Hash,replay.Hash);
        Assert.Equal(first.State.SuefEconomicCloseDigest,replay.State.SuefEconomicCloseDigest);
        Assert.Equal(64,first.State.SuefEconomicCloseDigest!.Length);
        Assert.Equal(1UL,first.State.Revision);
        Assert.Equal(1UL,first.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(genesis.WorldBinding,first.State.WorldBinding);
        foreach(var owner in config.Roster.Civilizations)
            Assert.Equal(first.Close.Credits[owner],first.State.Treasury.Get(owner).CashScaled);
        Assert.Equal(first.Close.Economic.Result.Market.TreasuryCreditScaled,
            first.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled));
        Assert.True(first.Close.Economic.Result.Market.TreasuryCreditScaled>0);
        Assert.NotNull(first.Nutrition);Assert.NotNull(first.State.HumanEfficiency);
        Assert.Equal(1UL,first.State.HumanEfficiency.SourceCycle);
        Assert.Equal(first.Nutrition.Records.ToArray(),first.State.HumanEfficiency.Records.ToArray());
        Assert.Equal(genesis.Workers.Workers.Count,first.Nutrition.Records.Count);
        Assert.All(first.Close.Physical.Calendar.Production,p=>Assert.Contains(p.Worker,genesis.Workers.Workers.Select(w=>w.Id)));
        Assert.Equal(0UL,genesis.HumanEfficiency!.SourceCycle);
        var accepted=first.Fork();
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(accepted.Current));
        Assert.Equal(first.Close.Physical.Ending.Workers.Workers.ToArray(),accepted.Current.Workers.Workers.ToArray());
        Assert.True(accepted.Knowledge(worker.Owner).BelongsToFault(world));
        Assert.Throws<InvalidOperationException>(()=>accepted.Current.AdvanceRevision());
        Assert.Throws<InvalidOperationException>(()=>accepted.TryStep(step));
        Assert.Throws<ArgumentException>(()=>SuefRecomposedFirstPublication.Publish(accepted,Array.Empty<SuefFounderStep>(),time,
            provider,rules.Settlement,rules.Cycle));
        Assert.Throws<InvalidOperationException>(()=>first.State.PublishVerifiedSuefFirstClose(rules.Cycle.Cargo.CargoUnitCode,
            first.Close.Credits,first.State.SuefEconomicCloseDigest!));
        var carry=Publish(time with {EffortUnitsPerTurn=1U});
        var pending=Assert.Single(carry.State.EdgeTravels.Pending);
        Assert.Equal(origin,pending.Source);
        Assert.Equal(origin,carry.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        Assert.Equal(carry.Hash,new CanonicalWorldStateHasher().Compute(carry.Fork().Current));
        Assert.NotEqual(first.Hash,carry.Hash);
        Assert.Same(genesis,source.Current);
        Assert.False(source.Current.Treasury.IsInitialized);Assert.Empty(source.AcceptedSteps);
        Console.WriteLine($"GA_FAULT_PUBLICATION revision={first.State.Revision} credits={first.Close.Economic.Result.Market.TreasuryCreditScaled} diets={first.Nutrition.Records.Count} carried={carry.State.EdgeTravels.Pending.Count}");
    }

    [Fact]
    public void CalibratedExactCivilianPublicationCreditsActualWorkerMarketAndContinuesDeterministically()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();
        var genesis=source.Current;
        var policy=rules.Cycle with {ExactCivilianMarket=true};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var commands=Array.Empty<SuefFounderStep>();
        var conventional=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,rules.Cycle);
        var first=SuefRecomposedFirstPublication.Publish(source,commands,time,provider,rules.Settlement,policy);
        Assert.True(first.Close.Economic.Policy.ExactCivilianMarket);
        Assert.False(conventional.Close.Economic.Policy.ExactCivilianMarket);
        Assert.Equal(conventional.Close.Economic.Result.Accounting.Lines.ToArray(),first.Close.Economic.Result.Accounting.Lines.ToArray());
        Assert.Equal(conventional.Close.Economic.Result.Accounting.Accounts.ToArray(),first.Close.Economic.Result.Accounting.Accounts.ToArray());
        Assert.NotEqual(conventional.State.SuefEconomicCloseDigest,first.State.SuefEconomicCloseDigest);
        Assert.NotEqual(conventional.Hash,first.Hash);
        var second=first.Advance(commands);
        var replay=first.Advance(commands);
        Assert.Equal(second.Hash,replay.Hash);
        Assert.Equal(second.State.SuefEconomicCloseDigest,replay.State.SuefEconomicCloseDigest);
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(first.Fork().Current));
        Assert.Same(genesis,source.Current);
        Assert.False(genesis.Treasury.IsInitialized);
        foreach(var close in new[]{first,second,replay})
        {
            var result=close.Close.Economic.Result;
            Assert.True(close.Close.Economic.Policy.ExactCivilianMarket);
            Assert.Equal(close.State.Revision,close.Close.Economic.Ordinal);
            Assert.Equal(close.State.Revision,close.State.Treasury.LastSettledEconomicCycleOrdinal);
            Assert.Equal(close.Close.Physical.Calendar.TotalProductionMicro,result.Market.SoldGoodsMicro);
            Assert.True(result.Market.SoldGoodsMicro>0);
            Assert.All(result.Market.Sales,s=>Assert.NotNull(s.ExactAutonomyRoute));
            Assert.All(result.Market.Sales,s=>Assert.Null(s.AutonomyRoute));
            Assert.Equal(result.Market.GrossScaled,result.Market.FreightScaled+result.Market.TreasuryCreditScaled);
            Assert.Equal(consumers.Binding,close.Close.Economic.History.RecomposedBinding);
            Assert.NotNull(close.Nutrition);
        }
        Assert.Equal(2UL,second.State.Revision);
        foreach(var owner in config.Roster.Civilizations)
        {
            Assert.Equal(first.Close.Credits[owner],first.State.Treasury.Get(owner).CashScaled);
            Assert.Equal(first.Close.Credits[owner]+second.Close.Credits[owner],second.State.Treasury.Get(owner).CashScaled);
        }
        Assert.Equal(second.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            replay.Close.Economic.History.ReadExactSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Throws<ArgumentException>(()=>SuefRecomposedEconomicClose.Evaluate(first.Fork(),commands,time,
            provider,rules.Settlement,rules.Cycle,first));
        Console.WriteLine($"GA_EXACT_CIVILIAN_PUBLICATION revision={second.State.Revision} first_goods={first.Close.Economic.Result.Market.SoldGoodsMicro} second_goods={second.Close.Economic.Result.Market.SoldGoodsMicro} remote={first.Close.Economic.Result.Market.RemoteGoodsMicro+second.Close.Economic.Result.Market.RemoteGoodsMicro} first_credit={first.Close.Economic.Result.Market.TreasuryCreditScaled} second_credit={second.Close.Economic.Result.Market.TreasuryCreditScaled} replay=true parity=true");
    }

}
