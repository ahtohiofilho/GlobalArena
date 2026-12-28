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
            CoarseResult RunCoarse(FineResult? auditReference,bool bounded=false,bool reserveLocal=false,bool balanceReceipts=false,bool attributeCollection=false,bool compareScratch=false)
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
                var plan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,network,cargo,taxes,observe,bounded,reserveLocal);
                if(auditReference is not null)
                    SuefProvinceViabilityAudit.Read(population,local,shared,graph,plan.Market,quotes!,auditReference.Market,cargo,taxes);
                var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan.Market,cargo,balanceReceipts);
                var flow=graph.AuditGroundFlows(plan,endpoints,attributeCollection);
                if(compareScratch)
                {
                    var freshTimes=new List<Measurement>();var reusedTimes=new List<Measurement>();
                    for(int sample=0;sample<3;sample++)
                    {
                        SuefProvinceGroundFlowAudit fresh,reused;
                        if(sample%2==0)
                        {
                            fresh=Measure(()=>graph.AuditGroundFlows(plan,endpoints,attributeCollection,freshScratchReference:true),freshTimes);
                            reused=Measure(()=>graph.AuditGroundFlows(plan,endpoints,attributeCollection),reusedTimes);
                        }
                        else
                        {
                            reused=Measure(()=>graph.AuditGroundFlows(plan,endpoints,attributeCollection),reusedTimes);
                            fresh=Measure(()=>graph.AuditGroundFlows(plan,endpoints,attributeCollection,freshScratchReference:true),freshTimes);
                        }
                        SuefProvinceAuditEquivalence.Equal(fresh,reused);
                        SuefProvinceAuditEquivalence.Equal(flow,reused);
                    }
                    Console.WriteLine($"GA_PROVINCE_ECON07G7_AUDIT workers={population} receipts={plan.Market.Receipts.Count} collection={attributeCollection} fresh_us={Median(freshTimes.Select(t=>t.Us))} reused_us={Median(reusedTimes.Select(t=>t.Us))} fresh_alloc={Median(freshTimes.Select(t=>t.Bytes))} reused_alloc={Median(reusedTimes.Select(t=>t.Bytes))} exact=true");
                }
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
            // New minimum-core candidate: same anchors, routes, costs
            // and local settlement. Only admissibility/allocation differs.
            CoarseResult Bounded()=>RunCoarse(null,true,true);
            var bounded=Bounded();
            var boundedTimes=new List<Measurement>();
            for(int sample=0;sample<3;sample++)
            {
                // Balance execution order against the unchanged control.
                if(sample%2==0){bounded=Measure(Bounded,boundedTimes);_=Coarse();}
                else{_=Coarse();bounded=Measure(Bounded,boundedTimes);}
                Console.WriteLine($"GA_PROVINCE_ECON07E3_SAMPLE workers={population} sample={sample+1} bounded_us={boundedTimes[^1].Us} bounded_alloc={boundedTimes[^1].Bytes} status={bounded.Status}");
            }
            var boundedRepeat=Bounded();
            Assert.Equal(bounded.Plan.Market.Receipts.ToArray(),boundedRepeat.Plan.Market.Receipts.ToArray());
            Assert.Equal(bounded.Plan.Market.Supply.ToArray(),boundedRepeat.Plan.Market.Supply.ToArray());
            Assert.Equal(bounded.Flow.Edges.ToArray(),boundedRepeat.Flow.Edges.ToArray());
            Assert.Equal(bounded.Flow.Receipts.ToArray(),boundedRepeat.Flow.Receipts.ToArray());
            Assert.Equal(bounded.Status,boundedRepeat.Status);
            var bm=bounded.Plan.Market;
            ulong bSold=bm.Receipts.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro));
            ulong bUnsold=bm.Supply.Aggregate(0UL,(sum,x)=>checked(sum+x.UnsoldMicro));
            Assert.Equal(market.TotalActiveCapacityMicroPerTurn,checked(bSold+bUnsold));
            Assert.Equal(bSold,bm.Prices.Aggregate(0UL,(sum,x)=>checked(sum+x.ReceivedMicro)));
            Assert.Equal(bSold,bounded.Endpoints.Receptions.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            Assert.All(bm.Receipts,x=>Assert.True(x.NetScaled.Sign>=0));
            Assert.Equal(coarse.LocalSearches,bounded.LocalSearches);
            Assert.Equal(coarse.Plan.CoarseSearches,bounded.Plan.CoarseSearches);
            if(bounded.Close is {} bc)
            {
                Assert.Equal(0UL,bUnsold);
                Assert.Equal(bc.GrossScaled,bc.FreightScaled+bc.Treasuries.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.TotalScaled));
            }
            var boundedDemand=bounded.Endpoints.Receptions.GroupBy(x=>(x.Member.Tile,x.Member.Buyer,x.Member.Pool.Commodity))
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            var boundedL1=fine.Market.MarketTotals.Aggregate(BigInteger.Zero,(sum,x)=>sum+
                BigInteger.Abs(new BigInteger(x.AllocatedGoodsMicro)-boundedDemand.GetValueOrDefault((x.Tile,x.Buyer,x.Commodity))));
            var bFreight=bounded.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.FreightScaled);
            var bNet=bounded.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.NetScaled);
            Console.WriteLine($"GA_PROVINCE_ECON07E3_SUMMARY workers={population} fine_median_us={Median(nativeTimes.Select(t=>t.Us))} control_median_us={Median(provincialTimes.Select(t=>t.Us))} bounded_median_us={Median(boundedTimes.Select(t=>t.Us))} bounded_alloc={Median(boundedTimes.Select(t=>t.Bytes))} local_searches={bounded.LocalSearches} coarse_searches={bounded.Plan.CoarseSearches} produced={market.TotalActiveCapacityMicroPerTurn} control_unsold={unsold} bounded_unsold={bUnsold} bounded_negative={bounded.Flow.Receipts.Count(x=>x.NetScaled.Sign<0)} bounded_receipts={bm.Receipts.Count} bounded_delivery_l1={boundedL1} bounded_freight={bFreight} bounded_net={bNet} status={bounded.Status}");
            // Isolate removal of the geographic preference. Same
            // routes, cap inversion, waterfilling and common final price.
            CoarseResult Open()=>RunCoarse(null,true,false);
            var open=Open();
            var openTimes=new List<Measurement>();
            var reservedMatchedTimes=new List<Measurement>();
            for(int sample=0;sample<3;sample++)
            {
                CoarseResult reservedControl;
                if((sample+perOwner)%2==0)
                {
                    open=Measure(Open,openTimes);
                    reservedControl=Measure(Bounded,reservedMatchedTimes);
                }
                else
                {
                    reservedControl=Measure(Bounded,reservedMatchedTimes);
                    open=Measure(Open,openTimes);
                }
                Assert.Equal(bm.Receipts.ToArray(),reservedControl.Plan.Market.Receipts.ToArray());
                Assert.Equal(bounded.Status,reservedControl.Status);
                Console.WriteLine($"GA_PROVINCE_ECON07E4_SAMPLE workers={population} sample={sample+1} open_us={openTimes[^1].Us} open_alloc={openTimes[^1].Bytes} reserved_us={reservedMatchedTimes[^1].Us} reserved_alloc={reservedMatchedTimes[^1].Bytes} status={open.Status}");
            }
            var om=open.Plan.Market;
            var openRepeat=Open();
            Assert.Equal(om.Supply.ToArray(),openRepeat.Plan.Market.Supply.ToArray());
            Assert.Equal(om.Prices.ToArray(),openRepeat.Plan.Market.Prices.ToArray());
            Assert.Equal(om.Receipts.ToArray(),openRepeat.Plan.Market.Receipts.ToArray());
            Assert.Equal(open.Flow.Edges.ToArray(),openRepeat.Flow.Edges.ToArray());
            Assert.Equal(open.Flow.Receipts.ToArray(),openRepeat.Flow.Receipts.ToArray());
            Assert.Equal(open.Status,openRepeat.Status);
            ulong oSold=om.Receipts.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro));
            ulong oUnsold=om.Supply.Aggregate(0UL,(sum,x)=>checked(sum+x.UnsoldMicro));
            Assert.Equal(market.TotalActiveCapacityMicroPerTurn,checked(oSold+oUnsold));
            Assert.Equal(oSold,om.Prices.Aggregate(0UL,(sum,x)=>checked(sum+x.ReceivedMicro)));
            Assert.Equal(oSold,open.Endpoints.Dispatches.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            Assert.Equal(oSold,open.Endpoints.Receptions.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            var openPrices=om.Prices.ToDictionary(x=>x.Pool);
            Assert.All(om.Receipts,x=>
            {
                Assert.Equal(openPrices[x.Target].PriceMicro!.Value,x.PriceMicro);
                Assert.Equal(new BigInteger(x.GoodsMicro)*x.PriceMicro*10000,x.GrossScaled);
                Assert.True(x.NetScaled.Sign>=0);
            });
            Assert.Equal(bounded.LocalSearches,open.LocalSearches);
            Assert.Equal(bounded.Plan.CoarseSearches,open.Plan.CoarseSearches);
            if(open.Close is {} oc)
            {
                Assert.Equal(0UL,oUnsold);
                Assert.Equal(oc.GrossScaled,oc.FreightScaled+oc.Treasuries.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.TotalScaled));
            }
            var openDemand=open.Endpoints.Receptions.GroupBy(x=>(x.Member.Tile,x.Member.Buyer,x.Member.Pool.Commodity))
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            BigInteger openL1=fine.Market.MarketTotals.Aggregate(BigInteger.Zero,(sum,x)=>sum+
                BigInteger.Abs(new BigInteger(x.AllocatedGoodsMicro)-openDemand.GetValueOrDefault((x.Tile,x.Buyer,x.Commodity))));
            ulong oForeign=open.Endpoints.Receptions.Where(x=>x.Member.Buyer!=om.Receipts[x.ReceiptOrdinal-1].Source.Domain.Owner)
                .Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro));
            ulong oCross=om.Receipts.Where(x=>x.Source.Domain.Province!=x.Target.Province)
                .Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro));
            var oFreight=open.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.FreightScaled);
            var oNet=open.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.NetScaled);
            Console.WriteLine($"GA_PROVINCE_ECON07E4_SUMMARY workers={population} fine_median_us={Median(nativeTimes.Select(t=>t.Us))} reserved_median_us={Median(reservedMatchedTimes.Select(t=>t.Us))} open_median_us={Median(openTimes.Select(t=>t.Us))} reserved_alloc={Median(reservedMatchedTimes.Select(t=>t.Bytes))} open_alloc={Median(openTimes.Select(t=>t.Bytes))} produced={market.TotalActiveCapacityMicroPerTurn} reserved_unsold={bUnsold} open_unsold={oUnsold} open_negative={open.Flow.Receipts.Count(x=>x.NetScaled.Sign<0)} open_receipts={om.Receipts.Count} open_foreign={oForeign} open_cross={oCross} open_delivery_l1={openL1} open_freight={oFreight} open_net={oNet} local_searches={open.LocalSearches} coarse_searches={open.Plan.CoarseSearches} common_price=true status={open.Status}");
            // Diagnose the actual cost overrun before changing attribution.
            // The market's estimated receipt net remains nonnegative.
            foreach(var actual in open.Flow.Receipts.Where(x=>x.NetScaled.Sign<0))
            {
                var quote=om.Receipts[actual.ReceiptOrdinal-1];
                var dispatch=open.Endpoints.Dispatches.Count(x=>x.ReceiptOrdinal==actual.ReceiptOrdinal);
                var reception=open.Endpoints.Receptions.Count(x=>x.ReceiptOrdinal==actual.ReceiptOrdinal);
                Console.WriteLine($"GA_PROVINCE_ECON07E5_DEFICIT workers={population} ordinal={actual.ReceiptOrdinal} goods={quote.GoodsMicro} source={quote.Source.Domain.Province.Value} target={quote.Target.Province.Value} estimated_net={quote.NetScaled} actual_net={actual.NetScaled} estimated_cost={quote.FreightScaled+quote.TollScaled} actual_cost={actual.FreightScaled+actual.TollScaled} dispatches={dispatch} receptions={reception}");
            }
            // Keep the same open market receipts, prices and route witnesses.
            // Compare only local physical apportionment and financial close.
            CoarseResult Balanced()=>RunCoarse(null,true,false,true);
            var balanced=RunCoarse(null,true,false,true,compareScratch:true);
            var balanceTimes=new List<Measurement>();
            var streamTimes=new List<Measurement>();
            for(int sample=0;sample<3;sample++)
            {
                CoarseResult stream;
                if((sample+perOwner)%2==0)
                {balanced=Measure(Balanced,balanceTimes);stream=Measure(Open,streamTimes);}
                else{stream=Measure(Open,streamTimes);balanced=Measure(Balanced,balanceTimes);}
                Assert.Equal(om.Receipts.ToArray(),stream.Plan.Market.Receipts.ToArray());
                Assert.Equal(open.Status,stream.Status);
                Assert.Equal(om.Receipts.ToArray(),balanced.Plan.Market.Receipts.ToArray());
                Assert.Equal(om.Prices.ToArray(),balanced.Plan.Market.Prices.ToArray());
                Assert.Equal(om.Supply.ToArray(),balanced.Plan.Market.Supply.ToArray());
                Console.WriteLine($"GA_PROVINCE_ECON07E5_SAMPLE workers={population} sample={sample+1} balanced_us={balanceTimes[^1].Us} stream_us={streamTimes[^1].Us} balanced_alloc={balanceTimes[^1].Bytes} stream_alloc={streamTimes[^1].Bytes} status={balanced.Status}");
            }
            var balanceReplay=Balanced();
            Assert.Equal(balanced.Endpoints.Dispatches.ToArray(),balanceReplay.Endpoints.Dispatches.ToArray());
            Assert.Equal(balanced.Endpoints.Receptions.ToArray(),balanceReplay.Endpoints.Receptions.ToArray());
            Assert.Equal(balanced.Flow.Edges.ToArray(),balanceReplay.Flow.Edges.ToArray());
            Assert.Equal(balanced.Flow.Receipts.ToArray(),balanceReplay.Flow.Receipts.ToArray());
            Assert.Equal(balanced.Status,balanceReplay.Status);
            Assert.Equal(open.LocalSearches,balanced.LocalSearches);
            Assert.Equal(open.Plan.CoarseSearches,balanced.Plan.CoarseSearches);
            var originalDispatch=open.Endpoints.Dispatches.GroupBy(x=>x.Lot)
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            var balancedDispatch=balanced.Endpoints.Dispatches.GroupBy(x=>x.Lot)
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            Assert.Equal(originalDispatch.Count,balancedDispatch.Count);
            Assert.All(originalDispatch,x=>Assert.Equal(x.Value,balancedDispatch[x.Key]));
            var originalReception=open.Endpoints.Receptions.GroupBy(x=>x.Member)
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            var balancedReception=balanced.Endpoints.Receptions.GroupBy(x=>x.Member)
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            Assert.Equal(originalReception.Count,balancedReception.Count);
            Assert.All(originalReception,x=>Assert.Equal(x.Value,balancedReception[x.Key]));
            if(balanced.Close is {} ec)
            {
                Assert.Equal(0UL,oUnsold);
                Assert.Equal(ec.GrossScaled,ec.FreightScaled+ec.Treasuries.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.TotalScaled));
            }
            var eFreight=balanced.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.FreightScaled);
            var eNet=balanced.Flow.Receipts.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.NetScaled);
            var eDeficit=balanced.Flow.Receipts.Where(x=>x.NetScaled.Sign<0)
                .Aggregate(BigInteger.Zero,(sum,x)=>sum-x.NetScaled);
            var oDeficit=open.Flow.Receipts.Where(x=>x.NetScaled.Sign<0)
                .Aggregate(BigInteger.Zero,(sum,x)=>sum-x.NetScaled);
            Console.WriteLine($"GA_PROVINCE_ECON07E5_SUMMARY workers={population} fine_median_us={Median(nativeTimes.Select(t=>t.Us))} stream_median_us={Median(streamTimes.Select(t=>t.Us))} balanced_median_us={Median(balanceTimes.Select(t=>t.Us))} stream_alloc={Median(streamTimes.Select(t=>t.Bytes))} balanced_alloc={Median(balanceTimes.Select(t=>t.Bytes))} unsold={oUnsold} stream_negative={open.Flow.Receipts.Count(x=>x.NetScaled.Sign<0)} balanced_negative={balanced.Flow.Receipts.Count(x=>x.NetScaled.Sign<0)} stream_deficit={oDeficit} balanced_deficit={eDeficit} stream_slices={open.Endpoints.Dispatches.Count+open.Endpoints.Receptions.Count} balanced_slices={balanced.Endpoints.Dispatches.Count+balanced.Endpoints.Receptions.Count} balanced_freight={eFreight} balanced_net={eNet} local_searches={balanced.LocalSearches} coarse_searches={balanced.Plan.CoarseSearches} status={balanced.Status}");
            // Keep E5 balanced apportionment, open competition and
            // retained physical paths. Change financial attribution only.
            CoarseResult Individual()=>RunCoarse(null,true,false,true,true);
            var individual=RunCoarse(null,true,false,true,true,compareScratch:true);
            var individualTimes=new List<Measurement>();
            var commonCostTimes=new List<Measurement>();
            for(int sample=0;sample<3;sample++)
            {
                CoarseResult commonCost;
                if((sample+perOwner)%2==0)
                {individual=Measure(Individual,individualTimes);commonCost=Measure(Balanced,commonCostTimes);}
                else{commonCost=Measure(Balanced,commonCostTimes);individual=Measure(Individual,individualTimes);}
                Assert.Equal(balanced.Status,commonCost.Status);
                Assert.Equal(balanced.Plan.Market.Receipts.ToArray(),individual.Plan.Market.Receipts.ToArray());
                Assert.Equal(balanced.Endpoints.Dispatches.ToArray(),individual.Endpoints.Dispatches.ToArray());
                Assert.Equal(balanced.Endpoints.Receptions.ToArray(),individual.Endpoints.Receptions.ToArray());
                Assert.Equal(balanced.Flow.Edges.ToArray(),individual.Flow.Edges.ToArray());
                Assert.Equal(balanced.Flow.Receipts.ToArray(),individual.Flow.Receipts.ToArray());
                Assert.Equal(balanced.Flow.OwnerTolls.ToArray(),individual.Flow.OwnerTolls.ToArray());
            }
            var individualReplay=Individual();
            Assert.Equal(individual.Status,individualReplay.Status);
            Assert.Equal(individual.Flow.CollectionCharges!.ToArray(),individualReplay.Flow.CollectionCharges!.ToArray());
            Assert.Equal(balanced.LocalSearches,individual.LocalSearches);
            Assert.Equal(balanced.Plan.CoarseSearches,individual.Plan.CoarseSearches);
            var chargeIndex=individual.Flow.CollectionCharges!.ToDictionary(c=>c.Dispatch);
            Assert.Equal(individual.Endpoints.Dispatches.Count,chargeIndex.Count);
            var dispatchGroups=individual.Endpoints.Dispatches.ToLookup(x=>x.ReceiptOrdinal);
            BigInteger collectionTotal=0,sharedTotal=0,individualDeficit=0;
            int negativeDispatches=0;
            var lotNet=new Dictionary<FoundationPhysicalSupplyLot,BigInteger>();
            foreach(var actual in individual.Flow.Receipts)
            {
                var r=individual.Plan.Market.Receipts[actual.ReceiptOrdinal-1];
                var dispatch=dispatchGroups[actual.ReceiptOrdinal];
                BigInteger collection=dispatch.Aggregate(BigInteger.Zero,(sum,d)=>sum+
                    chargeIndex[d].FreightScaled+chargeIndex[d].TollScaled);
                BigInteger sharedCost=actual.FreightScaled+actual.TollScaled-collection;
                Assert.True(sharedCost.Sign>=0);
                collectionTotal+=collection;sharedTotal+=sharedCost;
                ulong cumulative=0;BigInteger sharedAssigned=0,netAssigned=0;
                foreach(var d in dispatch)
                {
                    cumulative=checked(cumulative+d.GoodsMicro);
                    var next=sharedCost*cumulative/r.GoodsMicro;
                    var tax=new BigInteger(d.GoodsMicro)*r.PriceMicro*taxes[d.Lot.Owner];
                    var net=d.GrossScaled-tax-chargeIndex[d].FreightScaled-chargeIndex[d].TollScaled-(next-sharedAssigned);
                    sharedAssigned=next;netAssigned+=net;
                    lotNet[d.Lot]=lotNet.GetValueOrDefault(d.Lot)+net;
                    if(net.Sign<0){negativeDispatches++;individualDeficit-=net;}
                }
                Assert.Equal(sharedCost,sharedAssigned);
                Assert.Equal(actual.NetScaled,netAssigned);
            }
            if(individual.Close is {} ic)
            {
                Assert.Equal(0,negativeDispatches);
                Assert.NotNull(balanced.Close);
                Assert.Equal(balanced.Close!.Treasuries.ToArray(),ic.Treasuries.ToArray());
                Assert.Equal(balanced.Close.NetScaled,ic.NetScaled);
                Assert.Equal(ic.GrossScaled,ic.FreightScaled+ic.Treasuries.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.TotalScaled));
            }
            Console.WriteLine($"GA_PROVINCE_ECON07E6_SUMMARY workers={population} fine_median_us={Median(nativeTimes.Select(t=>t.Us))} balanced_median_us={Median(commonCostTimes.Select(t=>t.Us))} individual_median_us={Median(individualTimes.Select(t=>t.Us))} balanced_alloc={Median(commonCostTimes.Select(t=>t.Bytes))} individual_alloc={Median(individualTimes.Select(t=>t.Bytes))} unsold={oUnsold} negative_receipts={individual.Flow.Receipts.Count(x=>x.NetScaled.Sign<0)} negative_dispatches={negativeDispatches} negative_lots={lotNet.Values.Count(x=>x.Sign<0)} individual_deficit={individualDeficit} collection_cost={collectionTotal} shared_cost={sharedTotal} local_searches={individual.LocalSearches} coarse_searches={individual.Plan.CoarseSearches} status={individual.Status}");
            // Consumption is an independent downstream contract. Use the
            // approved E5 monetary close, not the blocked E6 dispatch
            // attribution, and never fabricate fine bilateral sales.
            Assert.NotNull(balanced.Close);
            var consumptionTimes=new List<Measurement>();
            SuefProvinceConsumptionReading Consume()=>SuefProvinceConsumptionSettlement.Read(
                calendar,balanced.Plan.Market,balanced.Endpoints,balanced.Close!,provider.Primary,rules.Settlement.Demand);
            var consumption=Consume();
            for(int sample=0;sample<3;sample++)consumption=Measure(Consume,consumptionTimes);
            Assert.NotNull(consumption.Nutrition);
            Assert.NotNull(consumption.Maintenance);
            var nutrition=consumption.Nutrition!;
            var maintenance=consumption.Maintenance!;
            var replayConsumption=Consume();
            Assert.Equal(nutrition.Intake.ToArray(),replayConsumption.Nutrition!.Intake.ToArray());
            Assert.Equal(nutrition.Records.ToArray(),replayConsumption.Nutrition.Records.ToArray());
            Assert.Equal(population,nutrition.Records.Count);
            Assert.Equal(population*6,nutrition.Intake.Count);
            Assert.Equal(workers.Select(w=>w.Id).OrderBy(x=>x.Value).ToArray(),
                nutrition.Records.Select(x=>x.Worker).OrderBy(x=>x.Value).ToArray());
            Assert.Equal(market.DemandByCivilization.Count,maintenance.Buckets.Count);
            var received=balanced.Endpoints.Receptions.GroupBy(x=>(x.Member.Buyer,x.Member.Tile,x.Member.Pool.Commodity))
                .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.GoodsMicro)));
            foreach(var bucket in maintenance.Buckets)
            {
                Assert.Equal(received.GetValueOrDefault((bucket.Owner,bucket.Node,bucket.Item)),bucket.Market.ReceivedMicro);
                Assert.Equal(bucket.Market.DemandMicro,bucket.Market.MaintainedMicro+bucket.Market.UnmetMicro);
                Assert.Equal(bucket.Market.ReceivedMicro,bucket.Market.MaintainedMicro+bucket.Market.ExcessMicro);
                Assert.Equal(new BigInteger(bucket.Market.MaintainedMicro)*bucket.Market.DemandMicro,
                    bucket.Shares.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.MaintainedNumerator));
            }
            var material=SuefSustainabilityPressure.ReadMaterials(maintenance.Buckets.SelectMany(b=>b.Shares)
                .Where(x=>!x.Asset.FuelGeneratorId.HasValue&&!x.Asset.ElectricalCapital.HasValue));
            Assert.Equal(material,SuefSustainabilityPressure.ReadMaterials(replayConsumption.Maintenance!.Buckets
                .SelectMany(b=>b.Shares).Where(x=>!x.Asset.FuelGeneratorId.HasValue&&!x.Asset.ElectricalCapital.HasValue)));
            var efficiency=calendar.Ending.HumanEfficiency!;
            var fineNutrition=SuefFirstEconomicPublication.ReadClosingNutritionFromReceipts(calendar.Ending,calendar.Timeline,
                fine.Market.Sales.Select(x=>(x.Buyer,x.Destination,x.Commodity,x.GoodsMicro)),market.SupplyLots,
                market.DemandByCivilization,calendar.MilitaryProcurement,provider.Primary,rules.Settlement.Demand,1UL,
                efficiency.SubsistenceMicroPerWholeGood,efficiency.BetaNumerator,efficiency.BetaDenominator,0);
            var fineMaintenance=SuefRealizedMaintenance.ReadRecomposedFromReceipts(calendar,1UL,
                fine.Market.Sales.Select(x=>(x.Buyer,x.Destination,x.Commodity,x.GoodsMicro,x.PriceMicro)),null);
            var fineH=fineNutrition.Records.ToDictionary(x=>x.Worker,x=>x.EfficiencyMicro);
            var hL1=nutrition.Records.Aggregate(BigInteger.Zero,(sum,x)=>sum+BigInteger.Abs(x.EfficiencyMicro-fineH[x.Worker]));
            var fineFood=fineNutrition.Intake.ToDictionary(x=>(x.Worker,x.Commodity),x=>x.ConsumedMicro);
            var foodL1=nutrition.Intake.Aggregate(BigInteger.Zero,(sum,x)=>sum+BigInteger.Abs(
                new BigInteger(x.ConsumedMicro)-fineFood[(x.Worker,x.Commodity)]));
            Assert.Throws<InvalidOperationException>(()=>SuefProvinceConsumptionSettlement.Read(calendar,
                balanced.Plan.Market,balanced.Endpoints with {Receptions=Array.Empty<SuefProvinceReception>()},
                balanced.Close!,provider.Primary,rules.Settlement.Demand));
            Console.WriteLine($"GA_PROVINCE_ECON07E7_SUMMARY workers={population} consumption_median_us={Median(consumptionTimes.Select(t=>t.Us))} consumption_alloc={Median(consumptionTimes.Select(t=>t.Bytes))} worker_food_rows={nutrition.Intake.Count} worker_h_rows={nutrition.Records.Count} fine_zero_h={fineNutrition.Records.Count(x=>x.EfficiencyMicro.IsZero)} provincial_zero_h={nutrition.Records.Count(x=>x.EfficiencyMicro.IsZero)} food_l1={foodL1} h_l1={hL1} maintenance_buckets={maintenance.Buckets.Count} asset_materials={material.Length} fine_unmet_buckets={fineMaintenance.Buckets.Count(x=>x.Market.UnmetMicro>0)} provincial_unmet_buckets={maintenance.Buckets.Count(x=>x.Market.UnmetMicro>0)} native_laws=true no_new_search=true");
            var consequenceTimes=new List<Measurement>();
            SuefProvinceConsequenceReading Consequences()=>SuefProvinceConsequences.Read(calendar,
                balanced.Plan.Market,balanced.Endpoints,balanced.Close!,provider,rules.Settlement.Demand);
            var consequence=Consequences();
            for(int sample=0;sample<3;sample++)consequence=Measure(Consequences,consequenceTimes);
            Assert.Equal(nutrition.Records.ToArray(),consequence.Consumption.Nutrition!.Records.ToArray());
            Assert.Equal(material,consequence.Sustainability!.Materials.ToArray());
            Assert.Equal(owners,consequence.Credits.Keys.OrderBy(o=>o.Value).ToArray());
            Assert.Equal(balanced.Close!.GrossScaled-balanced.Close.FreightScaled,
                consequence.Credits.Values.Aggregate(BigInteger.Zero,(sum,v)=>sum+v));
            Assert.Equal(1UL,consequence.CapitalTracking!.SourceCycle);
            Assert.Empty(consequence.CapitalTracking.Entries);
            Assert.Null(consequence.IndustrialLoss);
            Assert.Null(consequence.ElectricalLoss);
            // Identical receipts, independently projected as in G4, vs
            // one validated material vector. No new clearing or routes.
            var oldTimes=new List<Measurement>();var sharedTimes=new List<Measurement>();
            var old=(Tracking:SuefRecomposedMaintenance.Advance(calendar,1UL,provider,consequence.Consumption.Maintenance),
                Finance:SuefRecomposedMaintenance.ReadFinance(calendar,1UL,consequence.Credits,null,consequence.Consumption.Maintenance!));
            for(int sample=0;sample<3;sample++)
            {
                old=Measure(()=>(Tracking:SuefRecomposedMaintenance.Advance(calendar,1UL,provider,consequence.Consumption.Maintenance),
                    Finance:SuefRecomposedMaintenance.ReadFinance(calendar,1UL,consequence.Credits,null,consequence.Consumption.Maintenance!)),oldTimes);
                var reused=Measure(()=>SuefRecomposedMaintenance.ReadFinanceAndAdvance(calendar,1UL,provider,
                    consequence.Credits,null,consequence.Consumption.Maintenance),sharedTimes);
                Assert.Equal(old.Tracking!.Entries.ToArray(),reused.Tracking!.Entries.ToArray());
                Assert.Equal(old.Tracking.SourceCycle,reused.Tracking.SourceCycle);
                Assert.Equal(old.Tracking.ResidualDenominator,reused.Tracking.ResidualDenominator);
                Assert.Equal(old.Finance.Materials.ToArray(),reused.Sustainability!.Materials.ToArray());
                Assert.Equal(old.Finance.Finances.ToArray(),reused.Sustainability.Finances.ToArray());
            }
            Console.WriteLine($"GA_PROVINCE_ECON07G5_MATERIAL workers={population} independent_us={Median(oldTimes.Select(t=>t.Us))} shared_us={Median(sharedTimes.Select(t=>t.Us))} independent_alloc={Median(oldTimes.Select(t=>t.Bytes))} shared_alloc={Median(sharedTimes.Select(t=>t.Bytes))} exact=true");
            var consequenceReplay=Consequences();
            Assert.Equal(consequence.Sustainability.Finances.ToArray(),consequenceReplay.Sustainability!.Finances.ToArray());
            Assert.Equal(consequence.Sustainability.Materials.ToArray(),consequenceReplay.Sustainability.Materials.ToArray());
            Console.WriteLine($"GA_PROVINCE_ECON07E8_SUMMARY workers={population} consequence_median_us={Median(consequenceTimes.Select(t=>t.Us))} consequence_alloc={Median(consequenceTimes.Select(t=>t.Bytes))} owner_finances={consequence.Sustainability.Finances.Count} asset_materials={consequence.Sustainability.Materials.Count} native_laws=true no_new_search=true");
            Assert.Equal(hash,new CanonicalWorldStateHasher().Compute(source.Current));
            Assert.Empty(source.AcceptedSteps);
        }
    }
}
