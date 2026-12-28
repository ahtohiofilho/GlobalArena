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

    private sealed record DiagnosticBuyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    [Fact]
    public void ProvincialPlanningRespectsIndividualCargoQuantaAndResidualCaps()
    {
        var partition=new Dictionary<StrategicCellId,StrategicCellId>{{new(1UL),new(1UL)},
            {new(2UL),new(1UL)},{new(3UL),new(2UL)}};
        var diagnostic=new FoundationProvinceAllocationDiagnostic(partition,false);
        var physical=new GoldbergParameters(48,0);
        DiagnosticBuyer Buyer(ulong tile,ulong cap)=>new(
            new(new PhysicalTacticalTileId(physical,new StrategicCellId(tile)),
                new CivilizationId(1UL),new CommodityId(1),1,1_000_000UL),
            2_000_000_000_000L,tile*1000UL,0UL,2UL,cap);
        var buyers=new[]{Buyer(1,3),Buyer(2,5),Buyer(3,100)};
        var keys=new FoundationProvinceAllocationDiagnostic.GroupKey[]{
            new(new(1UL),1UL,false),new(new(1UL),1UL,false),new(new(2UL),3UL,true)};
        var allocated=diagnostic.Distribute(buyers,keys,12UL);
        Assert.Equal(6UL,allocated.Aggregate(0UL,(sum,q)=>checked(sum+q)));
        Assert.True(allocated[0]<=1UL);Assert.True(allocated[1]<=2UL);
        Assert.True(allocated[2]>=3UL);
        Assert.Equal(1L,diagnostic.GroupedLots);
        Assert.Equal(2L,diagnostic.FirstPassBuyers);
    }

    [Fact]
    public void FineFirstCivilianBaselineUsesTwentyOwnersAndReportsActualCloses()
    {
        bool scale=Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_SCALE")=="1";
        int physical=48;
        if(scale&&Environment.GetEnvironmentVariable("GA_SUEF_PROVINCE_PHYSICAL") is { } resolution&&
           (!int.TryParse(resolution,out physical)||physical is not (48 or 96)))
            throw new ArgumentException("Select physical 48 or 96 for the explicit scale lab.");

        RunBaseline(physical,false);
    }

    [Fact]
    public void G96MatchedProvincialCloseRetainsPhysicalSettlement()
        =>RunBaseline(96,true);

    [Fact]
    public void G96ExpandedSixHundredWorkerMarketRetainsLoadedHistory()
        =>RunBaseline(96,true,true);

    private static void RunBaseline(int physical,bool homologationOnly,bool loadedScale=false)
    {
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
        int maximum=loadedScale?30:MaximumWorkersPerOwner;
        var entries=BuildCensus(world,provider.Primary,regions,founders.Workers,
            maximum,out int nonlocalPlacements);
        Console.WriteLine($"GA_PROVINCE_BASE_SETUP freight_divisor={freightDivisor} seed={Seed} physical={physical} regions={donor.Boards.Count} fine_nodes={world.Topology.Cells.Count} owners={Owners} prepare_ms={prepareMs} fixture_ms={clock.ElapsedMilliseconds-prepareMs} nonlocal_placements={nonlocalPlacements} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture} processors={Environment.ProcessorCount}");
        Assert.Equal(1442,donor.Boards.Count);
        foreach(int perOwner in homologationOnly?new[]{maximum}:new[]{1,5,15})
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
            if(perOwner==maximum)
            {
                if(loadedScale)
                    SuefProvinceLoadedScaleAudit.Read(prior!,consumers,provider,rules,regions,physical);
                else
                {
                    if(!homologationOnly)
                        CompareContactOpening(consumers,provider,rules,policy,roster,entries,physical,freightDivisor);
                    CompareCommissionedCorridor(prior!,provider,rules,regions,physical,homologationOnly);
                }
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
        PhysicalTacticalEdgeId Edge);

    // Paired frozen market experiment: installed stock is explicit detached
    // evidence, not an asset the early census can afford or has constructed.
    // Use actual known topology, actual previous work and actual market inputs.
    private static void CompareCommissionedCorridor(SuefRecomposedFirstPublication opening,
        SuefRecomposedCalendarProvider provider,SuefNewGameRules rules,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,int physical,bool homologationOnly)
    {
        const int length=3;
        var authority=opening.Fork();
        var loads=opening.Close.Economic.Result.NextAquaticHistory.Quotes
            .Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing)
            .ToDictionary(q=>q.Profile.Resource.Primary,q=>q.ObservedCargoMicro);
        var owners=opening.State.Civilizations.Civilizations.OrderBy(o=>o.Value).ToArray();
        RoadStep[]? best=null;
        CivilizationId chosenOwner=default;
        BigInteger bestLoad=-1;
        int bestCross=-1;
        foreach(var owner in owners)
        {
            var known=authority.KnownLand(owner);
            var links=new List<RoadStep>();
            foreach(var c in known.Crossings.OrderBy(c=>c.Edge.FineStrategicEdgeId.Value))
            {
                if(!provider.Logistics.HasFinanceableEdge(c.Edge))continue;
                links.Add(new(c.A,c.B,c.Edge));links.Add(new(c.B,c.A,c.Edge));
            }
            var adjacent=links.ToLookup(l=>l.From);
            var path=new List<RoadStep>(length);
            foreach(var root in known.Land.OrderBy(t=>t.FineStrategicCellId.Value))
                Visit(root,new HashSet<PhysicalTacticalTileId>{root});
            void Visit(PhysicalTacticalTileId node,HashSet<PhysicalTacticalTileId> seen)
            {
                if(path.Count==length)
                {
                    var load=path.Aggregate(BigInteger.Zero,(sum,l)=>sum+loads.GetValueOrDefault(l.Edge.FineStrategicEdgeId.Value));
                    int cross=path.Count(l=>regions[l.From.FineStrategicCellId]!=regions[l.To.FineStrategicCellId]);
                    if(load>bestLoad||(load==bestLoad&&cross>bestCross))
                    {
                        best=path.ToArray();chosenOwner=owner;bestLoad=load;bestCross=cross;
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
        if(best is null)throw new InvalidOperationException("No known three-edge corridor in the controlled census.");
        var corridor=best;
        var edgeIds=corridor.Select(l=>l.Edge.FineStrategicEdgeId.Value).ToHashSet();
        var initial=opening.Hash;
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var market=opening.Close.Physical.Market;
        var expected=opening.Close.Physical.Calendar.TotalProductionMicro;
        var taxes=owners.ToDictionary(o=>o,_=>100U);
        // One whole work-turn of hypothetical surviving money per edge,
        // independent of early cash. No construction or treasury injection.
        ulong capital=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        var installed=corridor.ToDictionary(l=>l.Edge,_=>(Owner:chosenOwner,Money:capital));
        var emptyCapital=new Dictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>();
        var banks=new Dictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Money)>();
        var rates=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>();
        var bare=Capture(emptyCapital);
        var built=Capture(installed);
        Assert.Equal(bare.Sellers.Keys.OrderBy(o=>o.Value),built.Sellers.Keys.OrderBy(o=>o.Value));
        var naturalProfiles=bare.Owner.ReadProfiles().ToDictionary(p=>p.Resource);
        var installedProfiles=built.Owner.ReadProfiles().ToDictionary(p=>p.Resource);
        Assert.True(naturalProfiles.Keys.ToHashSet().SetEquals(installedProfiles.Keys));
        foreach(var (key,naturalProfile) in naturalProfiles)
        {
            var installedProfile=installedProfiles[key];
            if(key.Kind==FoundationLogisticsResourceKind.GroundCrossing&&edgeIds.Contains(key.Primary))
            {
                Assert.Equal(0UL,naturalProfile.ActivatedCapitalMoneyMicro);
                Assert.Equal(capital,installedProfile.ActivatedCapitalMoneyMicro);
                Assert.True(installedProfile.ForwardFreeHalfMicro<=naturalProfile.ForwardFreeHalfMicro);
                Assert.Equal(naturalProfile.NaturalReferenceCargoMicro,installedProfile.NaturalReferenceCargoMicro);
                Assert.Equal(naturalProfile.ReferenceConstructionMoneyMicro,installedProfile.ReferenceConstructionMoneyMicro);
            }
            else Assert.Equal(naturalProfile,installedProfile);
        }
        Console.WriteLine($"GA_PROVINCE_CORRIDOR_SETUP physical={physical} workers={opening.State.Workers.Workers.Count} owner={chosenOwner.Value} edges={string.Join(",",edgeIds.OrderBy(e=>e))} cross_region_edges={bestCross} prior_edge_cargo_sum={bestLoad} hypothetical_capital_per_edge={capital} detached=true");
        var bareSamples=new List<long>();var builtSamples=new List<long>();
        SuefEconomicCloseResult? bareFirst=null,builtFirst=null;
        if(!homologationOnly)
        {
        for(int i=0;i<3;i++)
        {
            if(i%2==0){Measure(bare,"bare",bareSamples,ref bareFirst);Measure(built,"built",builtSamples,ref builtFirst);}
            else{Measure(built,"built",builtSamples,ref builtFirst);Measure(bare,"bare",bareSamples,ref bareFirst);}
        }
        // Weight sparse routing omissions by actual accepted commerce,
        // outside the timed close and without altering the market.
        SuefProvinceFlowAudit.Read(bare,market,bareFirst!.Market,policy.Cargo,regions,edgeIds,physical,"natural");
        SuefProvinceFlowAudit.Read(built,market,builtFirst!.Market,policy.Cargo,regions,edgeIds,physical,"installed");
        CompareGrouped(bare,bareFirst!,"natural");
        CompareGrouped(built,builtFirst!,"installed");
        }
        SuefProvinceMatchedCloseAudit.Read(bare,market,policy.Cargo,taxes,owners,expected,
            policy.CongestionRelaxation,policy.LearningRelaxation,regions,edgeIds,physical,"natural");
        SuefProvinceMatchedCloseAudit.Read(built,market,policy.Cargo,taxes,owners,expected,
            policy.CongestionRelaxation,policy.LearningRelaxation,regions,edgeIds,physical,"installed");

        void CompareGrouped(SuefAquaticResourceScope.Shared.ExactOpening frozen,SuefEconomicCloseResult reference,string stock)
        {
            foreach(var mode in new[]{"grouped","local_exception","pooled_price","joint_source"})
            {
                bool preserveLocal=mode=="local_exception",joint=mode=="joint_source",poolPrice=mode=="pooled_price"||joint;
                SuefEconomicCloseResult? first=null;
                for(int sample=0;sample<3;sample++)
                {
                    long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                    var diagnostic=new FoundationProvinceAllocationDiagnostic(regions,preserveLocal,poolPrice,joint);
                    var result=SuefEconomicClose.EvaluateExact(frozen,market,policy.Cargo,taxes,owners,expected,
                        policy.CongestionRelaxation,policy.LearningRelaxation,diagnostic);
                    long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                    var arm=result.Market;
                    Assert.Equal(expected,arm.SoldGoodsMicro);
                    Assert.Equal(reference.Market.SoldGoodsMicro,arm.SoldGoodsMicro);
                    Assert.Equal(arm.GrossScaled,arm.FreightScaled+arm.TreasuryCreditScaled);
                    Assert.All(arm.Sales,s=>Assert.True(s.NetScaled.Sign>=0));
                    if(poolPrice)
                    {
                        var pools=diagnostic.PricePools!;
                        Assert.Equal((long)market.SupplyLots.Count,pools.Lots);
                        Assert.True(pools.PoolBuyers<=pools.FineBuyers);
                        if(joint)
                        {
                            Assert.True(pools.JointBatches>0);
                            Assert.True(pools.JointLots>pools.JointBatches);
                            Assert.Equal(pools.JointBatches,pools.JointPoolSolves);
                            Console.WriteLine($"GA_PROVINCE_JOINT physical={physical} stock={stock} sample={sample+1} lots={pools.Lots} joint_batches={pools.JointBatches} joint_lots={pools.JointLots} fallback_batches={pools.JointFallbackBatches} effective_pool_solves={pools.Lots-pools.JointLots+pools.JointPoolSolves} pool_buyers={pools.PoolBuyers} local_split_calls={pools.PhysicalDistributionCalls}");
                        }
                        Assert.True(pools.PoolCount<market.MarketDemand.Count);
                        var demands=market.MarketDemand.GroupBy(d=>(pools.Component(d.Tile),d.Commodity))
                            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
                        var deliveries=arm.Sales.GroupBy(s=>(pools.Component(s.Destination),s.Commodity)).ToArray();
                        Assert.Equal(pools.ServedPools,deliveries.Length);
                        foreach(var g in deliveries)
                        {
                            ulong q=g.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
                            ulong p=checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                                new BigInteger(demands[g.Key])*1_000_000UL*1_000_000UL/q));
                            Assert.All(g,s=>Assert.Equal(p,s.PriceMicro));
                        }
                        foreach(var g in market.MarketDemand.Select(d=>d.Tile).Distinct().GroupBy(pools.Component))
                        {
                            Assert.Single(g.Select(t=>regions[t.FineStrategicCellId]).Distinct());
                            foreach(var seller in frozen.Sellers.Values)
                            {
                                var visible=seller.Graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
                                    .Select(n=>n.Ordinal).ToHashSet();
                                int seen=g.Count(t=>visible.Contains(t.FineStrategicCellId.Value));
                                Assert.True(seen==0||seen==g.Count());
                            }
                        }
                        if(sample==0&&!joint)
                            SuefProvinceConsolidationAudit.Read(frozen,market,pools,arm,policy.Cargo,regions,physical,stock);
                        Console.WriteLine($"GA_PROVINCE_PRICE_POOL physical={physical} stock={stock} sample={sample+1} physical_markets={market.MarketDemand.Count} price_pools={pools.PoolCount} served_pools={pools.ServedPools} fine_buyers={pools.FineBuyers} pool_buyers={pools.PoolBuyers} physical_distribution_buyers={pools.PhysicalDistributionBuyers} physical_distribution_calls={pools.PhysicalDistributionCalls} restricted_source_groups={pools.RestrictedSourceGroups}");
                    }
                    else
                    {
                        Assert.Equal((long)market.SupplyLots.Count,diagnostic.Lots);
                        Assert.True(diagnostic.FirstPassBuyers<=diagnostic.FineBuyers);
                        Assert.True(diagnostic.GroupedLots>0);
                    }
                    if(first is not null)
                    {
                        Assert.Equal(first.Market.Sales.Select(s=>(s.Seller,s.Buyer,s.Source,s.Destination,s.Commodity,s.Occupation,s.GoodsMicro,s.PriceMicro,s.NetScaled,s.FreightScaled)).ToArray(),
                            arm.Sales.Select(s=>(s.Seller,s.Buyer,s.Source,s.Destination,s.Commodity,s.Occupation,s.GoodsMicro,s.PriceMicro,s.NetScaled,s.FreightScaled)).ToArray());
                        Assert.Equal(first.NextAquaticHistory.Quotes.ToArray(),result.NextAquaticHistory.Quotes.ToArray());
                    }
                    else first=result;
                    var before=reference.Market.MarketTotals.ToDictionary(t=>(t.Tile,t.Buyer,t.Commodity));
                    BigInteger deliveryDelta=0;
                    foreach(var total in arm.MarketTotals)
                        deliveryDelta+=BigInteger.Abs(new BigInteger(total.AllocatedGoodsMicro)-
                            before[(total.Tile,total.Buyer,total.Commodity)].AllocatedGoodsMicro);
                    ulong cross=0UL,shortCross=0UL,shortParallel=0UL,international=0UL;
                    foreach(var sale in arm.Sales)
                    {
                        if(sale.Seller!=sale.Buyer)international=checked(international+sale.GoodsMicro);
                        if(regions[sale.Source.FineStrategicCellId]==regions[sale.Destination.FineStrategicCellId])continue;
                        cross=checked(cross+sale.GoodsMicro);
                        if(sale.Route.Links.Count<=3&&sale.Route.Links.All(l=>l.Kind==FoundationMixedFreightLinkKind.Ground))
                        {
                            shortCross=checked(shortCross+sale.GoodsMicro);
                            if(!sale.Route.Links.Any(l=>l.GroundEdge is { } e&&edgeIds.Contains(e.Value)))
                                shortParallel=checked(shortParallel+sale.GoodsMicro);
                        }
                    }
                    Console.WriteLine($"GA_PROVINCE_GROUPED_CLOSE physical={physical} stock={stock} mode={mode} preserve_short_cross={preserveLocal} sample={sample+1} elapsed_us={us} thread_alloc_bytes={alloc} lots={diagnostic.PricePools?.Lots??diagnostic.Lots} grouped_lots={diagnostic.GroupedLots} fine_buyers={diagnostic.PricePools?.FineBuyers??diagnostic.FineBuyers} first_pass_buyers={diagnostic.PricePools?.PoolBuyers??diagnostic.FirstPassBuyers} second_pass_buyers={diagnostic.PricePools?.PhysicalDistributionBuyers??diagnostic.SecondPassBuyers} second_pass_calls={diagnostic.PricePools?.PhysicalDistributionCalls??diagnostic.SecondPassCalls} sold={arm.SoldGoodsMicro} sales={arm.Sales.Count} remote={arm.RemoteGoodsMicro} cross_region={cross} short_cross={shortCross} short_parallel={shortParallel} international={international} delivery_l1_micro={deliveryDelta} gross_scaled={arm.GrossScaled} freight_scaled={arm.FreightScaled} net_scaled={arm.NetScaled} reference_gross_scaled={reference.Market.GrossScaled} reference_freight_scaled={reference.Market.FreightScaled} reference_net_scaled={reference.Market.NetScaled}");
                }
            }
        }

        bareSamples.Sort();builtSamples.Sort();
        Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(opening.State));
        Assert.Empty(opening.State.Constructions.Projects);
        if(!homologationOnly)
            Console.WriteLine($"GA_PROVINCE_CORRIDOR_SUMMARY physical={physical} samples=3 bare_median_us={bareSamples[1]} built_median_us={builtSamples[1]} detached=true");

        SuefAquaticResourceScope.Shared.ExactOpening Capture(
            IReadOnlyDictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)> active)
        {
            var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
            var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
            foreach(var owner in owners)
            {
                var local=provider.Logistics.CaptureKnownRights(authority.Knowledge(owner),owner,
                    checked(opening.State.Revision+1UL),opening.Close.Economic.Ordinal,
                    opening.Close.ClosedWork,active,banks,rates,rates);
                land.Add(owner,local.Land);scopes.Add(owner,local.Scope);
            }
            // Match SuefRecomposedEconomicClose: CaptureKnownRights yields
            // ordinary scopes, while the selected exact cycle uses shoreline
            // resources. Transform both arms before checking their policy.
            var captured=new SuefAquaticResourceScope.Shared(scopes,land,policy.Sensitivity.GroundMicro);
            var shared=policy.ExperimentalShorelineMarket?captured.ForShorelineShadow():captured;
            shared.RequireCyclePolicy(policy);
            var corridorProfiles=shared.ReadProfiles().Where(p=>
                p.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&
                edgeIds.Contains(p.Resource.Primary)).ToArray();
            Assert.Equal(length,corridorProfiles.Length);
            foreach(var profile in corridorProfiles)
            {
                var edge=corridor.Single(l=>l.Edge.FineStrategicEdgeId.Value==profile.Resource.Primary).Edge;
                Assert.Equal(active.TryGetValue(edge,out var stock)?stock.Money:0UL,profile.ActivatedCapitalMoneyMicro);
            }
            // Both arms start with the same empty congestion/learning memory.
            return shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,null,policy.PenaltyMicro);
        }

        void Measure(SuefAquaticResourceScope.Shared.ExactOpening frozen,string arm,List<long> samples,
            ref SuefEconomicCloseResult? first)
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var result=SuefEconomicClose.EvaluateExact(frozen,market,policy.Cargo,taxes,owners,expected,
                policy.CongestionRelaxation,policy.LearningRelaxation);
            long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            samples.Add(us);
            Assert.Equal(expected,result.Market.SoldGoodsMicro);
            if(first is not null)
            {
                Assert.Equal(first.Market.NetScaled,result.Market.NetScaled);
                Assert.Equal(first.Market.FreightScaled,result.Market.FreightScaled);
                Assert.Equal(first.Market.Sales.Select(s=>(s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,s.Commodity,s.GoodsMicro)).ToArray(),
                    result.Market.Sales.Select(s=>(s.Ordinal,s.Seller,s.Buyer,s.Source,s.Destination,s.Commodity,s.GoodsMicro)).ToArray());
            }
            else first=result;
            var physicalQuotes=result.NextAquaticHistory.Quotes
                .Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&edgeIds.Contains(q.Profile.Resource.Primary)).ToArray();
            Assert.Equal(length,physicalQuotes.Length);
            Assert.All(physicalQuotes,q=>Assert.Equal(arm=="built"?capital:0UL,q.Profile.ActivatedCapitalMoneyMicro));
            ulong via=0UL,cross=0UL,parallel=0UL,international=0UL;
            foreach(var sale in result.Market.Sales)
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
            Console.WriteLine($"GA_PROVINCE_CORRIDOR_TURN physical={physical} arm={arm} elapsed_us={us} thread_alloc_bytes={allocated} sales={result.Market.Sales.Count} remote={result.Market.RemoteGoodsMicro} cross_region={cross} international={international} corridor_goods={via} other_cross_region_goods={parallel} loaded_corridor_edges={physicalQuotes.Count(q=>q.ObservedCargoMicro>0UL)} corridor_cargo_sum={physicalQuotes.Aggregate(BigInteger.Zero,(sum,q)=>sum+q.ObservedCargoMicro)} freight_scaled={result.Market.FreightScaled} detached=true");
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

    // Reuse the existing detached productive census in the new matched
    // experiment without executing the older fine-first consolidation lab.
    internal static PhysicalWorkerRuntimeRecord[] BuildMatchedCensus(SuefPreparedFaultWorld world,
        SuefPrimaryProduction primary,IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> founders,int maximum,out int nonlocalPlacements)
        =>BuildCensus(world,primary,regions,founders,maximum,out nonlocalPlacements)
            .Select(e=>e.Worker).OrderBy(w=>w.Id.Value).ToArray();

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
