using System.Numerics;
using System.Diagnostics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Matched cold genesis evidence only. The native market is a control,
// never a fallback or an input into the accepted provincial publication.
internal static class SuefProvinceCoupledViabilityAudit
{
    internal static void Read(WorldState.SuefGenesisExploration source,
        SuefRecomposedCalendarProvider provider,SuefPhysicalCalendarPolicy time,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,long budget)
    {
        var before=source.Current;
        int workers=before.Workers.Workers.Count;
        Assert.Equal(0UL,before.Revision);
        var physical=SuefPhysicalCalendar.EvaluateRecomposed(source,Array.Empty<SuefFounderStep>(),time,settlement.Demand,provider);
        var taxes=settlement.TaxRates.ToDictionary(r=>r.Civilization,r=>r.GrossRevenueBasisPoints);
        if(provider.ElectricalOperation)
        {
            var grid=SuefElectricalTurn.EvaluateRecomposed(physical,provider,null,taxes);
            if(provider.ElectricalProductivityBonusMicro is { } bonus)
                physical.ApplyElectricalProductivity(grid,bonus);
        }
        var capture=physical.CaptureRecomposedSettlementLogistics(provider.Logistics);
        var scope=policy.ExperimentalShorelineMarket?capture.Shared.ForShorelineShadow():capture.Shared;
        scope.RequireCyclePolicy(policy);
        var opening=scope.FreezeExact(capture.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,null,policy.PenaltyMicro);
        var prepared=SuefProvinceMixedPreparation.Prepare(1UL,physical.Market,t=>regions[t.FineStrategicCellId],opening,budget);
        var netted=prepared.Ground.CompileNettedLocalQuotes(prepared.Local,prepared.Shared);
        IReadOnlyList<SuefProvinceMarketQuote>? quotes=null;
        var candidate=SuefProvinceSharedMarket.Clear(1UL,prepared.Ground.AccessQuotes,prepared.Shared.Pools,
            prepared.Ground.PoolAccess,prepared.Network,policy.Cargo,taxes,q=>quotes=q,
            boundedCapacity:true,nettedLocalQuotes:netted,protectZeroCostCapacity:true);
        var blocked=candidate.Market.Supply.Where(b=>b.UnsoldMicro>0UL).ToArray();
        Assert.NotEmpty(blocked);
        var timer=Stopwatch.StartNew();
        FoundationRiverShadowArm fine;
        try
        {
            fine=FoundationRiverShadowMarket.EvaluateSuefExact(physical.Market,policy.Cargo,taxes,opening.Sellers);
        }
        catch(InvalidOperationException e) when(e.Message=="Bounded mixed market requires positive local demand at each supply site.")
        {
            // A native prerequisite failure is a distinct outcome, not
            // evidence that the provincial abstraction caused the block.
            Console.WriteLine($"GA_PROVINCE_ECON07G2_NATIVE_BLOCK workers={workers} reason={e.Message.Replace(' ','_')}");
            Assert.Same(before,source.Current);
            return;
        }
        long nativeUs=(long)timer.Elapsed.TotalMicroseconds;
        _=FoundationMixedTemporalFinancialBridge.Reconcile(physical.Market,fine,before.Civilizations.Civilizations,
            physical.Calendar.TotalProductionMicro);
        Assert.Equal(physical.Market.TotalActiveCapacityMicroPerTurn,fine.SoldGoodsMicro);
        Assert.Equal(fine.GrossScaled,fine.FreightScaled+fine.TreasuryCreditScaled);
        var bySource=quotes!.ToLookup(q=>q.Source);
        var quoteIndex=quotes!.ToDictionary(q=>(q.Source,q.Target));
        var price=candidate.Market.Prices.ToDictionary(p=>p.Pool);
        var members=prepared.Shared.Members.ToDictionary(m=>(m.Tile,m.Buyer,m.Pool.Commodity),m=>m.Pool);
        SuefProvinceSupplyKey Source(FoundationRiverShadowSale s)=>new(prepared.Local.DomainOf(s.Seller,s.Source),s.Commodity);
        SuefProvincePricePoolKey Target(FoundationRiverShadowSale s)=>members[(s.Destination,s.Buyer,s.Commodity)];
        var native=fine.Sales.ToLookup(Source);
        var nativePools=fine.Sales.GroupBy(Target).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
        var nativePooledPrice=nativePools.ToDictionary(p=>p.Key,p=>FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
            new BigInteger(price[p.Key].DemandMicro)*1_000_000UL*1_000_000UL/p.Value));
        ulong Cap(SuefProvinceMarketQuote q)=>FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
            price[q.Target].DemandMicro,new BigInteger(policy.Cargo.CargoMicro(q.Source.Commodity,1_000_000UL))*
            (q.PhysicalHalfMicro+q.TariffHalfMicro),taxes[q.Source.Domain.Owner],2U);
        var locked=candidate.Market.Receipts.GroupBy(r=>r.Target).ToDictionary(g=>g.Key,
            g=>g.Min(r=>Cap(quoteIndex[(r.Source,r.Target)])));
        BigInteger NativePooledNet(FoundationRiverShadowSale sale)
            =>new BigInteger(sale.GoodsMicro)*nativePooledPrice[Target(sale)]*(10_000U-taxes[sale.Seller])
                -sale.FreightScaled-sale.TollScaled;
        ulong self=0,missing=0,overpriced=0,pooledNegative=0,noZeroUnsold=0,individualResidualShort=0,lockedResidualShort=0;
        int noZero=0,pooledNegativeGroups=0;
        foreach(var b in blocked)
        {
            var sales=native[b.Source].ToArray();
            Assert.Equal(b.ProducedMicro,sales.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
            var q=bySource[b.Source].ToArray();
            var localSelf=sales.Where(s=>s.Source==s.Destination).Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            ulong nativeMissing=0,nativeOverpriced=0;
            foreach(var g in sales.GroupBy(Target))
            {
                ulong goods=g.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
                if(!quoteIndex.TryGetValue((b.Source,g.Key),out var estimate))
                {nativeMissing=checked(nativeMissing+goods);continue;}
                var actual=g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.ExactAutonomyRoute!.Cost.Exact*s.GoodsMicro);
                if((estimate.PhysicalHalfMicro+estimate.TariffHalfMicro)*goods>actual)
                    nativeOverpriced=checked(nativeOverpriced+goods);
            }
            var nativeNegative=sales.Where(s=>NativePooledNet(s).Sign<0).Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            // Actual native freight at hypothetical common provincial
            // prices isolates price aggregation from route estimation.
            // Not a candidate allocation or a proposed new price law.
            ulong mass=policy.Cargo.CargoMicro(b.Source.Commodity,1_000_000UL);
            ulong quantum=1_000_000UL/FoundationPhysicalMarginalMarketDistributor.Gcd(1_000_000UL,mass);
            BigInteger Remaining(bool withLocks)=>q.Aggregate(BigInteger.Zero,(sum,route)=>
            {
                ulong cap=Cap(route);
                if(withLocks)cap=Math.Min(cap,locked.GetValueOrDefault(route.Target,ulong.MaxValue));
                ulong free=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(cap,price[route.Target].ReceivedMicro,0UL);
                return sum+free-free%quantum;
            });
            var individual=Remaining(false);var joint=Remaining(true);
            int zero=q.Count(r=>r.PhysicalHalfMicro.IsZero&&r.TariffHalfMicro.IsZero);
            if(zero==0){noZero++;noZeroUnsold=checked(noZeroUnsold+b.UnsoldMicro);}
            if(individual<b.UnsoldMicro)individualResidualShort=checked(individualResidualShort+b.UnsoldMicro);
            if(joint<b.UnsoldMicro)lockedResidualShort=checked(lockedResidualShort+b.UnsoldMicro);
            if(nativeNegative>0UL)pooledNegativeGroups++;
            self=checked(self+localSelf);missing=checked(missing+nativeMissing);overpriced=checked(overpriced+nativeOverpriced);
            pooledNegative=checked(pooledNegative+nativeNegative);
            Console.WriteLine($"GA_PROVINCE_ECON07G2_GROUP workers={workers} owner={b.Source.Domain.Owner.Value} province={b.Source.Domain.Province.Value} domain={b.Source.Domain.Ordinal} item={b.Source.Commodity.Value} produced={b.ProducedMicro} unsold={b.UnsoldMicro} quotes={q.Length} zero_quotes={zero} native_self={localSelf} native_missing_quote={nativeMissing} native_higher_quote={nativeOverpriced} native_pooled_negative={nativeNegative} independent_residual={individual} locked_residual={joint}");
        }
        foreach(var group in candidate.Market.Supply.GroupBy(b=>b.Source.Commodity).OrderBy(g=>g.Key.Value))
            Console.WriteLine($"GA_PROVINCE_ECON07G2_COMMODITY workers={workers} item={group.Key.Value} produced={group.Aggregate(0UL,(sum,b)=>checked(sum+b.ProducedMicro))} unsold={group.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro))}");
        ulong total=candidate.Market.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.ProducedMicro));
        ulong unsold=blocked.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro));
        Assert.Equal(total,fine.SoldGoodsMicro);
        Assert.True(lockedResidualShort>=individualResidualShort);
        Assert.Equal(unsold,total-candidate.Market.Receipts.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
        Assert.Same(before,source.Current);
        Console.WriteLine($"GA_PROVINCE_ECON07G2_SUMMARY workers={workers} produced={total} unsold={unsold} blocked_groups={blocked.Length} no_zero_groups={noZero} no_zero_unsold={noZeroUnsold} native_self={self} native_missing_quote={missing} native_higher_quote={overpriced} native_pooled_negative={pooledNegative} native_pooled_negative_groups={pooledNegativeGroups} independent_residual_short_unsold={individualResidualShort} locked_residual_short_unsold={lockedResidualShort} native_us={nativeUs} native_full_sale=true simultaneous_feasibility=false");
    }
}
