using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHighReliefReviewTests
{
    [Fact]
    public void ExplicitRecipeReconstructsCompressedOpeningAndArchive()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,true,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0),ModerateRiverDensity=true}};
        var model=SuefPlanetMorphologyLab.Model.GeologicalHistory;
        var (source,provider,cycle)=config.PrepareRecomposedCivilian(model,true,100_000,
            calibratedShoreline:true,conservedLakes:true,founderStyle:SuefFounderOpeningStyle.Seeded,compressHighRelief:true);
        Assert.True(provider.World.CompressHighRelief);
        Assert.NotNull(provider.World.ConservedLakes);
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,none,config.Rules.Time,provider,config.Rules.Settlement,cycle);
        var second=first.Advance(none);
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,second);
        stream.Position=0;
        var restored=config.RestoreRecomposedCivilian(stream,model,true,100_000,
            calibratedShoreline:true,conservedLakes:true,founderStyle:SuefFounderOpeningStyle.Seeded,compressHighRelief:true);
        Assert.Equal(second.Hash,restored.Hash);
        Assert.Equal(second.Advance(none).Hash,restored.Advance(none).Hash);
        Console.WriteLine("GA_WORLDGEN22C_REPLAY compressed=true restored=true continued=true");
    }
}
