using System.Diagnostics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Detached scalability lab, exercising the existing actual civilian publication.
// No gameplay admission, scenario balance, or production routing changes.
public sealed class SuefProvinceEconomicBaselineTests
{
    private const int Owners=20;
    private const int MaximumWorkersPerOwner=15;
    private const ulong Seed=104729UL;
    private sealed record Entry(int Rank,PhysicalWorkerRuntimeRecord Worker);

    [Fact]
    public void FineFirstCivilianBaselineUsesTwentyOwnersAndReportsActualCloses()
    {
        bool scale=Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_SCALE")=="1";
        int physical=48;
        if(scale&&Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_PHYSICAL") is { } resolution&&
           (!int.TryParse(resolution,out physical)||physical is not (48 or 96)))
            throw new ArgumentException("Select physical 48 or 96 for the explicit scale lab.");

        // Keep the currently admitted candidate rules, but use an explicit
        // larger diagnostic roster and the same G12 partition at both resolutions.
        var candidate=SuefExperimentalStartup.MilitaryCandidate(Seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var roster=new CivilizationRuntimeState(Enumerable.Range(1,Owners).Select(i=>new CivilizationId((ulong)i)).ToArray());
        var options=candidate.World with {Regional=new GoldbergParameters(12,0)};
        var rules=candidate.Rules with {Settlement=new FoundationAuthoritativeEconomicSettlementPolicy(
            candidate.Rules.Settlement.Demand,candidate.Rules.Cycle.Cargo,
            roster.Civilizations.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray())};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var clock=Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,
            allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        long prepareMs=clock.ElapsedMilliseconds;
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,roster,true,rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Mixed,Seed));
        var entries=BuildCensus(world,provider.Primary,regions,founders.Workers,
            scale?MaximumWorkersPerOwner:1,out int nonlocalPlacements);
        Console.WriteLine($"GA_PROVINCE_BASE_SETUP seed={Seed} physical={physical} regions={donor.Boards.Count} fine_nodes={world.Topology.Cells.Count} owners={Owners} prepare_ms={prepareMs} fixture_ms={clock.ElapsedMilliseconds-prepareMs} nonlocal_placements={nonlocalPlacements} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture} processors={Environment.ProcessorCount}");
        Assert.Equal(1442,donor.Boards.Count);
        foreach(int perOwner in scale?new[]{1,5,15}:new[]{1})
        {
            var workers=entries.Where(e=>e.Rank<perOwner).Select(e=>e.Worker).OrderBy(w=>w.Id.Value).ToArray();
            Assert.Equal(Owners*perOwner,workers.Length);
            Assert.Equal(workers.Length,workers.Select(w=>w.TacticalTileId!.Value).Distinct().Count());
            Assert.All(workers.GroupBy(w=>w.Owner),g=>Assert.Equal(perOwner,g.Count()));
            // These are controlled initial censuses, not free purchases in
            // a live game. Neutral diplomacy isolates economic throughput.
            var census=new PhysicalWorkerRuntimeState(workers,true,true);
            var source=SuefNewGame.ComposeFaultExploration(consumers,new SuefRecomposedFounderPlacement(consumers,census),
                roster,rules.Nutrition);
            var before=new CanonicalWorldStateHasher().Compute(source.Current);
            var empty=Array.Empty<SuefFounderStep>();
            var elapsed=new List<long>();
            SuefRecomposedFirstPublication? prior=null;
            int count=scale?4:2;
            for(int turn=1;turn<=count;turn++)
            {
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long start=Stopwatch.GetTimestamp();
                var next=prior is null
                    ?SuefRecomposedFirstPublication.Publish(source,empty,rules.Time,provider,rules.Settlement,policy)
                    :prior.Advance(empty);
                long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
                if(turn>1)elapsed.Add(us);
                Verify(next,workers.Length,(ulong)turn);
                var arm=next.Close.Economic.Result.Market;
                var market=next.Close.Physical.Market;
                ulong cross=arm.Sales.Where(s=>regions[s.Source.FineStrategicCellId]!=regions[s.Destination.FineStrategicCellId])
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
                var known=next.State.SuefExploration!.Observations.SelectMany(o=>o.KnownTiles).Distinct().Count();
                Console.WriteLine($"GA_PROVINCE_BASE_TURN physical={physical} workers={workers.Length} occupied_regions={workers.Select(w=>w.CellId).Distinct().Count()} known_tiles={known} turn={turn} elapsed_us={us} thread_alloc_bytes={allocated} managed_heap_bytes={GC.GetTotalMemory(false)} gc0={GC.CollectionCount(0)-g0} gc1={GC.CollectionCount(1)-g1} gc2={GC.CollectionCount(2)-g2} lots={market.SupplyLots.Count} demand_rows={market.DemandByCivilization.Count} sales={arm.Sales.Count} produced={next.Close.Physical.Calendar.TotalProductionMicro} sold={arm.SoldGoodsMicro} remote={arm.RemoteGoodsMicro} cross_region={cross} freight_scaled={arm.FreightScaled} treasury_credit_scaled={arm.TreasuryCreditScaled}");
                if(turn==count)
                {
                    // Separate diagnostics/replay from unprofiled latency.
                    // Compare same prior, not different economic histories.
                    using var work=FoundationAdaptiveMoneyDiagnostics.Begin();
                    using var phases=FoundationTurnProfiler.Begin(true)!;
                    var repeat=prior!.Advance(empty);
                    Assert.Equal(next.Hash,repeat.Hash);
                    Assert.Equal(arm.SoldGoodsMicro,repeat.Close.Economic.Result.Market.SoldGoodsMicro);
                    Console.WriteLine($"GA_PROVINCE_BASE_WORK physical={physical} workers={workers.Length} turn={turn} searches={work.Searches} ground={work.ExpandedGround} water={work.ExpandedWater} arcs={work.ExaminedArcs} cached_sea={work.CachedSeaQuotes} repeat_hash=true");
                    foreach(var row in phases.Read())
                        Console.WriteLine($"GA_PROVINCE_BASE_PHASE physical={physical} workers={workers.Length} phase={row.Phase} calls={row.Calls} inclusive_us={row.ElapsedMicroseconds} thread_alloc_bytes={row.AllocatedBytes}");
                }
                prior=next;
            }
            elapsed.Sort();
            Console.WriteLine($"GA_PROVINCE_BASE_SUMMARY physical={physical} workers={workers.Length} consecutive_samples={elapsed.Count} min_us={elapsed[0]} median_us={elapsed[elapsed.Count/2]} max_us={elapsed[^1]}");
            Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
            Assert.Empty(source.AcceptedSteps);
        }
    }

    private static void Verify(SuefRecomposedFirstPublication next,int workers,ulong ordinal)
    {
        Assert.Equal(ordinal,next.State.Revision);
        Assert.Equal(ordinal,next.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(workers,next.State.Workers.Workers.Count);
        Assert.Equal(Owners,next.State.Civilizations.Civilizations.Count);
        Assert.Equal(next.Close.Physical.Calendar.TotalProductionMicro,next.Close.Economic.Result.Market.SoldGoodsMicro);
        Assert.True(next.Close.Physical.Calendar.TotalProductionMicro>0UL);
        Assert.Equal(next.Hash,new CanonicalWorldStateHasher().Compute(next.State));
    }

    private static Entry[] BuildCensus(SuefPreparedFaultWorld world,SuefPrimaryProduction primary,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> founders,int maximum,out int nonlocalPlacements)
    {
        var roots=founders.OrderBy(w=>w.Owner.Value).ToArray();
        var occupied=roots.Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        var entries=roots.Select(w=>new Entry(0,w)).ToList();
        var crops=primary.Crops.Values.OrderBy(i=>i.Value).Select(i=>(Role:PhysicalWorkerOccupation.Agriculture,Item:i))
            .ToArray();
        var roles=crops.Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone)).ToArray();
        int fallback=0;
        foreach(var root in roots)
        {
            var origin=root.TacticalTileId!.Value.FineStrategicCellId;
            var queue=new Queue<StrategicCellId>();queue.Enqueue(origin);
            var seen=new HashSet<StrategicCellId>{origin};
            int rank=1;
            void Admit(StrategicCellId tile)
            {
                if(occupied.Contains(tile)||world.SurfaceAt(tile)!=FoundationFineSurfaceKind.Land)return;
                var node=new PhysicalTacticalTileId(world.Topology.Parameters,tile);
                var preference=rank%3==1?PhysicalWorkerOccupation.Forestry:
                    rank%3==2?PhysicalWorkerOccupation.Mining:PhysicalWorkerOccupation.Agriculture;
                var choices=roles.Select(r=>(r.Role,r.Item,Output:primary.Quote(node,r.Role,r.Item).WholeTurnOutput))
                    .Where(r=>r.Output>0UL).OrderByDescending(r=>r.Role==preference)
                    .ThenByDescending(r=>r.Output).ThenBy(r=>r.Item.Value).ToArray();
                if(choices.Length==0)return;
                var selected=choices[0];
                var worker=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId((ulong)entries.Count+1UL),root.Owner,
                    regions[tile],selected.Item,selected.Output,PhysicalWorkerActivity.Producing,1_000_000U,node,selected.Role);
                occupied.Add(tile);
                entries.Add(new(rank++,worker));
            }
            while(queue.Count>0&&rank<maximum)
            {
                var tile=queue.Dequeue();Admit(tile);
                foreach(var n in world.Topology.Cells[checked((int)tile.Value-1)].AdjacentCellIds.OrderBy(n=>n.Value))
                    if(world.SurfaceAt(n)==FoundationFineSurfaceKind.Land&&seen.Add(n))queue.Enqueue(n);
            }
            // If the initial island/component is too small, permit an explicit
            // detached settlement elsewhere. Count it, never silently reduce
            // the population or invent a passage. No gameplay migration here.
            if(rank<maximum)
                foreach(var cell in world.Topology.Cells)
                {
                    if(rank==maximum)break;
                    int old=rank;Admit(cell.Id);if(rank!=old)fallback++;
                }
            if(rank!=maximum)throw new InvalidOperationException("Insufficient distinct productive land for scale fixture.");
        }
        nonlocalPlacements=fallback;
        return entries.ToArray();
    }
}
