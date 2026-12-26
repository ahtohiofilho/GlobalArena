using System.Numerics;
using GlobalArena.Foundation.Agriculture;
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
    public void HistoricalCropPreferenceIsPreservedButCannotOverrideWaterAvailability()
    {
        // Documentary witness of the unchanged crop-specific suitability.
        // Sorghum can prefer a dry site, but natural output must respect water.
        var profile=CropCatalog.Get(CropId.Sorghum);
        var optimum=new AgriculturalNode(profile.IdealTemperature,profile.IdealMoisture,0,true);
        var cover=SuefLandCoverReading.FromClimate(optimum.MoistureRaw,optimum.TemperatureRaw);
        Assert.Equal(AgriculturalSuitability.Scale,AgriculturalSuitability.Evaluate(CropId.Sorghum,optimum));
        Assert.Equal(SuefAgriculturalVisualBand.Desert,cover.VisualBand);
        Assert.Equal(185_000L,cover.AgriculturalReferenceMicro);
        var zero=optimum with {MoistureRaw=0};
        int zeroScore=AgriculturalSuitability.Evaluate(CropId.Sorghum,zero);
        Assert.Equal(908_614,zeroScore);
        Assert.Equal(50_000L,SuefLandCoverReading.FromClimate(0,zero.TemperatureRaw).AgriculturalReferenceMicro);
        var refs=new SuefPrimaryProductionReferences(1_000_000UL,1_000_000UL,1_000_000UL);
        var dry=SuefTierPrimaryProductionLab.GeometricTile(refs,optimum.TemperatureRaw,optimum.MoistureRaw,true,0);
        var zeroWater=SuefTierPrimaryProductionLab.GeometricTile(refs,optimum.TemperatureRaw,0,true,0);
        int sorghum=CropCatalog.IndexOf(CropId.Sorghum);
        int rice=CropCatalog.IndexOf(CropId.Rice);
        Assert.Equal(185_000UL,dry.Crops[sorghum]);
        Assert.Equal(45_430UL,zeroWater.Crops[sorghum]);
        Assert.True(dry.Crops[sorghum]>dry.Crops[rice]);
        Assert.All(dry.Crops,q=>Assert.InRange(q,0UL,185_000UL));
        Assert.All(zeroWater.Crops,q=>Assert.InRange(q,0UL,50_000UL));
        Assert.Equal(1_000_000L,WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(650_000));
        Assert.Equal(1_000_000L,WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(1_000_000));
        long previous=0;
        for(long moisture=0;moisture<=1_000_000;moisture+=1000)
        {
            long factor=WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(moisture);
            Assert.InRange(factor,previous,1_000_000L);
            previous=factor;
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(-1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>WorldGenerationV2AgriculturalProductivity.DryWaterAvailability(1_000_001));
        Console.WriteLine($"GA_AGRICULTURE_WATER_WITNESS crop=Sorghum moisture=150000 before=1000000 after={dry.Crops[sorghum]} zero_moisture_before={zeroScore} zero_moisture_after={zeroWater.Crops[sorghum]}");
        foreach(int moisture in new[]{0,100_000,150_000,200_000,300_000,400_000,500_000,650_000,800_000,1_000_000})
        {
            // Each crop at its own temperature optimum, flat snow-free land
            // except for the actual existing thermal (snow) response.
            var rows=CropCatalog.All.Select(c=>{
                var node=new AgriculturalNode(c.IdealTemperature,moisture,0,true);
                var output=FoundationLandClimateResponse.LimitAgriculturalOutput(
                    (ulong)AgriculturalSuitability.Evaluate(c.Id,node),node.TemperatureRaw);
                var actual=SuefTierPrimaryProductionLab.GeometricTile(refs,node.TemperatureRaw,moisture,true,0)
                    .Crops[CropCatalog.IndexOf(c.Id)];
                long factor=moisture>=650_000?1_000_000L:WorldGenerationV2AgriculturalProductivity.MoistureYield(moisture);
                Assert.Equal((ulong)((UInt128)output*(ulong)factor/1_000_000U),actual);
                return $"{c.Id}:{output}->{actual}";
            });
            Console.WriteLine($"GA_AGRICULTURE_CURVE moisture={moisture} visual_reference={WorldGenerationV2AgriculturalProductivity.MoistureYield(moisture)} crop_reference_fraction={string.Join(",",rows)}");
        }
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
        AuditAgriculture(world,primary,land,crop,actualSites,seed);
        // Detached re-selection on the very same final conserved water
        // field. Independent of founder placement and UI camera position.
        long Scale(long value)=>SuefRetentionIntegratedCandidate.ScaleCutoff(value,23_042,cells.Count);
        var moderate=SuefTierRiverMaterializationLab.Read(world.Topology,world.Relief,world.Geography,
            world.Retention,Scale(6_000_000),Scale(12_000_000),Scale(24_000_000));
        var oldLinks=world.Rivers.Rivers.Select(r=>r.Flow.Link).ToHashSet();
        var newLinks=moderate.Rivers.Select(r=>r.Flow.Link).ToHashSet();
        Assert.True(newLinks.IsProperSupersetOf(oldLinks));
        HashSet<StrategicCellId> Banks(SuefTierRiverMaterializationLab.Result result)
        {
            var banks=new HashSet<StrategicCellId>();
            foreach(var r in result.Rivers)
            {
                var bank=world.Geography.Graph.Links[r.Flow.Link].Bank;
                foreach(var cell in world.Topology.Edges[checked((int)r.Edge!.Value.Value-1)].IncidentCellIds)
                    if((!bank.HasValue||bank.Value==cell)&&land[Index(cell)])banks.Add(cell);
            }
            return banks;
        }
        var oldBanks=Banks(world.Rivers);var newBanks=Banks(moderate);
        int WetWithoutRiver(HashSet<StrategicCellId> banks)=>world.Soil.Count(s=>land[Index(s.Cell)]&&
            s.IncidentFlowRaw>0&&s.EffectiveMoistureRaw-world.Geography.Tiles[Index(s.Cell)].MoistureRaw>=100_000L&&
            !banks.Contains(s.Cell));
        Console.WriteLine($"GA_SUEF_RIVER_DENSITY_G96 seed={seed} old={oldLinks.Count} new={newLinks.Count} added={newLinks.Count-oldLinks.Count} land_banks={oldBanks.Count}/{newBanks.Count} wet_without_river={WetWithoutRiver(oldBanks)}/{WetWithoutRiver(newBanks)} parallel={moderate.ParallelPhysicalEdges} vertical={moderate.VerticalWitnesses.Count} same_final_water=true");
    }

    // Read-only audit of the SAME prepared world and bound economic quote.
    // No extra world generation, accepted turns, new thresholds or policies.
    private static void AuditAgriculture(SuefPreparedFaultWorld world,SuefPrimaryProduction primary,
        bool[] land,ulong[] crop,int[] founders,ulong seed)
    {
        var areas=world.ConservedLakes!.ProductiveArea;
        var reference=primary.References.CropYieldMicro;
        var sorted=crop.Where((_,j)=>land[j]).OrderBy(q=>q).ToArray();
        ulong topDecile=sorted[(sorted.Length-1)*90/100];
        ulong OldQuote(int j,CropId id)
        {
            var tile=world.Geography.Tiles[j];
            var soil=world.Soil[j];
            int suitability=AgriculturalSuitability.Evaluate(id,new AgriculturalNode(
                checked((int)tile.TemperatureRaw),checked((int)soil.EffectiveMoistureRaw),0,true));
            ulong unbounded=(ulong)((UInt128)reference*(uint)suitability/AgriculturalSuitability.Scale);
            ulong thermal=FoundationLandClimateResponse.LimitAgriculturalOutput(unbounded,tile.TemperatureRaw);
            return (ulong)((UInt128)thermal*(uint)areas[j].CultivableMicro/SuefGeometricProductiveArea.Scale);
        }
        var rows=Enumerable.Range(0,land.Length).Where(j=>land[j]).Select(j=>{
            var tile=world.Geography.Tiles[j];
            var soil=world.Soil[j];
            var cover=SuefLandCoverReading.FromClimate(world.EffectiveMoistureAt(tile.Cell),tile.TemperatureRaw);
            Assert.Equal(soil.EffectiveMoistureRaw,cover.MoistureRaw);
            long factor=soil.EffectiveMoistureRaw>=650_000?1_000_000L:
                WorldGenerationV2AgriculturalProductivity.MoistureYield(soil.EffectiveMoistureRaw);
            ulong bestOld=0,bestNew=0;
            var node=new PhysicalTacticalTileId(world.Topology.Parameters,tile.Cell);
            foreach(var id in CropCatalog.All.Select(c=>c.Id))
            {
                ulong old=OldQuote(j,id);
                ulong expected=(ulong)((UInt128)old*(ulong)factor/1_000_000U);
                ulong actual=primary.Quote(node,PhysicalWorkerOccupation.Agriculture,primary.Crops[id]).WholeTurnOutput;
                Assert.Equal(expected,actual);
                Assert.True(actual<=old);
                bestOld=Math.Max(bestOld,old);
                bestNew=Math.Max(bestNew,actual);
            }
            Assert.Equal(bestNew,crop[j]);
            if(cover.VisualBand==SuefAgriculturalVisualBand.Desert)
                Assert.True((UInt128)bestNew*1_000_000U<=(UInt128)reference*400_000U);
            return (Index:j,Band:cover.VisualBand,Visual:cover.AgriculturalReferenceMicro,
                Snow:cover.SnowMicro,Terrain:soil.Terrain,Output:crop[j],OldOutput:bestOld);
        }).ToArray();
        Console.WriteLine($"GA_AGRICULTURE_WORLD seed={seed} physical=96 model=GeologicalHistory land={rows.Length} crop_reference={reference} p90_output={topDecile}");
        foreach(var band in Enum.GetValues<SuefAgriculturalVisualBand>())
        {
            // Ordinary snow-free land only: the palette has independent
            // snow, highland and wetland accents. No forced band quota.
            var group=rows.Where(r=>r.Band==band&&r.Snow==0&&r.Terrain!=SuefTerrainKind.Wetland).ToArray();
            if(group.Length==0){Console.WriteLine($"GA_AGRICULTURE_BAND band={band} count=0");continue;}
            Console.WriteLine(FormattableString.Invariant($"GA_AGRICULTURE_BAND band={band} count={group.Length} top_decile={group.Count(r=>r.Output>=topDecile)} old_mean_output={group.Average(r=>(double)r.OldOutput):F2} mean_output={group.Average(r=>(double)r.Output):F2} max_output={group.Max(r=>r.Output)} mean_visual={group.Average(r=>(double)r.Visual):F2} founders={group.Count(r=>founders.Contains(r.Index))}"));
        }
        foreach(int j in founders)
        {
            var t=world.Geography.Tiles[j];
            var soil=world.Soil[j];
            var area=areas[j];
            var cover=SuefLandCoverReading.FromClimate(world.EffectiveMoistureAt(t.Cell),t.TemperatureRaw);
            var node=new PhysicalTacticalTileId(world.Topology.Parameters,t.Cell);
            var quotes=CropCatalog.All.Select(c=>(Crop:c.Id,Output:primary.Quote(node,
                PhysicalWorkerOccupation.Agriculture,primary.Crops[c.Id]).WholeTurnOutput)).ToArray();
            // Independently reconstruct the exact arithmetic of the live
            // quote from the disclosed climate and cultivable fraction.
            foreach(var q in quotes)
            {
                int suitability=AgriculturalSuitability.Evaluate(q.Crop,new AgriculturalNode(
                    checked((int)t.TemperatureRaw),checked((int)soil.EffectiveMoistureRaw),0,true));
                ulong unbounded=(ulong)((UInt128)reference*(uint)suitability/AgriculturalSuitability.Scale);
                ulong thermal=FoundationLandClimateResponse.LimitAgriculturalOutput(unbounded,t.TemperatureRaw);
                ulong prior=(ulong)((UInt128)thermal*(uint)area.CultivableMicro/SuefGeometricProductiveArea.Scale);
                long water=soil.EffectiveMoistureRaw>=650_000?1_000_000L:
                    WorldGenerationV2AgriculturalProductivity.MoistureYield(soil.EffectiveMoistureRaw);
                ulong actual=(ulong)((UInt128)prior*(ulong)water/1_000_000U);
                Assert.Equal(actual,q.Output);
            }
            var best=quotes.OrderByDescending(q=>q.Output).ThenBy(q=>q.Crop).First();
            Assert.Equal(crop[j],best.Output);
            long height=world.Relief.Center(t.Cell)-world.Geography.SeaLevelRaw;
            double percentile=100.0*sorted.Count(q=>q<=best.Output)/sorted.Length;
            Console.WriteLine(FormattableString.Invariant($"GA_AGRICULTURE_FOUNDER owner={Array.IndexOf(founders,j)+1} tile={j+1} terrain={soil.Terrain} visual_band={cover.VisualBand} climate_moisture={t.MoistureRaw} effective_moisture={soil.EffectiveMoistureRaw} temperature={t.TemperatureRaw} elevation_raw={height} snow={cover.SnowMicro} wet_area={area.WetMicro} slope_loss={area.DrySlopeLossMicro} cultivable={area.CultivableMicro} visual_reference={cover.AgriculturalReferenceMicro} best={best.Crop} output={best.Output} percentile={percentile:F2} crops={string.Join(",",quotes.Select(q=>$"{q.Crop}:{q.Output}"))}"));
        }
        // Actual site that motivated the correction, independently of
        // where the new founder selection places owner 8.
        const int witness=18465-1;
        var oldSite=rows.Single(r=>r.Index==witness);
        Assert.Equal(SuefAgriculturalVisualBand.Desert,oldSite.Band);
        Assert.Equal(1_458_937UL,oldSite.OldOutput);
        Assert.Equal(519542UL,oldSite.Output);
        Assert.DoesNotContain(witness,founders);
        Assert.All(founders,j=>Assert.NotEqual(SuefAgriculturalVisualBand.Desert,rows.Single(r=>r.Index==j).Band));
        Console.WriteLine($"GA_AGRICULTURE_WATER_SITE tile=18465 old={oldSite.OldOutput} new={oldSite.Output} visual_band={oldSite.Band} still_founder={founders.Contains(witness)}");
        Console.WriteLine($"GA_AGRICULTURE_AUDIT_PASS seed={seed} founders={founders.Length} same_world=true quotes_reconstructed=true dry_bound=true all_land=true palette_unchanged=true");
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
