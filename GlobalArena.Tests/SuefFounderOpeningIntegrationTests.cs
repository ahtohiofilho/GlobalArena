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
    public void ActualG96GeologicalOpeningReportsFounderFertilityAndExactJointScore()
    {
        const ulong seed=104729;
        const int count=24;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,count,true,
            SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,true,manualRoster:true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)}};
        var (genesis,provider,_)=config.PrepareRecomposedCivilian(SuefPlanetMorphologyLab.Model.GeologicalHistory,
            true,100_000,calibratedShoreline:true,conservedLakes:true,founderStyle:SuefFounderOpeningStyle.Seeded);
        var world=provider.World;
        var cells=world.Topology.Cells;
        int Index(StrategicCellId id)=>checked((int)id.Value-1);
        var land=cells.Select(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        var neighbors=cells.Select(c=>c.AdjacentCellIds.Select(Index).ToArray()).ToArray();
        var primary=provider.Primary;
        var crop=cells.Select(c=>land[Index(c.Id)]?primary.Crops.Values.Max(item=>primary.Quote(
            new PhysicalTacticalTileId(world.Topology.Parameters,c.Id),PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput):0UL).ToArray();
        var eligible=crop.Select((q,j)=>land[j]&&neighbors[j].Any(k=>land[k])&&q>=config.Rules.FounderMinimumCropOutputMicro?q:0UL).ToArray();
        var profile=SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Seeded,seed);
        var weights=SuefWeightedFounderPlacement.Weights(land,crop,profile);
        var reference=SuefWeightedFounderPlacement.Reference(land,seed);
        // Independent full Dijkstra per source, no incremental shared
        // frontier. Compare exact winner at every founding step to both
        // the accepted kernel records and the previous distance-only law.
        long[] Distances(int start)
        {
            var d=Enumerable.Repeat(long.MaxValue,cells.Count).ToArray();
            var queue=new PriorityQueue<int,long>();
            d[start]=0;queue.Enqueue(start,0);
            while(queue.TryDequeue(out int at,out long value))
            {
                if(d[at]!=value)continue;
                foreach(int next in neighbors[at])
                {
                    long trial=checked(value+SuefWeightedFounderPlacement.EdgeWeight(weights[at],weights[next],land[at],land[next],profile));
                    if(trial>=d[next])continue;
                    d[next]=trial;queue.Enqueue(next,trial);
                }
            }
            return d;
        }
        var candidates=Enumerable.Range(0,cells.Count).Where(j=>eligible[j]>0).ToArray();
        int[] Select(bool joint)
        {
            var chosen=new List<int>();
            var d=Distances(reference);
            for(int k=0;k<count;k++)
            {
                int next=candidates.Where(j=>!chosen.Contains(j))
                    .OrderByDescending(j=>joint?(UInt128)eligible[j]*(ulong)d[j]:(UInt128)(ulong)d[j])
                    .ThenByDescending(j=>eligible[j]).ThenBy(j=>j).First();
                chosen.Add(next);
                if(k+1==count)break;
                var added=Distances(next);
                if(k==0)d=added;
                else for(int j=0;j<d.Length;j++)d[j]=Math.Min(d[j],added[j]);
            }
            return chosen.ToArray();
        }
        var actual=genesis.Current.Workers.Workers.OrderBy(x=>x.Owner.Value).ToArray();
        var actualSites=actual.Select(x=>Index(x.TacticalTileId!.Value.FineStrategicCellId)).ToArray();
        var previous=Select(false);
        var expected=Select(true);
        Assert.Equal(expected,actualSites);
        Assert.Equal(count,actualSites.Distinct().Count());
        Assert.All(actual,x=>Assert.Equal(crop[Index(x.TacticalTileId!.Value.FineStrategicCellId)],x.OutputMicroPerTurn));
        var sorted=crop.Where((q,j)=>land[j]).OrderBy(q=>q).ToArray();
        double Percentile(ulong q)=>100.0*sorted.Count(v=>v<=q)/sorted.Length;
        for(int k=0;k<count;k++)
            Console.WriteLine(FormattableString.Invariant($"GA_FOUNDER_FERTILITY seed={seed} owner={k+1} old_tile={previous[k]+1} old_crop={crop[previous[k]]} old_percentile={Percentile(crop[previous[k]]):F2} new_tile={actualSites[k]+1} new_crop={crop[actualSites[k]]} new_percentile={Percentile(crop[actualSites[k]]):F2}"));
        Console.WriteLine(FormattableString.Invariant($"GA_FOUNDER_FERTILITY_PASS seed={seed} physical=96 model=GeologicalHistory count={count} marine={profile.MarineMilli} old_mean={previous.Average(j=>(double)crop[j]):F2} new_mean={actualSites.Average(j=>(double)crop[j]):F2} old_min={previous.Min(j=>crop[j])} new_min={actualSites.Min(j=>crop[j])} exact=true"));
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
