using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Larger detached workload, not canonical discovery, funding, or growth.
// Keep physical market rows fixed to isolate evolving logistics memory.
internal static class SuefProvinceLoadedScaleAudit
{
    internal static void Read(SuefRecomposedFirstPublication prior,SuefPreparedFaultConsumers consumers,
        SuefRecomposedCalendarProvider provider,SuefNewGameRules rules,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,int physical)
    {
        var world=consumers.World;
        var authority=prior.Fork();
        var owners=prior.State.Civilizations.Civilizations.OrderBy(o=>o.Value).ToArray();
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var market=prior.Close.Physical.Market;
        ulong expected=prior.Close.Physical.Calendar.TotalProductionMicro;
        var taxes=owners.ToDictionary(o=>o,_=>100U);
        var initial=prior.Hash;
        var territory=new Dictionary<CivilizationId,SuefRevealedTerritorySnapshot>();
        var oldKnown=new HashSet<PhysicalTacticalTileId>();
        var newKnown=new HashSet<PhysicalTacticalTileId>();
        int oldSellerTiles=0,newSellerTiles=0;
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        foreach(var owner in owners)
        {
            var natural=authority.Knowledge(owner);
            oldKnown.UnionWith(natural.KnownTiles);oldSellerTiles+=natural.KnownTiles.Count;
            var seen=natural.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
            // Two additional adjacency rings of explicitly hypothetical
            // knowledge, including coast/water; not movement admission.
            for(int ring=0;ring<2;ring++)
                seen.UnionWith(seen.SelectMany(n=>world.Topology.Cells[checked((int)n.Value-1)].AdjacentCellIds).ToArray());
            var expanded=natural.WithAdditionalKnownTiles(seen.Select(Tile));
            territory.Add(owner,expanded);newKnown.UnionWith(expanded.KnownTiles);
            newSellerTiles+=expanded.KnownTiles.Count;
        }
        Assert.True(newSellerTiles>oldSellerTiles);
        Assert.True(oldKnown.IsSubsetOf(newKnown));
        var active=new Dictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>();
        var priorLoads=prior.Close.Economic.Result.NextAquaticHistory.Quotes
            .Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&q.ObservedCargoMicro>0)
            .OrderByDescending(q=>q.ObservedCargoMicro).ThenBy(q=>q.Profile.Resource.Primary).ToArray();
        var holders=new Dictionary<PhysicalTacticalEdgeId,CivilizationId>();
        foreach(var owner in owners)
            foreach(var crossing in authority.KnownLand(owner).Crossings)
                if(provider.Logistics.HasFinanceableEdge(crossing.Edge))holders.TryAdd(crossing.Edge,owner);
        ulong capital=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        foreach(var row in priorLoads)
        {
            var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,new StrategicEdgeId(row.Profile.Resource.Primary));
            if(!holders.TryGetValue(edge,out var owner))continue;
            active.Add(edge,(owner,capital));
            if(active.Count==40)break;
        }
        Assert.NotEmpty(active);
        var roadIds=active.Keys.Select(e=>e.FineStrategicEdgeId.Value).ToHashSet();
        var ground=consumers.CreateGroundCoast();
        int ports=0;
        foreach(var owner in owners)
        {
            var occupied=prior.State.Workers.Workers.Where(w=>w.Owner==owner)
                .Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
            foreach(var coast in ground.CaptureKnown(territory[owner],owner).Coasts
                .Where(c=>occupied.Contains(c.Quote.Access.Land)&&provider.Logistics.HasFinanceableEdge(c.Edge))
                .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value))
            {
                if(!active.TryAdd(coast.Edge,(owner,capital)))continue;
                ports++;break; // at most one hypothetical coastal asset per owner
            }
        }
        var banks=new Dictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Money)>();
        var rates=new Dictionary<(CivilizationId Owner,CivilizationId Seller),ulong>();
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        long start=Stopwatch.GetTimestamp();
        foreach(var owner in owners)
        {
            var local=provider.Logistics.CaptureKnownRights(territory[owner],owner,
                checked(prior.State.Revision+1UL),prior.Close.Economic.Ordinal,
                prior.Close.ClosedWork,active,banks,rates,rates);
            land.Add(owner,local.Land);scopes.Add(owner,local.Scope);
        }
        var captured=new SuefAquaticResourceScope.Shared(scopes,land,policy.Sensitivity.GroundMicro);
        var shared=captured.ForShorelineShadow();
        shared.RequireCyclePolicy(policy);
        long captureUs=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        Assert.Equal(roadIds.Count,shared.ReadProfiles().Count(p=>p.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&
            roadIds.Contains(p.Resource.Primary)&&p.ActivatedCapitalMoneyMicro==capital));
        Console.WriteLine($"GA_PROVINCE_LOADED_SETUP physical={physical} workers={prior.State.Workers.Workers.Count} owners={owners.Length} old_known={oldKnown.Count} expanded_known={newKnown.Count} old_seller_tiles={oldSellerTiles} expanded_seller_tiles={newSellerTiles} roads={roadIds.Count} ports={ports} profiles={shared.ReadProfiles().Count} capture_us={captureUs} hypothetical=true");
        SuefAquaticResourceScope.Shared.ExactOpening Freeze(SuefAquaticResourceScope.Shared.History? history)
            =>shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,history,policy.PenaltyMicro);
        SuefEconomicCloseResult Close(SuefAquaticResourceScope.Shared.ExactOpening opening,string mode)
            =>SuefEconomicClose.EvaluateExact(opening,market,policy.Cargo,taxes,owners,expected,
                policy.CongestionRelaxation,policy.LearningRelaxation,
                mode is "fine" or "fine_full_reference"?null:
                    new FoundationProvinceAllocationDiagnostic(regions,false,true,mode=="joint"),
                referenceGlobalTargets:mode=="fine_full_reference",
                referenceExactWitness:mode=="fine_full_reference",
                referenceFreshWorkspace:mode=="fine_full_reference",
                referenceAuditStorage:mode=="fine_full_reference");
        // Establish genuinely loaded physical memory from two repeated
        // closes using the expanded graph and hypothetical installed stock.
        SuefAquaticResourceScope.Shared.History? warm=null;
        for(int turn=1;turn<=2;turn++)
        {
            var frozen=Freeze(warm);
            long bytes=GC.GetAllocatedBytesForCurrentThread();start=Stopwatch.GetTimestamp();
            var result=Close(frozen,"fine");
            long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Verify(result);
            if(turn==1)
            {
                // Repeated deliveries of the very same physical witness
                // must each start with fresh visitation state and retain
                // independent immutable receipts. Check both ground and
                // mixed routes where present, outside the timed close.
                var examples=result.Market.Sales.Where(s=>s.ExactAutonomyRoute!.Steps.Count>0)
                    .GroupBy(s=>s.Route.Links.Any(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground))
                    .Select(g=>g.First()).ToArray();
                Assert.NotEmpty(examples);
                foreach(var sale in examples)
                {
                    var service=frozen.Sellers[sale.Seller];
                    var evidence=new FoundationExactAutonomyDeliveryEvidence(1UL,sale.Commodity,
                        policy.Cargo.CargoMicro(sale.Commodity,sale.GoodsMicro),policy.Cargo.CargoUnitCode,
                        FoundationMixedLocation.Ground(sale.Source.FineStrategicCellId),
                        FoundationMixedLocation.Ground(sale.Destination.FineStrategicCellId),
                        sale.ExactAutonomyRoute!);
                    var pair=new[]{evidence,evidence with {DeliveryOrdinal=2UL}};
                    var audit=FoundationMixedRouteAuditor.AuditSuefExact(service,evidence.CargoUnitCode,pair);
                    Assert.Equal(checked(2UL*evidence.CargoMicro),audit.DeliveredCargoMicro);
                    Assert.Equal(2,audit.Deliveries.Count);
                    var first=audit.Deliveries[0].Steps;
                    var second=audit.Deliveries[1].Steps;
                    Assert.NotSame(first,second);
                    Assert.Equal(first.ToArray(),second.ToArray());
                    Assert.Throws<NotSupportedException>(()=>((IList<FoundationMixedDirectedStep>)first)[0]=second[0]);
                    var broken=evidence.Route.Steps.ToArray();
                    broken[0]=broken[0] with {TotalAfter=broken[0].TotalAfter+new FoundationWideMoney(1UL)};
                    var invalid=evidence with {Route=evidence.Route with {Steps=Array.AsReadOnly(broken)}};
                    foreach(bool reference in new[]{false,true})
                        Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(
                            service,evidence.CargoUnitCode,new[]{evidence,invalid with {DeliveryOrdinal=2UL}},reference));
                    Assert.Equal(first.ToArray(),FoundationMixedRouteAuditor.AuditSuefExact(
                        service,evidence.CargoUnitCode,new[]{evidence}).Deliveries[0].Steps.ToArray());
                }
            }
            warm=result.NextAquaticHistory;
            Log(result,"warm_fine",turn,us,alloc);
        }
        Assert.NotNull(warm);
        Assert.Contains(warm!.Quotes,q=>q.ObservedCargoMicro>0);
        var matched=Freeze(warm);
        SuefProvinceMatchedCloseAudit.Read(matched,market,policy.Cargo,taxes,owners,expected,
            policy.CongestionRelaxation,policy.LearningRelaxation,regions,roadIds,physical,"loaded_expanded");
        // Separate three-close trajectories on identical fixed economic
        // inputs; only accepted resource usage/congestion/learning evolves.
        // No price/production/treasury/nutrition feedback in this lab.
        string[] modes={"fine","fine_full_reference","pooled","joint"};
        var histories=modes.ToDictionary(m=>m,_=>warm);
        for(int turn=1;turn<=3;turn++)
        {
            var results=new Dictionary<string,SuefEconomicCloseResult>();
            for(int offset=0;offset<modes.Length;offset++)
            {
                string mode=modes[(turn-1+offset)%modes.Length];
                var frozen=Freeze(histories[mode]);
                long bytes=GC.GetAllocatedBytesForCurrentThread();start=Stopwatch.GetTimestamp();
                var result=Close(frozen,mode);
                long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                Verify(result);
                histories[mode]=result.NextAquaticHistory;results.Add(mode,result);
                Log(result,mode,turn,us,alloc);
            }
            var exact=results["fine"];
            var original=results["fine_full_reference"];
            Assert.Equal(exact.Market.MarketTotals.ToArray(),original.Market.MarketTotals.ToArray());
            Assert.Equal(exact.Market.Sales.Count,original.Market.Sales.Count);
            for(int i=0;i<exact.Market.Sales.Count;i++)
            {
                var a=exact.Market.Sales[i];var b=original.Market.Sales[i];
                Assert.Equal((a.Ordinal,a.Seller,a.Buyer,a.Source,a.Destination,a.Commodity,a.Occupation,
                    a.GoodsMicro,a.PriceMicro,a.GrossScaled,a.FreightScaled,a.TollScaled,a.TaxScaled,a.NetScaled),
                    (b.Ordinal,b.Seller,b.Buyer,b.Source,b.Destination,b.Commodity,b.Occupation,
                    b.GoodsMicro,b.PriceMicro,b.GrossScaled,b.FreightScaled,b.TollScaled,b.TaxScaled,b.NetScaled));
                Assert.Equal(a.Route.Links.ToArray(),b.Route.Links.ToArray());
                Assert.Equal(a.ExactAutonomyRoute!.Cost,b.ExactAutonomyRoute!.Cost);
                Assert.Equal(a.ExactAutonomyRoute.Steps.ToArray(),b.ExactAutonomyRoute.Steps.ToArray());
            }
            Assert.Equal(exact.Accounting.Accounts.ToArray(),original.Accounting.Accounts.ToArray());
            Assert.Equal(exact.NextAquaticHistory.Quotes.ToArray(),original.NextAquaticHistory.Quotes.ToArray());
            Assert.Equal(exact.NextAquaticHistory.Memory.Count,original.NextAquaticHistory.Memory.Count);
            Assert.All(exact.NextAquaticHistory.Memory,p=>Assert.Equal(p.Value,original.NextAquaticHistory.Memory[p.Key]));
            Assert.Equal(exact.NextAquaticHistory.References.Count,original.NextAquaticHistory.References.Count);
            Assert.All(exact.NextAquaticHistory.References,p=>Assert.Equal(p.Value,original.NextAquaticHistory.References[p.Key]));
            Console.WriteLine($"GA_ECON_INTEGRATED_TRAJECTORY physical={physical} turn={turn} sales={exact.Market.Sales.Count} exact_equivalence=true");
            var reference=exact.Market;
            var demand=reference.MarketTotals.ToDictionary(t=>(t.Tile,t.Buyer,t.Commodity));
            foreach(var mode in modes.Where(m=>m!="fine"))
            {
                var result=results[mode].Market;
                BigInteger delta=result.MarketTotals.Aggregate(BigInteger.Zero,(sum,t)=>sum+
                    BigInteger.Abs(new BigInteger(t.AllocatedGoodsMicro)-demand[(t.Tile,t.Buyer,t.Commodity)].AllocatedGoodsMicro));
                Console.WriteLine($"GA_PROVINCE_LOADED_DELTA physical={physical} turn={turn} mode={mode} delivery_l1_micro={delta} net_delta_scaled={result.NetScaled-reference.NetScaled} freight_delta_scaled={result.FreightScaled-reference.FreightScaled}");
            }
        }
        Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(prior.State));
        Assert.Empty(prior.State.Constructions.Projects);

        void Verify(SuefEconomicCloseResult result)
        {
            Assert.Equal(expected,result.Market.SoldGoodsMicro);
            Assert.Equal(result.Market.GrossScaled,result.Market.FreightScaled+result.Market.TreasuryCreditScaled);
            Assert.All(result.Market.Sales,s=>Assert.True(s.NetScaled.Sign>=0));
        }

        void Log(SuefEconomicCloseResult result,string mode,int turn,long us,long alloc)
        {
            ulong Sum(IEnumerable<FoundationRiverShadowSale> rows)=>rows.Aggregate(0UL,(a,s)=>checked(a+s.GoodsMicro));
            var arm=result.Market;
            ulong international=Sum(arm.Sales.Where(s=>s.Seller!=s.Buyer));
            ulong cross=Sum(arm.Sales.Where(s=>regions[s.Source.FineStrategicCellId]!=regions[s.Destination.FineStrategicCellId]));
            ulong longGround=Sum(arm.Sales.Where(s=>s.Route.Links.Count>3&&s.Route.Links.All(l=>l.Kind==FoundationMixedFreightLinkKind.Ground)));
            ulong mixed=Sum(arm.Sales.Where(s=>s.Route.Links.Any(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground)));
            ulong via=Sum(arm.Sales.Where(s=>s.Route.Links.Any(l=>l.GroundEdge is { } e&&roadIds.Contains(e.Value))));
            var history=result.NextAquaticHistory;
            Console.WriteLine($"GA_PROVINCE_LOADED_TURN physical={physical} mode={mode} turn={turn} elapsed_us={us} thread_alloc_bytes={alloc} sales={arm.Sales.Count} sold={arm.SoldGoodsMicro} remote={arm.RemoteGoodsMicro} international={international} cross_region={cross} long_ground={longGround} mixed={mixed} road_goods={via} loaded_resources={history.Quotes.Count(q=>q.ObservedCargoMicro>0)} memory_entries={history.Memory.Count} freight_scaled={arm.FreightScaled} net_scaled={arm.NetScaled}");
        }
    }
}
