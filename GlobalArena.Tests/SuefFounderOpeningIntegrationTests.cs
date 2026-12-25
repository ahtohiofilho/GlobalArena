using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFounderOpeningIntegrationTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(24)]
    public void ManualRosterIsExplicitAndLegacyBoundRemains(int count)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729,48,count,manualRoster:true);
        Assert.Equal(count,config.Roster.Civilizations.Count);
        Assert.Equal(count-1,config.Ai.Count);
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.MilitaryCandidate(104729,48,25,manualRoster:true));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.MilitaryCandidate(104729,48,24));
    }

    [Fact]
    public void CatalogueHasFourDistinctReproducibleStyles()
    {
        Assert.Equal(new[]{25,250,500,1000},SuefFounderOpeningCatalogue.Styles.Select(s=>(int)s).ToArray());
        foreach(var style in SuefFounderOpeningCatalogue.Styles)
        {
            var profile=SuefFounderOpeningCatalogue.Profile(style,104729UL);
            Assert.Equal((int)style,profile.MarineMilli);
            Assert.Equal(0,profile.CoastBarrierMilli);
        }
        var selected=Enumerable.Range(0,128).Select(i=>SuefFounderOpeningCatalogue.Resolve(
            SuefFounderOpeningStyle.Seeded,(ulong)i)).ToArray();
        Assert.Equal(4,selected.Distinct().Count());
        Assert.Equal(selected,Enumerable.Range(0,128).Select(i=>SuefFounderOpeningCatalogue.Resolve(
            SuefFounderOpeningStyle.Seeded,(ulong)i)).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefFounderOpeningCatalogue.Profile((SuefFounderOpeningStyle)99,0));
    }

    [Fact]
    public void NativeWeightedMilitaryOpeningUsesTrustedRingAndReplayRejectsNeutralRecipe()
    {
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {FounderStyle=SuefFounderOpeningStyle.Mixed};
        var geography=SuefNewGame.Prepare(config.World);
        var game=SuefNewGame.StartPrepared(geography,rules,config.Roster,config.Human,config.Ai);
        var before=game.Session.Current;
        Assert.Equal(7,before.Diplomacy.MandatoryWarRing.Count);
        Assert.Equal(7,before.Diplomacy.Relations.Count);
        Assert.All(before.Workers.Workers,w=>Assert.True(w.OutputMicroPerTurn>=rules.FounderMinimumCropOutputMicro));
        var founders=SuefNewGame.PlaceFounders(geography,game.Session.CurrentProvider.PrimaryProduction!,config.Roster,true,
            rules.FounderMinimumCropOutputMicro,SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Mixed,seed));
        Assert.Equal(0UL,before.Revision);
        Assert.Equal(founders.Workers.Select(w=>(w.Owner,w.TacticalTileId)).ToArray(),
            before.Workers.Workers.Select(w=>(w.Owner,w.TacticalTileId)).ToArray());
        var first=game.Session.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(1UL,first.State.Revision);
        Assert.Equal(before.Diplomacy.MandatoryWarRing.ToArray(),first.State.Diplomacy.MandatoryWarRing.ToArray());
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,game.Session);
        byte[] bytes=archive.ToArray();
        var restored=SuefNewGame.RestoreAcceptedPrepared(new MemoryStream(bytes),geography,rules,config.Roster,config.Human);
        var hasher=new CanonicalWorldStateHasher();
        Assert.Equal(first.Hash,hasher.Compute(restored.Session.Current));
        Assert.Equal(before.Diplomacy.MandatoryWarRing.ToArray(),restored.Session.Current.Diplomacy.MandatoryWarRing.ToArray());
        Assert.Throws<InvalidDataException>(()=>SuefNewGame.RestoreAcceptedPrepared(new MemoryStream(bytes),geography,
            config.Rules,config.Roster,config.Human));
        Assert.Equal(game.Session.Advance(Array.Empty<SuefFounderStep>()).Hash,
            restored.Session.Advance(Array.Empty<SuefFounderStep>()).Hash);
    }

    [Fact]
    public void WeightedCivilianOpeningRetainsMandatoryRingThroughAcceptedClosesAndExactReplay()
    {
        const ulong seed=104729UL;
        const SuefFounderOpeningStyle style=SuefFounderOpeningStyle.Mixed;
        const SuefPlanetMorphologyLab.Model model=SuefPlanetMorphologyLab.Model.CurrentParent;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)}};
        var request=new SuefRecomposedCollectiveDiscoveryRequest(Array.Empty<SuefRecomposedDiscoveryRequest>(),4);
        var host=config.StartRecomposedCivilian(model,true,100_000,request,calibratedShoreline:true,founderStyle:style);
        var first=host.Current;
        var ring=first.State.Diplomacy.MandatoryWarRing.ToArray();
        Assert.Equal(7,ring.Length);
        Assert.Equal(7,first.State.Diplomacy.Relations.Count);
        Assert.All(first.State.Diplomacy.Relations,r=>Assert.True(first.State.Diplomacy.IsMandatoryWar(r.First,r.Second)));
        Assert.Equal(CanonicalWorldStateHasher.MandatoryWarRingFormatVersion,first.Hash.FormatVersion);
        Assert.NotNull(first.ReplayTail);
        var second=first.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(2UL,second.State.Revision);
        Assert.Equal(ring,second.State.Diplomacy.ActiveWarRing.ToArray());
        Assert.Equal(first.State.Diplomacy.Relations.Select(r=>(r.First,r.Second,r.Relation)).ToArray(),
            second.State.Diplomacy.Relations.Select(r=>(r.First,r.Second,r.Relation)).ToArray());
        using var archive=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(archive,second);
        var bytes=archive.ToArray();
        using var source=new MemoryStream(bytes);
        var restored=config.RestoreRecomposedCivilian(source,model,true,100_000,calibratedShoreline:true,founderStyle:style);
        Assert.Equal(second.Hash,restored.Hash);
        Assert.NotNull(second.ProvincePresence);
        Assert.NotNull(restored.ProvincePresence);
        Assert.Equal(second.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            restored.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        foreach(var row in first.ProvincePresence!.Assignment.Names)
            Assert.Equal(row.Value,second.ProvincePresence.Assignment.Names[row.Key]);
        Assert.Equal(ring,restored.State.Diplomacy.MandatoryWarRing.ToArray());
        Assert.Equal(second.State.Workers.Workers.Select(w=>(w.Owner,w.TacticalTileId)).ToArray(),
            restored.State.Workers.Workers.Select(w=>(w.Owner,w.TacticalTileId)).ToArray());
        using var roundtrip=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(roundtrip,restored);
        Assert.Equal(bytes,roundtrip.ToArray());
        Assert.Equal(second.Advance(Array.Empty<SuefFounderStep>()).Hash,
            restored.Advance(Array.Empty<SuefFounderStep>()).Hash);
        // A neutral opening with the same geography and founder positions is
        // not a valid substitute for the founding diplomacy in an archive.
        var (genesis,provider,cycle)=config.PrepareRecomposedCivilian(model,true,100_000,calibratedShoreline:true,founderStyle:style);
        var neutral=genesis.Current.Diplomacy;
        Assert.NotEmpty(neutral.MandatoryWarRing);
        // Build the wrong recipe from the same prepared geography instead
        // of regenerating the entire planet a third time.
        var consumers=new SuefPreparedFaultConsumers(provider.World,config.Rules,100_000,allowVerifiedTierHydrology:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(style,seed));
        var wrong=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        Assert.Empty(wrong.Current.Diplomacy.MandatoryWarRing);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(new MemoryStream(bytes),wrong,
            config.Rules.Time,provider,config.Rules.Settlement,cycle));
        Console.WriteLine($"GA_FOUNDER_OPENING_REPLAY seed={seed} style={style} turns={restored.State.Revision} ring={ring.Length} bytes={bytes.Length} canonical=true wrong_genesis_rejected=true");
    }
}
