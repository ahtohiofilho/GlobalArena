using System.Diagnostics;
using System.Numerics;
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

        // Stress the commercial allocator with permissive monetary freight.
        // This is an explicit test-local reference, never a gameplay default.
        ulong freightDivisor=10UL;
        if(Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_FREIGHT_DIVISOR") is { } freight&&
           (!ulong.TryParse(freight,out freightDivisor)||freightDivisor is not (1UL or 10UL)))
            throw new ArgumentException("Select freight divisor 1 or 10 for the lab.");
        // Keep the existing physical and construction laws; use the same
        // G12 partition and an explicit larger diagnostic roster.
        var candidate=SuefExperimentalStartup.MilitaryCandidate(Seed,physical,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var roster=new CivilizationRuntimeState(Enumerable.Range(1,Owners).Select(i=>new CivilizationId((ulong)i)).ToArray());
        var options=candidate.World with {Regional=new GoldbergParameters(12,0)};
        var natural=candidate.Rules.Logistics;
        var operating=natural.Operating;
        var rules=candidate.Rules with {Logistics=natural with
        {
            Operating=operating with
            {
                LandBaseMicro=operating.LandBaseMicro/freightDivisor,
                ReliefMicro=operating.ReliefMicro/freightDivisor,
                ClimateMicro=operating.ClimateMicro/freightDivisor,
                DrainageMicro=operating.DrainageMicro/freightDivisor,
                TransferMicro=operating.TransferMicro/freightDivisor,
                WetSoilMicro=operating.WetSoilMicro/freightDivisor
            },
            SeaRate=natural.SeaRate/freightDivisor
        },Settlement=new FoundationAuthoritativeEconomicSettlementPolicy(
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
            MaximumWorkersPerOwner,out int nonlocalPlacements);
        Console.WriteLine($"GA_PROVINCE_BASE_SETUP freight_divisor={freightDivisor} seed={Seed} physical={physical} regions={donor.Boards.Count} fine_nodes={world.Topology.Cells.Count} owners={Owners} prepare_ms={prepareMs} fixture_ms={clock.ElapsedMilliseconds-prepareMs} nonlocal_placements={nonlocalPlacements} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture} processors={Environment.ProcessorCount}");
        Assert.Equal(1442,donor.Boards.Count);
        foreach(int perOwner in new[]{1,5,15})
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
            const int count=4;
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
                ulong international=arm.Sales.Where(s=>s.Seller!=s.Buyer)
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
                var known=next.State.SuefExploration!.Observations.SelectMany(o=>o.KnownTiles).Distinct().Count();
                Console.WriteLine($"GA_PROVINCE_BASE_TURN freight_divisor={freightDivisor} physical={physical} workers={workers.Length} occupied_regions={workers.Select(w=>w.CellId).Distinct().Count()} known_tiles={known} turn={turn} elapsed_us={us} thread_alloc_bytes={allocated} managed_heap_bytes={GC.GetTotalMemory(false)} gc0={GC.CollectionCount(0)-g0} gc1={GC.CollectionCount(1)-g1} gc2={GC.CollectionCount(2)-g2} lots={market.SupplyLots.Count} demand_rows={market.DemandByCivilization.Count} sales={arm.Sales.Count} produced={next.Close.Physical.Calendar.TotalProductionMicro} sold={arm.SoldGoodsMicro} remote={arm.RemoteGoodsMicro} cross_region={cross} international={international} freight_scaled={arm.FreightScaled} treasury_credit_scaled={arm.TreasuryCreditScaled}");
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
            Console.WriteLine($"GA_PROVINCE_BASE_SUMMARY freight_divisor={freightDivisor} physical={physical} workers={workers.Length} consecutive_samples={elapsed.Count} min_us={elapsed[0]} median_us={elapsed[elapsed.Count/2]} max_us={elapsed[^1]}");
            if(perOwner==MaximumWorkersPerOwner)
            {
                CompareContactOpening(consumers,provider,rules,policy,roster,entries,physical,freightDivisor);
                CompareCommissionedCorridor(prior!,provider,rules,regions,physical);
            }
            Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
            Assert.Empty(source.AcceptedSteps);
        }
    }

    // A separate opening with ten adjacent pairs of distinct owners. Keep
    // genuine terrain/yields and one-ring knowledge; do not prescribe sales.
    // Dispersed founder placement alone can produce no foreign destinations
    // regardless of the monetary freight rate.
    private static void CompareContactOpening(SuefPreparedFaultConsumers consumers,
        SuefRecomposedCalendarProvider provider,SuefNewGameRules rules,SuefEconomicCyclePolicy policy,
        CivilizationRuntimeState roster,Entry[] entries,int physical,ulong freightDivisor)
    {
        var chosen=new List<PhysicalWorkerRuntimeRecord>();
        foreach(var group in entries.GroupBy(e=>e.Worker.Owner).OrderBy(g=>g.Key.Value))
        {
            var root=group.Single(e=>e.Rank==0).Worker;
            var id=root.TacticalTileId!.Value.FineStrategicCellId;
            var adjacent=consumers.World.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds.ToHashSet();
            var peer=group.Where(e=>e.Rank>0&&adjacent.Contains(e.Worker.TacticalTileId!.Value.FineStrategicCellId))
                .OrderByDescending(e=>e.Worker.Commodity!=root.Commodity).ThenBy(e=>e.Rank)
                .Select(e=>e.Worker).FirstOrDefault();
            if(peer is null)continue;
            chosen.Add(root);chosen.Add(peer);
            if(chosen.Count==Owners)break;
        }
        Assert.Equal(Owners,chosen.Count);
        var owners=roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var workers=chosen.Select((w,i)=>new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId((ulong)i+1UL),
            owners[i],w.CellId,w.Commodity,w.OutputMicroPerTurn,w.Activity,w.DemandMultiplierMicro,w.TacticalTileId,w.Occupation)).ToArray();
        var census=new PhysicalWorkerRuntimeState(workers,true,true);
        var source=SuefNewGame.ComposeFaultExploration(consumers,new SuefRecomposedFounderPlacement(consumers,census),
            roster,rules.Nutrition);
        for(int i=0;i<workers.Length;i+=2)
        {
            var a=workers[i];var b=workers[i+1];
            Assert.Contains(b.TacticalTileId!.Value,source.Knowledge(a.Owner).KnownTiles);
            Assert.Contains(a.TacticalTileId!.Value,source.Knowledge(b.Owner).KnownTiles);
        }
        var none=Array.Empty<SuefFounderStep>();
        SuefRecomposedFirstPublication? prior=null;
        for(int turn=1;turn<=2;turn++)
        {
            long start=Stopwatch.GetTimestamp();
            var next=prior is null
                ?SuefRecomposedFirstPublication.Publish(source,none,rules.Time,provider,rules.Settlement,policy)
                :prior.Advance(none);
            long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            Verify(next,Owners,(ulong)turn);
            var arm=next.Close.Economic.Result.Market;
            var international=arm.Sales.Where(s=>s.Seller!=s.Buyer).ToArray();
            ulong foreignGoods=international.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            Console.WriteLine($"GA_PROVINCE_CONTACT_TURN freight_divisor={freightDivisor} physical={physical} workers={Owners} pairs={Owners/2} turn={turn} elapsed_us={us} international_sales={international.Length} international_goods={foreignGoods} sold={arm.SoldGoodsMicro} remote={arm.RemoteGoodsMicro}");
            prior=next;
        }
    }

    private sealed record RoadStep(PhysicalTacticalTileId From,PhysicalTacticalTileId To,
        PhysicalTacticalEdgeId Edge,PhysicalWorkerId Builder);

    // Start both arms from exactly the same measured stationary 300-worker
    // checkpoint. Construct real assets with earned cash and worker time.
    // This is a first terrestrial corridor, not a mature global network.
    private static void CompareCommissionedCorridor(SuefRecomposedFirstPublication opening,
        SuefRecomposedCalendarProvider provider,SuefNewGameRules rules,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,int physical)
    {
        const int length=3;
        var authority=opening.Fork();
        var loads=opening.Close.Economic.Result.NextAquaticHistory.Quotes
            .Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing)
            .ToDictionary(q=>q.Profile.Resource.Primary,q=>q.ObservedCargoMicro);
        var people=opening.State.Workers.Workers;
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        RoadStep[]? best=null;
        CivilizationId chosenOwner=default;
        ulong funding=0UL;
        BigInteger bestLoad=-1;
        int bestCross=-1;
        foreach(var group in people.GroupBy(w=>w.Owner).OrderBy(g=>g.Key.Value))
        {
            var owner=group.Key;
            // Treasury balance is signed. Maintenance may leave an owner
            // insolvent; exclude it before any unsigned funding conversion.
            var cash=opening.State.Treasury.Get(owner).CashScaled;
            if(cash.Sign<=0)continue;
            ulong amount=checked((ulong)BigInteger.Min(rate/2UL,cash/
                (GlobalArenaMoneyScale.ExactScaledPerMoneyMicro*length)));
            if(amount==0UL)continue;
            var byTile=group.ToDictionary(w=>w.TacticalTileId!.Value);
            var links=new List<RoadStep>();
            foreach(var c in authority.KnownLand(owner).Crossings.OrderBy(c=>c.Edge.FineStrategicEdgeId.Value))
            {
                if(!byTile.TryGetValue(c.A,out var a)||!byTile.TryGetValue(c.B,out var b)||
                    !provider.Logistics.HasFinanceableEdge(c.Edge))continue;
                if(!authority.IsKnownConstructionSite(owner,c.Edge,a.TacticalTileId,null)||
                    !authority.IsKnownConstructionSite(owner,c.Edge,b.TacticalTileId,null))continue;
                links.Add(new(c.A,c.B,c.Edge,a.Id));links.Add(new(c.B,c.A,c.Edge,b.Id));
            }
            var adjacent=links.ToLookup(l=>l.From);
            var path=new List<RoadStep>(length);
            foreach(var root in byTile.Keys.OrderBy(t=>t.FineStrategicCellId.Value))
            {
                var seen=new HashSet<PhysicalTacticalTileId>{root};
                Visit(root,seen);
            }
            void Visit(PhysicalTacticalTileId node,HashSet<PhysicalTacticalTileId> seen)
            {
                if(path.Count==length)
                {
                    var load=path.Aggregate(BigInteger.Zero,(sum,l)=>sum+loads.GetValueOrDefault(l.Edge.FineStrategicEdgeId.Value));
                    int cross=path.Count(l=>regions[l.From.FineStrategicCellId]!=regions[l.To.FineStrategicCellId]);
                    if(load>bestLoad||(load==bestLoad&&cross>bestCross))
                    {
                        best=path.ToArray();chosenOwner=owner;funding=amount;bestLoad=load;bestCross=cross;
                    }
                    return;
                }
                foreach(var link in adjacent[node])
                {
                    if(!seen.Add(link.To))continue;
                    path.Add(link);Visit(link.To,seen);path.RemoveAt(path.Count-1);seen.Remove(link.To);
                }
            }
        }
        if(best is null)throw new InvalidOperationException("No financeable occupied three-edge corridor in the controlled census.");
        var corridor=best;
        var edges=corridor.Select(l=>l.Edge).ToHashSet();
        var initial=opening.Hash;
        var none=Array.Empty<SuefFounderStep>();
        var orders=corridor.Select(l=>new SuefEdgeFundingOrder(chosenOwner,l.Edge,funding)).ToArray();
        var pending=opening.Advance(none,edgeFunding:orders);
        Assert.Equal(length,pending.State.Constructions.Projects.Count);
        Assert.All(pending.State.Constructions.Projects,p=>Assert.False(p.IsActivated));
        var assignments=corridor.Select(l=>new FoundationConstructionWorkerAssignment(l.Builder,
            pending.State.Constructions.Projects.Single(p=>p.Edge==l.Edge).Id)).ToArray();
        var built=pending.Advance(none,edgeConstruction:assignments);
        Assert.Equal(length,built.State.Constructions.Projects.Count(p=>p.IsActivated));
        Assert.Equal(built.Hash,pending.Advance(none,edgeConstruction:assignments).Hash);
        Assert.Equal(opening.State.Treasury.Get(chosenOwner).TotalInfrastructureInvestmentScaled+
            GlobalArenaMoneyScale.FromMoneyMicro(checked((ulong)length*funding)),
            built.State.Treasury.Get(chosenOwner).TotalInfrastructureInvestmentScaled);
        var bare=opening.Advance(none).Advance(none);
        Assert.Equal(bare.State.Revision,built.State.Revision);
        Assert.Equal(initial,opening.Hash);
        Console.WriteLine($"GA_PROVINCE_CORRIDOR_SETUP physical={physical} workers={people.Count} owner={chosenOwner.Value} edges={string.Join(",",corridor.Select(l=>l.Edge.FineStrategicEdgeId.Value))} cross_region_edges={bestCross} prior_edge_cargo_sum={bestLoad} funded_per_edge={funding} active={length}");
        var edgeIds=edges.Select(e=>e.FineStrategicEdgeId.Value).ToHashSet();
        var bareSamples=new List<long>();var builtSamples=new List<long>();
        for(int i=0;i<3;i++)
        {
            if(i%2==0){bare=Measure(bare,"bare",bareSamples);built=Measure(built,"built",builtSamples);}
            else{built=Measure(built,"built",builtSamples);bare=Measure(bare,"bare",bareSamples);}
            Assert.Equal(bare.State.Revision,built.State.Revision);
        }
        bareSamples.Sort();builtSamples.Sort();
        Console.WriteLine($"GA_PROVINCE_CORRIDOR_SUMMARY physical={physical} samples=3 bare_median_us={bareSamples[1]} built_median_us={builtSamples[1]}");

        SuefRecomposedFirstPublication Measure(SuefRecomposedFirstPublication prior,string arm,List<long> samples)
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var next=prior.Advance(none);
            long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            samples.Add(us);
            Verify(next,Owners*MaximumWorkersPerOwner,prior.State.Revision+1UL);
            var result=next.Close.Economic.Result.Market;
            var physicalQuotes=next.Close.Economic.Result.NextAquaticHistory.Quotes
                .Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&edgeIds.Contains(q.Profile.Resource.Primary)).ToArray();
            if(arm=="built")
            {
                Assert.Equal(length,next.State.Constructions.Projects.Count(p=>p.IsActivated));
                Assert.Contains(physicalQuotes,q=>q.Profile.ActivatedCapitalMoneyMicro>0UL);
            }
            else Assert.Empty(next.State.Constructions.Projects);
            // Count goods once per sale for corridor use, not once per edge.
            ulong via=0UL,cross=0UL,parallel=0UL,international=0UL;
            foreach(var sale in result.Sales)
            {
                bool uses=sale.Route.Links.Any(l=>l.GroundEdge is { } e&&edgeIds.Contains(e.Value));
                bool across=regions[sale.Source.FineStrategicCellId]!=regions[sale.Destination.FineStrategicCellId];
                if(uses)via=checked(via+sale.GoodsMicro);
                if(sale.Seller!=sale.Buyer)international=checked(international+sale.GoodsMicro);
                if(across)
                {
                    cross=checked(cross+sale.GoodsMicro);
                    if(!uses)parallel=checked(parallel+sale.GoodsMicro);
                }
            }
            Console.WriteLine($"GA_PROVINCE_CORRIDOR_TURN physical={physical} arm={arm} revision={next.State.Revision} elapsed_us={us} thread_alloc_bytes={allocated} sales={result.Sales.Count} remote={result.RemoteGoodsMicro} cross_region={cross} international={international} corridor_goods={via} other_cross_region_goods={parallel} loaded_corridor_edges={physicalQuotes.Count(q=>q.ObservedCargoMicro>0UL)} corridor_cargo_sum={physicalQuotes.Aggregate(BigInteger.Zero,(sum,q)=>sum+q.ObservedCargoMicro)} freight_scaled={result.FreightScaled}");
            return next;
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
