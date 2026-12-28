using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Matched cold-logistics, land-only opening, not a canonical game turn.
// Compare the new full detached pipeline to native exact clearing + accounting
// + audited resource and consumption extraction. No future-turn feedback.
public sealed class SuefProvinceMatchedG96Tests
{
    private const ulong Seed=104729UL;
    private const int Owners=20;
    private const ulong FreightDivisor=10UL;
    private sealed record Measurement(long Us,long Bytes);
    private sealed record FineResult(FoundationRiverShadowArm Market,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> Loads,SuefProvinceConsumptionHistory History);
    private sealed record CoarseResult(SuefProvinceSharedMarketPlan Plan,SuefProvinceEndpointPlan Endpoints,
        SuefProvinceGroundFlowAudit Flow,SuefProvinceFinancialClose? Close,string Status,
        int LocalSearches,int Domains,int GroundNodes,int CoarseNodes,int CoarseArcs);

    [Fact]
    public void G96MatchedGroundMarketIncludesPreparationClearingAndSettlement()
    {
        var candidate=SuefExperimentalStartup.MilitaryCandidate(Seed,96,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var roster=new CivilizationRuntimeState(Enumerable.Range(1,Owners).Select(i=>new CivilizationId((ulong)i)).ToArray());
        var owners=roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var taxes=owners.ToDictionary(o=>o,_=>100U);
        var natural=candidate.Rules.Logistics;var operating=natural.Operating;
        // Reuse the previous scale lab's permissive monetary freight to
        // generate trade, not a change to gameplay parameters.
        var rules=candidate.Rules with {Logistics=natural with
        {
            Operating=operating with
            {
                LandBaseMicro=operating.LandBaseMicro/FreightDivisor,
                ReliefMicro=operating.ReliefMicro/FreightDivisor,
                ClimateMicro=operating.ClimateMicro/FreightDivisor,
                DrainageMicro=operating.DrainageMicro/FreightDivisor,
                TransferMicro=operating.TransferMicro/FreightDivisor,
                WetSoilMicro=operating.WetSoilMicro/FreightDivisor
            },
            SeaRate=natural.SeaRate/FreightDivisor
        },Settlement=new FoundationAuthoritativeEconomicSettlementPolicy(candidate.Rules.Settlement.Demand,
            candidate.Rules.Cycle.Cargo,owners.Select(o=>new FoundationPhysicalEconomicTaxRate(o,taxes[o])).ToArray())};
        var policy=rules.Cycle;
        var clock=Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(candidate.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        Assert.Equal(1442,donor.Boards.Count);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,roster,true,rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Mixed,Seed));
        var all=SuefProvinceEconomicBaselineTests.BuildMatchedCensus(world,provider.Primary,regions,founders.Workers,
            50,out int nonlocalPlacements);
        var water=consumers.CreateAquaticAdmission().WaterFreight;
        Console.WriteLine($"GA_PROVINCE_ECON07E1_SETUP seed={Seed} physical=96 strategic=12 owners={Owners} workers={all.Length} nonlocal_placements={nonlocalPlacements} setup_ms={clock.ElapsedMilliseconds} freight_divisor={FreightDivisor} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture} processors={Environment.ProcessorCount} land_only=true");
        foreach(int perOwner in new[]{5,15,30,50})
        {
            var workers=all.GroupBy(w=>w.Owner).SelectMany(g=>g.OrderBy(w=>w.Id.Value).Take(perOwner))
                .OrderBy(w=>w.Id.Value).ToArray();
            int population=workers.Length;
            Assert.Equal(perOwner*Owners,population);
            Assert.Equal(population,workers.Select(w=>w.TacticalTileId!.Value).Distinct().Count());
            var source=SuefNewGame.ComposeFaultExploration(consumers,
                new SuefRecomposedFounderPlacement(consumers,new PhysicalWorkerRuntimeState(workers,true,true)),roster,rules.Nutrition);
            var hash=new CanonicalWorldStateHasher().Compute(source.Current);
            // The same actual physical calendar and admitted land graph
            // are shared inputs. Measure capture separately, no native
            // market publication is used to generate this opening.
            long start=Stopwatch.GetTimestamp(),bytes=GC.GetAllocatedBytesForCurrentThread();
            var calendar=SuefPhysicalCalendar.EvaluateRecomposed(source,Array.Empty<SuefFounderStep>(),
                rules.Time,rules.Settlement.Demand,provider);
            var logistics=calendar.CaptureRecomposedSettlementLogistics(provider.Logistics);
            var common=new Measurement((long)Stopwatch.GetElapsedTime(start).TotalMicroseconds,
                GC.GetAllocatedBytesForCurrentThread()-bytes);
            var market=calendar.Market;var cargo=policy.Cargo;
            Assert.Equal(calendar.Calendar.TotalProductionMicro,market.TotalActiveCapacityMicroPerTurn);
            StrategicCellId Partition(PhysicalTacticalTileId tile)=>regions[tile.FineStrategicCellId];
            // Both competitors have NO admitted water services. The exact
            // native market receives its own normal frozen ground search
            // opening, built from the same land links and rates.
            FineResult Fine()
            {
                var exact=logistics.Land.ToDictionary(p=>p.Key,p=>
                    new SuefAquaticResourceScope(water,Array.Empty<FoundationAquaticPortQuote>(),
                        Array.Empty<SuefAdmittedWaterLink>(),policy.Sensitivity,policy.RiverReferenceFlowRaw,
                        policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:p.Key)
                    .FreezeExactOpening(p.Value,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw));
                var arm=FoundationRiverShadowMarket.EvaluateSuefExact(market,cargo,taxes,exact);
                _=FoundationMixedTemporalFinancialBridge.Reconcile(market,arm,owners,calendar.Calendar.TotalProductionMicro);
                var loads=new Dictionary<PhysicalTacticalEdgeId,ulong>();
                foreach(var delivery in arm.RouteAudits.SelectMany(a=>a.Deliveries))
                foreach(var step in delivery.Steps)
                {
                    if(step.Kind!=FoundationMixedFreightLinkKind.Ground||step.InventoryEdge is not { } edge)
                        throw new InvalidOperationException("Non-ground route in matched ground lab.");
                    loads[edge]=checked(loads.GetValueOrDefault(edge)+delivery.CargoMicro);
                }
                var history=SuefProvinceConsumptionHistory.FromSettled(1UL,
                    arm.Sales.Select(s=>new SuefProvinceConsumedValue(s.Buyer,s.Destination,s.GrossScaled)));
                return new(arm,loads,history);
            }
            CoarseResult Coarse()=>RunCoarse(null);
            CoarseResult RunCoarse(FineResult? auditReference)
            {
                var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,
                    logistics.Land.Values.Select(SuefProvinceGroundAdmission.From));
                var shared=SuefProvinceSharedDemand.Prepare(local);
                var graph=SuefProvinceGroundCorridors.Prepare(local,
                    logistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From),sharedDemand:shared);
                var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,graph.TransitQuotes,
                    graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
                IReadOnlyList<SuefProvinceMarketQuote>? quotes=null;
                Action<IReadOnlyList<SuefProvinceMarketQuote>>? observe=auditReference is null?null:q=>quotes=q;
                var plan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,network,cargo,taxes,observe);
                if(auditReference is not null)
                    SuefProvinceViabilityAudit.Read(population,local,shared,graph,plan.Market,quotes!,auditReference.Market,cargo,taxes);
                var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan.Market,cargo);
                var flow=graph.AuditGroundFlows(plan,endpoints);
                SuefProvinceFinancialClose? close=null;string status="qualified";
                try{close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);}
                catch(InvalidOperationException e) when(e.Message.StartsWith("Provincial close blocked:",StringComparison.Ordinal))
                {
                    // Report the failed economic candidate, not a fast
                    // successful close. Unexpected errors still fail CI.
                    status=e.Message.Replace(' ','_');
                }
                return new(plan,endpoints,flow,close,status,graph.LocalSearches,local.Domains.Count,
                    local.Domains.Sum(d=>d.GroundNodes),network.Nodes,network.Legs.Count);
            }
            // Run coarse first once to establish it does not depend on a
            // native result. Warm both branches, then alternate order.
            var coarse=Coarse();var fine=Fine();
            var nativeTimes=new List<Measurement>();var provincialTimes=new List<Measurement>();
            T Measure<T>(Func<T> run,List<Measurement> samples)
            {
                long initialBytes=GC.GetAllocatedBytesForCurrentThread(),initialTime=Stopwatch.GetTimestamp();
                var value=run();
                samples.Add(new((long)Stopwatch.GetElapsedTime(initialTime).TotalMicroseconds,
                    GC.GetAllocatedBytesForCurrentThread()-initialBytes));
                return value;
            }
            for(int sample=0;sample<3;sample++)
            {
                if((sample+perOwner)%2==0){fine=Measure(Fine,nativeTimes);coarse=Measure(Coarse,provincialTimes);}
                else{coarse=Measure(Coarse,provincialTimes);fine=Measure(Fine,nativeTimes);}
                Assert.Equal(market.TotalActiveCapacityMicroPerTurn,fine.Market.SoldGoodsMicro);
                Assert.Equal(fine.Market.GrossScaled,fine.Market.FreightScaled+fine.Market.TreasuryCreditScaled);
                var plan=coarse.Plan.Market;
                ulong sold=plan.Receipts.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
                Assert.Equal(market.TotalActiveCapacityMicroPerTurn,plan.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.ProducedMicro)));
                Assert.Equal(sold,plan.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.SoldMicro)));
                Assert.Equal(sold,plan.Prices.Aggregate(0UL,(sum,p)=>checked(sum+p.ReceivedMicro)));
                Assert.Equal(sold,coarse.Endpoints.Receptions.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
                if(coarse.Close is { } close)
                {
                    Assert.Equal(market.TotalActiveCapacityMicroPerTurn,sold);
                    Assert.Equal(close.GrossScaled,close.FreightScaled+close.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
                }
                Console.WriteLine($"GA_PROVINCE_ECON07E1_SAMPLE workers={population} sample={sample+1} fine_us={nativeTimes[^1].Us} fine_alloc={nativeTimes[^1].Bytes} coarse_us={provincialTimes[^1].Us} coarse_alloc={provincialTimes[^1].Bytes} status={coarse.Status}");
            }
            // Diagnostic replay outside timing.
            long nativeSearches;
            using(var work=FoundationAdaptiveMoneyDiagnostics.Begin())
            {
                var replay=Fine();nativeSearches=work.Searches;
                Assert.Equal(fine.Market.MarketTotals.ToArray(),replay.Market.MarketTotals.ToArray());
            }
            var repeat=RunCoarse(fine);
            Assert.Equal(coarse.Plan.Market.Receipts.ToArray(),repeat.Plan.Market.Receipts.ToArray());
            Assert.Equal(coarse.Flow.Edges.ToArray(),repeat.Flow.Edges.ToArray());
            Assert.Equal(coarse.Flow.Receipts.ToArray(),repeat.Flow.Receipts.ToArray());
            Assert.Equal(coarse.Status,repeat.Status);
            var coarseDemand=coarse.Endpoints.Receptions.GroupBy(r=>(r.Member.Tile,r.Member.Buyer,r.Member.Pool.Commodity))
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
            BigInteger l1=fine.Market.MarketTotals.Aggregate(BigInteger.Zero,(sum,r)=>sum+
                BigInteger.Abs(new BigInteger(r.AllocatedGoodsMicro)-coarseDemand.GetValueOrDefault((r.Tile,r.Buyer,r.Commodity))));
            var coarseLoads=coarse.Flow.Edges.ToDictionary(e=>e.Edge,e=>e.TotalCargo);
            BigInteger edgeL1=fine.Loads.Keys.Union(coarseLoads.Keys).Aggregate(BigInteger.Zero,(sum,e)=>sum+
                BigInteger.Abs(new BigInteger(fine.Loads.GetValueOrDefault(e))-coarseLoads.GetValueOrDefault(e)));
            ulong unsold=coarse.Plan.Market.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.UnsoldMicro));
            ulong foreignFine=fine.Market.Sales.Where(r=>r.Seller!=r.Buyer).Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
            ulong foreignCoarse=coarse.Endpoints.Receptions.Where(r=>r.Member.Buyer!=coarse.Plan.Market.Receipts[r.ReceiptOrdinal-1].Source.Domain.Owner)
                .Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
            ulong crossFine=fine.Market.Sales.Where(r=>Partition(r.Source)!=Partition(r.Destination))
                .Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
            ulong crossCoarse=coarse.Plan.Market.Receipts.Where(r=>r.Source.Domain.Province!=r.Target.Province)
                .Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
            long Median(IEnumerable<long> values)=>values.OrderBy(x=>x).ElementAt(1);
            var candidateFreight=coarse.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.FreightScaled);
            var candidateNet=coarse.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled);
            Console.WriteLine($"GA_PROVINCE_ECON07E1_SUMMARY workers={population} common_us={common.Us} common_alloc={common.Bytes} fine_median_us={Median(nativeTimes.Select(t=>t.Us))} coarse_median_us={Median(provincialTimes.Select(t=>t.Us))} fine_alloc={Median(nativeTimes.Select(t=>t.Bytes))} coarse_alloc={Median(provincialTimes.Select(t=>t.Bytes))} fine_searches={nativeSearches} local_searches={coarse.LocalSearches} coarse_searches={coarse.Plan.CoarseSearches} domains={coarse.Domains} ground_nodes={coarse.GroundNodes} coarse_nodes={coarse.CoarseNodes} coarse_arcs={coarse.CoarseArcs} lots={market.SupplyLots.Count} demand_rows={market.DemandByCivilization.Count} supply_groups={coarse.Plan.Market.Supply.Count} pools={coarse.Plan.Market.Prices.Count} fine_sales={fine.Market.Sales.Count} coarse_receipts={coarse.Plan.Market.Receipts.Count} produced={market.TotalActiveCapacityMicroPerTurn} unsold={unsold} negative={coarse.Flow.Receipts.Count(r=>r.NetScaled.Sign<0)} fine_foreign={foreignFine} coarse_foreign={foreignCoarse} fine_cross={crossFine} coarse_cross={crossCoarse} fine_edges={fine.Loads.Count} coarse_edges={coarseLoads.Count} edge_cargo_l1={edgeL1} delivery_l1={l1} fine_freight={fine.Market.FreightScaled} candidate_freight={candidateFreight} fine_net={fine.Market.NetScaled} candidate_net={candidateNet} status={coarse.Status}");
            Assert.Equal(hash,new CanonicalWorldStateHasher().Compute(source.Current));
            Assert.Empty(source.AcceptedSteps);
        }
    }
}
