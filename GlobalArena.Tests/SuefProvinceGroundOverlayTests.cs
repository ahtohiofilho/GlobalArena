using System.Diagnostics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceGroundOverlayTests
{
    private static FoundationSpillMixedLink Link(ulong edge,ulong a,ulong b,ulong ab,ulong ba,
        ulong tariff=0UL,CivilizationId? owner=null)
        =>new(FoundationMixedLocation.Ground(new(a)),FoundationMixedLocation.Ground(new(b)),
            FoundationMixedFreightLinkKind.Ground,ab,ba,1_000_000UL,
            GroundEdge:new StrategicEdgeId(edge),InfrastructureOwner:owner,SellerTariffHalfMicro:tariff);

    [Fact]
    public void DirectedCostsLocalBypassesAndDisconnectedProvincialComponentsRemainExact()
    {
        // Province 1 has an isolated node 9. A cheap natural crossing
        // at 3--5 bypasses the longer installed route through 2--4.
        // A path may also leave and re-enter province 1.
        var provinces=new Dictionary<ulong,ulong>{{1,1},{2,1},{3,1},{4,2},{5,2},{6,2},{7,1},{9,1}};
        var links=new[]{
            Link(1,1,2,4,7),Link(2,2,4,9,2,3,new CivilizationId(2UL)),
            Link(3,1,3,2,3),Link(4,3,5,1,4),Link(5,5,6,1,2),
            Link(6,4,6,3,3),Link(7,6,7,1,1),Link(8,2,7,40,40)};
        ulong[] anchors={1,6,7,9};
        var graph=new SuefProvinceGroundOverlay(provinces,links,anchors);
        foreach(var source in anchors)
            Compare(graph,source,anchors,links);
        Assert.Equal((UInt128)4UL,graph.FindOverlay(1,new[]{6UL})[6]!.Cost);
        Assert.Equal((UInt128)5UL,graph.FindOverlay(1,new[]{7UL})[7]!.Cost);
        Assert.Null(graph.FindOverlay(1,new[]{9UL})[9]);
        Assert.Equal((UInt128)0UL,graph.FindOverlay(9,new[]{9UL})[9]!.Cost);
        Assert.Contains(graph.FindOverlay(1,new[]{6UL})[6]!.Links,l=>l.GroundEdge==new StrategicEdgeId(4UL));
        Assert.DoesNotContain(graph.FindOverlay(1,new[]{6UL})[6]!.Links,l=>l.GroundEdge==new StrategicEdgeId(2UL));
        Assert.True(graph.CacheHits>0);
    }

    [Fact]
    public void SharedPhysicalCrossingIsNotDuplicatedBySeveralShortcutWitnesses()
    {
        var provinces=new Dictionary<ulong,ulong>{{1,1},{2,1},{3,1},{4,2},{5,2},{6,2}};
        var links=new[]{Link(1,1,3,1,1),Link(2,2,3,1,1),Link(3,3,4,1,1),
            Link(4,4,5,1,1),Link(5,4,6,1,1)};
        var graph=new SuefProvinceGroundOverlay(provinces,links,new[]{1UL,2UL,5UL,6UL});
        var a=graph.FindOverlay(1,new[]{5UL})[5]!;
        var b=graph.FindOverlay(2,new[]{6UL})[6]!;
        Audit(1,5,a,links);Audit(2,6,b,links);
        var physicalLoad=new Dictionary<StrategicEdgeId,ulong>();
        foreach(var route in new[]{a,b})
            foreach(var link in route.Links)
            {
                var resource=link.GroundEdge!.Value;
                physicalLoad[resource]=checked(physicalLoad.GetValueOrDefault(resource)+600_000UL);
            }
        Assert.Equal(1_200_000UL,physicalLoad[new StrategicEdgeId(3UL)]);
        Assert.Equal(links[2],Assert.Single(a.Links,l=>l.GroundEdge==new StrategicEdgeId(3UL)));
        Assert.Equal(links[2],Assert.Single(b.Links,l=>l.GroundEdge==new StrategicEdgeId(3UL)));
    }

    [Fact]
    public void WideDirectedSumsDoNotBecomeArtificiallyUnreachable()
    {
        var provinces=new Dictionary<ulong,ulong>{{1,1},{2,1},{3,2}};
        var links=new[]{Link(1,1,2,ulong.MaxValue-1,2),Link(2,2,3,7,3)};
        var graph=new SuefProvinceGroundOverlay(provinces,links,new[]{1UL,3UL});
        Compare(graph,1,new[]{3UL},links);
        Assert.Equal((UInt128)ulong.MaxValue+6UL,graph.FindOverlay(1,new[]{3UL})[3]!.Cost);
        Assert.Equal((UInt128)5UL,graph.FindOverlay(3,new[]{1UL})[1]!.Cost);
    }

    [Fact]
    public void CompactWitnessTreesSurviveEvictionAndRetainExactRoutes()
    {
        var provinces=new Dictionary<ulong,ulong>{{1,1},{2,1},{3,1},{4,2},{5,2},{6,2},{7,3},{8,3},{9,3}};
        var links=new[]{Link(1,1,2,1,4),Link(2,2,3,2,3),Link(3,3,4,1,1),
            Link(4,4,5,1,2),Link(5,5,6,3,2),Link(6,6,7,1,1),
            Link(7,7,8,1,2),Link(8,8,9,1,3),Link(9,1,9,50,60)};
        ulong[] anchors={1,5,9};
        var eager=new SuefProvinceGroundOverlay(provinces,links,anchors);
        var bounded=new SuefProvinceGroundOverlay(provinces,links,anchors,compact:true,sourceBudget:1);
        for(int repeat=0;repeat<2;repeat++)
            foreach(var source in anchors)
            {
                var expected=eager.FindOverlay(source,anchors);
                var actual=bounded.FindOverlay(source,anchors);
                foreach(var target in anchors)
                {
                    Assert.Equal(expected[target]?.Cost,actual[target]?.Cost);
                    Assert.Equal(expected[target]!.Links.ToArray(),actual[target]!.Links.ToArray());
                    Audit(source,target,actual[target]!,links);
                }
                Assert.InRange(bounded.CachedSources,0,1);
                Assert.Equal(0L,bounded.CachedWitnessLinks);
            }
        Assert.True(bounded.Evictions>0);
        Assert.Throws<ArgumentOutOfRangeException>(()=>new SuefProvinceGroundOverlay(provinces,links,anchors,true,0));
    }

    [Fact]
    public void RealPreparedGroundPatchesMatchExistingFineRouteCosts()
    {
        const ulong seed=104729UL;
        int physical=48;
        if(Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_OVERLAY_PHYSICAL") is { } value&&
            (!int.TryParse(value,out physical)||physical is not (48 or 96)))
            throw new ArgumentException("Select G48 or G96.");
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var primary=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)primary.TryAdd(tile,board.Key);
        var land=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        var groups=land.GroupBy(c=>primary[c.Id]).ToDictionary(g=>g.Key,g=>g.ToArray());
        var neighbors=groups.Keys.ToDictionary(p=>p,_=>new HashSet<StrategicCellId>());
        foreach(var cell in land)
            foreach(var adjacent in cell.AdjacentCellIds.Where(n=>world.SurfaceAt(n)==FoundationFineSurfaceKind.Land))
                if(primary[cell.Id]!=primary[adjacent])neighbors[primary[cell.Id]].Add(primary[adjacent]);
        var root=groups.OrderByDescending(g=>g.Value.Length).ThenBy(g=>g.Key.Value).First().Key;
        foreach(int regionLimit in new[]{12,48})
        {
        var selected=new HashSet<StrategicCellId>{root};
        var queue=new Queue<StrategicCellId>();queue.Enqueue(root);
        while(queue.Count>0&&selected.Count<regionLimit)
        {
            foreach(var p in neighbors[queue.Dequeue()].OrderBy(p=>p.Value))
            {
                if(selected.Add(p))queue.Enqueue(p);
                if(selected.Count==regionLimit)break;
            }
        }
        Assert.Equal(regionLimit,selected.Count);
        var known=land.Where(c=>selected.Contains(primary[c.Id]))
            .Select(c=>new PhysicalTacticalTileId(world.Topology.Parameters,c.Id)).ToArray();
        // Explicitly revealed diagnostic patch, not actual player discovery.
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,known);
        var fine=consumers.CreateGroundCoast().CaptureKnown(territory,config.Roster.Civilizations[0]).Land;
        var nodes=fine.KnownLand.ToDictionary(t=>t.FineStrategicCellId.Value,t=>primary[t.FineStrategicCellId].Value);
        var anchors=nodes.GroupBy(p=>p.Value).OrderBy(g=>g.Key)
            .Select(g=>g.OrderBy(p=>p.Key).First().Key).ToArray();
        var links=fine.MixedGroundLinks;
        var linkSet=links.ToHashSet();
        long start=Stopwatch.GetTimestamp();
        var graph=new SuefProvinceGroundOverlay(nodes,links,anchors);
        long buildUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        Assert.True(graph.CrossingDirectedArcs>0);
        int reachable=0,unreachable=0;
        var targets=anchors.Select(n=>new PhysicalTacticalTileId(world.Topology.Parameters,new StrategicCellId(n))).ToArray();
        var expected=new Dictionary<ulong,IReadOnlyDictionary<PhysicalTacticalTileId,SuefFrozenLandRoute?>>();
        start=Stopwatch.GetTimestamp();
        foreach(var source in targets)expected.Add(source.FineStrategicCellId.Value,fine.FindRoutes(source,targets));
        long fineUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        start=Stopwatch.GetTimestamp();
        var actual=anchors.ToDictionary(source=>source,source=>graph.FindOverlay(source,anchors));
        long coldUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        start=Stopwatch.GetTimestamp();
        var warm=anchors.ToDictionary(source=>source,source=>graph.FindOverlay(source,anchors));
        long warmUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        foreach(var source in anchors)
        {
            foreach(var target in targets)
            {
                ulong id=target.FineStrategicCellId.Value;
                var oracle=expected[source][target];var route=actual[source][id];
                Assert.Equal(oracle is null,route is null);
                Assert.Equal(route?.Cost,warm[source][id]?.Cost);
                if(oracle is null){unreachable++;continue;}
                reachable++;
                Assert.Equal(route!.Links.ToArray(),warm[source][id]!.Links.ToArray());
                Assert.Equal((UInt128)oracle.CostHalfMicro,route.Cost);
                Audit(source,id,route,linkSet);
            }
        }
        Assert.True(reachable>anchors.Length);
        // Compare representations with the same route reconstruction and
        // same ordered query batch; existing provider above remains oracle.
        RunVariant("fine",false,int.MaxValue,false);
        RunVariant("eager",false,int.MaxValue,true);
        RunVariant("compact",true,int.MaxValue,true);
        RunVariant("bounded",true,32,true);

        void RunVariant(string name,bool compact,int budget,bool overlay)
        {
            var samples=new List<long>();
            long bytes=GC.GetAllocatedBytesForCurrentThread(),begin=Stopwatch.GetTimestamp();
            var variant=new SuefProvinceGroundOverlay(nodes,links,anchors,compact,budget);
            long setupUs=(long)Stopwatch.GetElapsedTime(begin).TotalMicroseconds;
            long setupBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            for(int pass=0;pass<3;pass++)
            {
                bytes=GC.GetAllocatedBytesForCurrentThread();begin=Stopwatch.GetTimestamp();
                var result=anchors.ToDictionary(source=>source,source=>overlay?
                    variant.FindOverlay(source,anchors):variant.FindFine(source,anchors));
                long us=(long)Stopwatch.GetElapsedTime(begin).TotalMicroseconds;
                long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                samples.Add(us);
                foreach(var source in anchors)
                    foreach(var target in anchors)
                    {
                        var route=result[source][target];
                        Assert.Equal(actual[source][target]?.Cost,route?.Cost);
                        if(route is not null)
                        {
                            if(overlay)Assert.Equal(actual[source][target]!.Links.ToArray(),route.Links.ToArray());
                            Audit(source,target,route,linkSet);
                        }
                    }
                Assert.True(variant.CachedSources<=budget);
                if(compact)Assert.Equal(0L,variant.CachedWitnessLinks);
                Console.WriteLine($"GA_PROVINCE_OVERLAY_VARIANT physical={physical} regions={selected.Count} fine_nodes={variant.FineNodes} terminals={variant.TerminalCount} mode={name} pass={pass+1} setup_us={setupUs} setup_bytes={setupBytes} elapsed_us={us} thread_alloc_bytes={alloc} cached_sources={variant.CachedSources} shortcuts={variant.CachedShortcuts} witness_links={variant.CachedWitnessLinks} tree_nodes={variant.CachedTreeNodes} predecessors={variant.CachedPredecessors} evictions={variant.Evictions} local_settled={variant.LocalSettled} overlay_settled={variant.OverlaySettled} fine_settled={variant.FineSettled}");
            }
            Console.WriteLine($"GA_PROVINCE_OVERLAY_VARIANT_SUMMARY physical={physical} regions={selected.Count} mode={name} cold_us={samples[0]} repeat_mean_us={(samples[1]+samples[2])/2}");
        }

        Console.WriteLine($"GA_PROVINCE_OVERLAY physical={physical} regions={selected.Count} fine_nodes={graph.FineNodes} fine_arcs={graph.FineDirectedArcs} terminals={graph.TerminalCount} cross_arcs={graph.CrossingDirectedArcs} anchors={anchors.Length} reachable={reachable} unreachable={unreachable} build_us={buildUs} existing_fine_us={fineUs} overlay_cold_us={coldUs} overlay_warm_us={warmUs} cached_sources={graph.CachedSources} shortcuts={graph.CachedShortcuts} witness_links={graph.CachedWitnessLinks} local_settled={graph.LocalSettled} overlay_settled={graph.OverlaySettled} cache_hits={graph.CacheHits}");
        }
    }

    private static void Compare(SuefProvinceGroundOverlay graph,ulong source,ulong[] targets,
        IReadOnlyList<FoundationSpillMixedLink> links)
    {
        var fine=graph.FindFine(source,targets);
        var coarse=graph.FindOverlay(source,targets);
        foreach(var target in targets)
        {
            Assert.Equal(fine[target]?.Cost,coarse[target]?.Cost);
            if(coarse[target] is { } route)Audit(source,target,route,links);
        }
    }

    private static void Audit(ulong source,ulong target,SuefProvinceGroundOverlay.Route route,
        IReadOnlyCollection<FoundationSpillMixedLink> links)
    {
        ulong node=source;
        UInt128 cost=0UL;
        foreach(var link in route.Links)
        {
            Assert.Contains(link,links);
            Assert.True(link.A.Ordinal==node||link.B.Ordinal==node);
            bool forward=link.A.Ordinal==node;
            cost=checked(cost+(forward?link.AtoBHalfMicro:link.BtoAHalfMicro)+link.SellerTariffHalfMicro);
            node=forward?link.B.Ordinal:link.A.Ordinal;
        }
        Assert.Equal(target,node);
        Assert.Equal(route.Cost,cost);
    }
}
