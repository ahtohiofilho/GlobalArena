using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefExperimentalStartConfigurationTests
{
    [Theory]
    [InlineData(true,false,false,false,8)]
    [InlineData(false,false,false,false,8)]
    [InlineData(false,true,false,false,20)]
    [InlineData(false,true,true,false,20)]
    [InlineData(false,true,true,true,20)]
    public void LaboratoryCompositionPreservesExplicitProfilesWithoutStartingWorld(
        bool tiny,bool minerals,bool sustainability,bool crop,int itemCount)
    {
        var config=SuefExperimentalStartup.Laboratory(new(tiny,minerals,sustainability,crop));
        Assert.Equal(20261013UL,config.World.Seed);
        Assert.Equal(new GoldbergParameters(48,0),config.World.Physical);
        Assert.Equal(new GoldbergParameters(8,0),config.World.Regional);
        Assert.Equal(35,config.World.LandTargetPercent);
        Assert.Equal(7,config.Roster.Civilizations.Count);
        Assert.Equal(new CivilizationId(1UL),config.Human);
        Assert.Equal(6,config.Ai.Count);
        Assert.Equal(itemCount,config.Rules.Settlement.Demand.Commodities.Count());
        Assert.Equal(minerals?1_250_000UL:(ulong?)null,config.Rules.MineralYieldMicro);
        Assert.Equal(!tiny,config.Rules.Nutrition is not null);
        Assert.Equal(sustainability,config.Rules.InventoryDemand is not null);
        Assert.Equal(sustainability,config.Rules.CapitalLossPolicy is not null);
        Assert.Equal(sustainability,config.Rules.SettleExperimentalMaintenance);
        Assert.Same(config.Rules.Settlement.Cargo,config.Rules.Cycle.Cargo);
    }

    [Fact]
    public void ExplicitWorldAndRosterAreRetainedAndInvalidProfilesRejected()
    {
        var profile=new SuefExperimentalStartProfile(false,true,true,true);
        var defaults=SuefExperimentalStartup.Laboratory(profile);
        var world=defaults.World with {Seed=20261014UL};
        var config=SuefExperimentalStartup.Compose(profile,world,3);
        Assert.Same(world,config.World);
        Assert.Equal(3,config.Roster.Civilizations.Count);
        Assert.Equal(2,config.Ai.Count);
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(profile,world,0));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(false,false,true,false),world,3));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(true,true,false,false),world,3));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(false,true,false,true),world,3));
    }
}
