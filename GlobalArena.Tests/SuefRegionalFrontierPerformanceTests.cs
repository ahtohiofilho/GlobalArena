using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Compare the historical monetary frontier, not a second market law.
// Use precisely the same current physical graph, quote callback, stops,
// capability, interior continuity, targets and legacy witness projection.
public sealed class SuefRegionalFrontierPerformanceTests
{
    private sealed record Sample(long Microseconds,long Bytes);
    private static Sample Measure(Action action)
    {
        long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
        action();
        return new((long)Stopwatch.GetElapsedTime(start).TotalMicroseconds,
            GC.GetAllocatedBytesForCurrentThread()-bytes);
    }

    private static void Equivalent(FoundationDirectAutonomySearchResult? old,FoundationDirectAutonomySearchResult? current)
    {
        if(old is null){Assert.Null(current);return;}
        Assert.NotNull(current);
        Assert.Equal(old.Route.CostHalfMicro,current!.Route.CostHalfMicro);
        Assert.Equal(old.ExpandedWaterLabels,current.ExpandedWaterLabels);
        Assert.Equal(old.ExaminedPhysicalArcs,current.ExaminedPhysicalArcs);
        Assert.Equal(old.AcceptedLabels,current.AcceptedLabels);
        Assert.Equal(old.CachedSeaQuotes,current.CachedSeaQuotes);
        Assert.Equal(old.Route.SettledGroundNodes,current.Route.SettledGroundNodes);
        Assert.Equal(old.Route.Steps.Count,current.Route.Steps.Count);
        for(int i=0;i<old.Route.Steps.Count;i++)
        {
            var a=old.Route.Steps[i];var b=current.Route.Steps[i];
            Assert.Equal(a with {MaritimeLeg=null},b with {MaritimeLeg=null});
            if(a.MaritimeLeg is null){Assert.Null(b.MaritimeLeg);continue;}
            Assert.NotNull(b.MaritimeLeg);
            Assert.Equal(a.MaritimeLeg.AquaticWitness.ToArray(),b.MaritimeLeg!.AquaticWitness.ToArray());
            Assert.Equal(a.MaritimeLeg.CoastalScales.ToArray(),b.MaritimeLeg.CoastalScales.ToArray());
            Assert.Equal(a.MaritimeLeg with {SeaWitness=Array.Empty<FoundationSpillMixedLink>(),CoastalScales=Array.Empty<FoundationCoastalScaleWitness>()},
                b.MaritimeLeg with {SeaWitness=Array.Empty<FoundationSpillMixedLink>(),CoastalScales=Array.Empty<FoundationCoastalScaleWitness>()});
        }
    }

    [Fact]
    public void MatchedRegionalFrontiersReportHistoricalCostAndPreserveEveryWitness()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var ground=consumers.CreateGroundCoast();var admission=consumers.CreateAquaticAdmission();
        var policy=config.Rules.Cycle;var owner=config.Roster.Civilizations.First();
        // Previously validated actual three-water-tile commercial corridor
        // on this fixed seed; extend its physical neighbourhood by BFS.
        // These are detached benchmark knowledge snapshots, not fog reveals.
        var centre=new StrategicCellId(55UL);
        Assert.True(world.WaterGeometry.Tiles[centre].Open);
        var region=new HashSet<StrategicCellId>{centre};
        var ring=new[]{centre};
        for(int radius=1;radius<=8;radius++)
        {
            ring=ring.SelectMany(id=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds)
                .Where(region.Add).Distinct().OrderBy(id=>id.Value).ToArray();
            if(radius is not (4 or 8))continue;
            var known=SuefRevealedTerritorySnapshot.FromPreparedFault(world,region.OrderBy(id=>id.Value)
                .Select(id=>new PhysicalTacticalTileId(world.Topology.Parameters,id)));
            var local=ground.CaptureKnown(known,owner);
            var services=admission.CaptureTerritory(known,local.Coasts.Select(c=>c.Quote));
            var scope=new SuefAquaticResourceScope(admission.WaterFreight,services.Ports,services.Links,
                policy.Sensitivity,policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,
                policy.SeaLearningCargoMicro,seller:owner);
            var opening=scope.FreezeAutonomy(local.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
            var graph=opening.Graph;
            var allowed=graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess)
                .Select(l=>l.PortAccess!.Value).ToHashSet();
            var stops=scope.RepriceScales(null,0U);
            var book=scope.Interior;
            var targets=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
                .Select(n=>new StrategicCellId(n.Ordinal)).OrderBy(n=>n.Value).ToArray();
            var coastal=allowed.Select(p=>p.Land).Distinct().OrderBy(id=>id.Value).ToArray();
            Assert.True(targets.Length>2&&coastal.Length>1&&graph.Locations.Count>5);
            int count=Math.Min(8,coastal.Length);
            var origins=Enumerable.Range(0,count).Select(i=>coastal[i*(coastal.Length-1)/(count-1)]).ToArray();

            HistoricalUInt64AutonomyFrontier Historical()=>new(graph.Locations,graph.Links,allowed,true,opening.SeaReference,
                opening.OriginCapability,opening.SeaQuote,stops,book is null?null:book.Allows,opening.InteriorPrice);
            FoundationDirectAutonomyRoutePreview Adaptive()=>new(graph.Locations,graph.Links,allowed,true,opening.SeaReference,
                opening.OriginCapability,opening.SeaQuote,stops,book is null?null:book.Allows,opening.InteriorPrice);
            var old=Historical();var current=Adaptive();
            IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>[] RunOld()
                =>origins.Select(o=>old.FindRoutes(o,targets)).ToArray();
            IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>[] RunCurrent()
                =>origins.Select(o=>current.FindRoutes(o,targets)).ToArray();
            var baseline=RunOld();
            void Verify(IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>[] result)
            {
                for(int i=0;i<origins.Length;i++)
                    foreach(var target in targets)Equivalent(baseline[i][target],result[i][target]);
            }
            Verify(RunCurrent()); // warm both on identical input
            int reached=baseline.Sum(b=>b.Values.Count(v=>v is not null));
            int maritime=baseline.Sum(b=>b.Values.Count(v=>v?.Route.Steps.Any(s=>s.MaritimeLeg is not null)==true));
            Assert.True(reached>origins.Length&&maritime>0);
            var oldSamples=new List<Sample>();var adaptiveSamples=new List<Sample>();
            var oldBuild=new List<Sample>();var adaptiveBuild=new List<Sample>();
            // Alternate the order to reduce a systematic warm-cache bias.
            // Do not include equality assertions in timed windows.
            void Old()
            {
                IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>[]? result=null;
                oldBuild.Add(Measure(()=>old=Historical()));
                oldSamples.Add(Measure(()=>result=RunOld()));
                Verify(result!);
            }
            void Current()
            {
                IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>[]? result=null;
                adaptiveBuild.Add(Measure(()=>current=Adaptive()));
                adaptiveSamples.Add(Measure(()=>result=RunCurrent()));
                Verify(result!);
            }
            for(int i=0;i<5;i++){if(i%2==0){Old();Current();}else{Current();Old();}}
            void Report(string mode,List<Sample> build,List<Sample> search)
            {
                long Median(IEnumerable<long> v)=>v.OrderBy(x=>x).ElementAt(2);
                Console.WriteLine($"GA_REGIONAL_FRONTIER radius={radius} mode={mode} samples=5 build_median_us={Median(build.Select(s=>s.Microseconds))} build_alloc_bytes={Median(build.Select(s=>s.Bytes))} search_min_us={search.Min(s=>s.Microseconds)} search_median_us={Median(search.Select(s=>s.Microseconds))} search_max_us={search.Max(s=>s.Microseconds)} search_alloc_bytes={Median(search.Select(s=>s.Bytes))}");
            }
            Report("historical_uint64",oldBuild,oldSamples);Report("adaptive",adaptiveBuild,adaptiveSamples);
            using var diagnostic=FoundationAdaptiveMoneyDiagnostics.Begin();
            var diagnosticResult=RunCurrent();
            diagnostic.Dispose();
            Verify(diagnosticResult);
            Assert.Equal(origins.Length,diagnostic.Searches);
            Assert.True(diagnostic.Labels(0)>0&&diagnostic.ExpandedWater>0&&diagnostic.ExaminedArcs>0);
            Assert.Equal(0L,diagnostic.Labels(1)+diagnostic.Labels(2));
            Console.WriteLine($"GA_REGIONAL_FRONTIER_WORK radius={radius} tiles={region.Count} vertices={graph.Locations.Count} links={graph.Links.Count} ports={allowed.Count} origins={origins.Length} targets={targets.Length} reached={reached} maritime={maritime} ground_expanded={diagnostic.ExpandedGround} water_expanded={diagnostic.ExpandedWater} arcs={diagnostic.ExaminedArcs} labels={diagnostic.Labels(0)} operations={diagnostic.TotalOperations(0)} money_bytes={Unsafe.SizeOf<FoundationWideMoney>()} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture} parity=true");
        }
    }
}
