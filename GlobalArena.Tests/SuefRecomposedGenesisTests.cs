using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedGenesisTests
{
    [Fact]
    public void BindActualFounderCensusAndSeparateNativeAndRecomposedHashes()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var on=new SuefPreparedFaultConsumers(SuefPreparedFaultWorld.Prepare(donor,true),config.Rules,100_000);
        var off=new SuefPreparedFaultConsumers(SuefPreparedFaultWorld.Prepare(donor,false),config.Rules,100_000);
        var a=SuefNewGame.PlaceFaultFounders(on,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var b=SuefNewGame.PlaceFaultFounders(off,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var opening=SuefNewGame.ComposeFaultGenesis(on,a,config.Roster,config.Rules.Nutrition);
        var disabled=SuefNewGame.ComposeFaultGenesis(off,b,config.Roster,config.Rules.Nutrition);
        Assert.Throws<InvalidOperationException>(()=>SuefNewGame.ComposeFaultGenesis(off,a,config.Roster));
        Assert.Throws<InvalidOperationException>(()=>SuefNewGame.ComposeFaultGenesis(on,b,config.Roster));
        var binding=opening.WorldBinding!;
        Assert.True(binding.IsSuefWorld);Assert.True(binding.IsRecomposedSuefWorld);
        Assert.Equal(2002,binding.WorldSignatureFormatVersion);
        Assert.Equal(on.Binding.Sha256Hex,binding.WorldSignatureSha256Hex);
        Assert.Equal(on.Binding.PhysicalParameters,binding.SuefPhysicalParameters);
        Assert.Equal(on.Binding.RegionalParameters.StrategicCellCount,binding.StrategicCellCount);
        Assert.NotEqual(disabled.WorldBinding,binding);
        Assert.Equal(a.Workers.ToArray(),opening.Workers.Workers.ToArray());
        Assert.Equal(0UL,opening.Revision);Assert.False(opening.Treasury.IsInitialized);
        foreach(var w in opening.Workers.Workers)
        {
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(on.World,w.TacticalTileId!.Value);
            var observation=opening.SuefExploration!.Observations.Single(o=>o.Worker==w.Id);
            Assert.Equal(scout.KnownTiles.ToArray(),observation.KnownTiles.ToArray());
            Assert.Equal(new[]{scout.Position},observation.VisitedTiles.ToArray());
            Assert.Equal(FoundationFineSurfaceKind.Land,on.World.SurfaceAt(scout.Position.FineStrategicCellId));
        }
        // Same worker records and one-ring knowledge, distinct binding:
        // no native hash can masquerade as the recomposed opening.
        var native=WorldState.CreateSuefBound(donor,config.Roster,disabled.Workers,config.Rules.Nutrition);
        Assert.True(native.WorldBinding!.IsSuefWorld);
        Assert.False(native.WorldBinding.IsRecomposedSuefWorld);
        Assert.Equal(native.Workers.Workers.ToArray(),disabled.Workers.Workers.ToArray());
        var hasher=new CanonicalWorldStateHasher();
        Assert.NotEqual(hasher.Compute(native),hasher.Compute(disabled));
        Assert.NotEqual(hasher.Compute(opening),hasher.Compute(disabled));
        Assert.Equal(hasher.Compute(opening),hasher.Compute(SuefNewGame.ComposeFaultGenesis(on,a,config.Roster,config.Rules.Nutrition)));
        Assert.Throws<InvalidOperationException>(()=>opening.AdvanceRevision());
        Assert.Throws<InvalidOperationException>(()=>opening.WithWorkers(disabled.Workers));
    }
}
