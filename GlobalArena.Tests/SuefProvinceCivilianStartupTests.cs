using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceCivilianStartupTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitHostStartsHybridPublicationAndAdvancesOnlyItsOwnCalendar(bool currentLaw)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        if(currentLaw)config=config.WithCurrentMaritimeLaw();
        config=config with {World=config.World with {LandTargetPercent=35,Regional=new GoldbergParameters(12,0)}};
        var model=SuefPlanetMorphologyLab.Model.CurrentParent;
        Assert.Throws<ArgumentOutOfRangeException>(()=>config.StartProvinceCivilian(model,true,100_000,-1));
        var (source,provider,cycle)=config.PrepareRecomposedCivilian(model,true,100_000);
        Assert.Equal(currentLaw?FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly:
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,cycle.AutonomyLaw);
        var genesis=source.Current;
        var direct=SuefProvinceStationaryPublication.Publish(source,config.Rules.Time,provider,
            config.Rules.Settlement,cycle with {ExactCivilianMarket=true},4096,hybridRegional:true);
        ISuefCivilianPlayerSession player=config.StartProvinceCivilian(model,true,100_000,4096);
        Assert.IsType<SuefProvincePlayerSession>(player);
        Assert.Equal(config.Human,player.Owner);
        Assert.Equal(new SuefCivilianSessionCapabilities(false,false,false),player.Capabilities);
        var opening=player.Read();
        var map=player.Map(1L);
        Assert.Equal(direct.Hash,opening.OpeningHash);
        Assert.Equal(1UL,opening.Snapshot.Turn);
        Assert.Equal(config.Human,opening.Snapshot.Owner);
        Assert.Equal(opening.Snapshot.Tiles.Select(t=>t.Tile),map.Tiles.Select(t=>t.State.Tile));
        var none=Array.Empty<SuefFounderStep>();
        var next=direct.Advance();
        var accepted=player.Submit(opening.OpeningHash,none);
        Assert.Equal(next.Hash,accepted.OpeningHash);
        Assert.Equal(2UL,accepted.Snapshot.Turn);
        Assert.Equal(2UL,player.Map(1L).Turn);
        Assert.NotSame(map,player.Map(1L));
        Assert.Throws<InvalidOperationException>(()=>player.Submit(opening.OpeningHash,none));
        Assert.Same(accepted,player.Read());
        Assert.Same(genesis,source.Current);
        Console.WriteLine("GA_PROVINCE_PLAYER03_HOST hybrid=true explicit=true parity=true no_fallback=true");
    }

    [Fact]
    public void ReferenceRecipePreservesWorkerRatiosAndRequiresExplicitContext()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var selected=config.WithReferenceEconomy();
        var original=config.Rules.Settlement.Demand;
        var demand=selected.Rules.Settlement.Demand;
        foreach(var profile in Enum.GetValues<FoundationPhysicalDemandProfile>())
        {
            Assert.Equal(999_900UL,demand.Commodities.Aggregate(0UL,(sum,i)=>sum+demand.IntensityMicroPerWorker(profile,i)));
            foreach(var item in original.Commodities)
                Assert.Equal((System.Numerics.BigInteger)original.IntensityMicroPerWorker(profile,item)*999_900UL,
                    (System.Numerics.BigInteger)demand.IntensityMicroPerWorker(profile,item)*10_100_000UL);
        }
        Assert.Empty(selected.Rules.InventoryDemand!.Coefficients);
        Assert.Equal(6,selected.Rules.InventoryDemand.Transitions.Count);
        Assert.NotEmpty(config.Rules.InventoryDemand!.Coefficients);
        Assert.Same(config.Rules.Settlement.Cargo,selected.Rules.Settlement.Cargo);
        Assert.Throws<ArgumentException>(()=>config.StartProvinceCivilian(
            SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,4096,referenceEconomy:true));
        var player=Assert.IsType<SuefProvincePlayerSession>(config.StartProvinceCivilian(
            SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,4096,
            calibratedShoreline:true,conservedLakes:true,workerContext:true,continuousTerritorialExperiment:true,
            humanConditionInertia:new(1,10),referenceEconomy:true));
        Assert.True(player.RootMaintenanceEnabled);
        Assert.Equal(999_900UL,player.WorkerBasketMicro);
        Assert.Equal(0UL,player.Read().Snapshot.Turn);
        Assert.Empty(player.Read().Snapshot.OwnCapital);
    }
}
