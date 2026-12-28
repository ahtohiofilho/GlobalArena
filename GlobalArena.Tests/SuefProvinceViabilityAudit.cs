using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

// Isolate the causes of the blocked groups without changing trade or
// treating independent capacity bounds as jointly feasible allocations.
internal static class SuefProvinceViabilityAudit
{
    internal static void Read(int workers,SuefProvinceLocalEconomy local,SuefProvinceSharedDemand shared,
        SuefProvinceGroundCorridors graph,SuefProvinceMarketPlan plan,IReadOnlyList<SuefProvinceMarketQuote> quotes,
        FoundationRiverShadowArm fine,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes)
    {
        const ulong Micro=1_000_000UL;
        var totals=plan.Supply.GroupBy(b=>b.Source.Commodity).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,b)=>checked(sum+b.ProducedMicro)));
        var prices=plan.Prices.ToDictionary(p=>p.Pool);
        var bySource=quotes.ToLookup(q=>q.Source);
        var access=graph.PoolAccess.ToDictionary(q=>(q.Pool,q.Domain.Owner),q=>q.Domain);
        var members=shared.Members.ToDictionary(m=>(m.Tile,m.Buyer,m.Pool.Commodity),m=>m.Pool);
        var native=fine.Sales.ToLookup(s=>new SuefProvinceSupplyKey(local.DomainOf(s.Seller,s.Source),s.Commodity));
        var quoteIndex=quotes.ToDictionary(q=>(q.Source,q.Target));
        var reasons=new Dictionary<string,(int Groups,ulong Goods)>();
        ulong blockedGoods=0,localNettedGlobal=0,baselineBounded=0,nettedBounded=0,nativeLocal=0,
            nativeMissingQuote=0,nativePricierQuote=0,allNettedGlobal=0;
        int blockedGroups=0,nettedQuotes=0;
        foreach(var b in plan.Supply.Where(b=>b.UnsoldMicro>0))
        {
            Assert.Equal(0UL,b.SoldMicro); // current baseline is all-or-nothing per lot
            blockedGroups++;blockedGoods=checked(blockedGoods+b.UnsoldMicro);
            ulong mass=cargo.CargoMicro(b.Source.Commodity,Micro);
            ulong quantum=Micro/FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,mass);
            uint tax=taxes[b.Source.Domain.Owner];
            ulong Cap(SuefProvinceMarketQuote q)=>FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                prices[q.Target].DemandMicro,new BigInteger(mass)*(q.PhysicalHalfMicro+q.TariffHalfMicro),tax,2U);
            BigInteger Residual(SuefProvinceMarketQuote q)
            {
                ulong cap=Cap(q),delivered=prices[q.Target].ReceivedMicro;
                ulong remaining=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(cap,delivered,0UL);
                return new BigInteger(remaining/quantum)*quantum;
            }
            var original=bySource[b.Source].ToArray();
            Assert.All(original,q=>Assert.True(Cap(q)<totals[b.Source.Commodity]));
            var adjusted=original.Select(q=>
            {
                if(access[(q.Target,b.Source.Domain.Owner)]!=b.Source.Domain)return q;
                var result=graph.ReadNettedLocalQuote(local,shared,q);
                if(result!=q)nettedQuotes++;
                return result;
            }).ToArray();
            bool safe=adjusted.Any(q=>Cap(q)>=totals[b.Source.Commodity]);
            BigInteger before=original.Aggregate(BigInteger.Zero,(sum,q)=>sum+Residual(q));
            BigInteger after=adjusted.Aggregate(BigInteger.Zero,(sum,q)=>sum+Residual(q));
            Assert.True(after>=before);
            if(safe)allNettedGlobal=checked(allNettedGlobal+b.UnsoldMicro);
            if(safe&&adjusted.Any(q=>access[(q.Target,b.Source.Domain.Owner)]==b.Source.Domain&&Cap(q)>=totals[b.Source.Commodity]))
                localNettedGlobal=checked(localNettedGlobal+b.UnsoldMicro);
            if(before>=b.UnsoldMicro)baselineBounded=checked(baselineBounded+b.UnsoldMicro);
            if(after>=b.UnsoldMicro)nettedBounded=checked(nettedBounded+b.UnsoldMicro);
            string reason=original.Length==0?"no_quote":safe?"local_cancellation_restores_global_bound":
                before>=b.UnsoldMicro?"bounded_capacity_original_cost":
                after>=b.UnsoldMicro?"bounded_capacity_netted_local_cost":"residual_capacity_shortfall";
            var old=reasons.GetValueOrDefault(reason);
            reasons[reason]=(old.Groups+1,checked(old.Goods+b.UnsoldMicro));

            var nativeSales=native[b.Source].ToArray();
            Assert.Equal(b.ProducedMicro,nativeSales.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
            ulong self=nativeSales.Where(s=>s.Source==s.Destination).Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            nativeLocal=checked(nativeLocal+self);
            ulong missing=0,pricier=0;
            // Match native sales by the same opaque source/pool. A higher
            // representative rate is diagnostic, not a paired route proof.
            foreach(var group in nativeSales.GroupBy(s=>members[(s.Destination,s.Buyer,s.Commodity)]))
            {
                ulong goods=group.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
                if(!quoteIndex.TryGetValue((b.Source,group.Key),out var quote))
                {missing=checked(missing+goods);continue;}
                BigInteger actual=group.Aggregate(BigInteger.Zero,(sum,s)=>sum+
                    s.ExactAutonomyRoute!.Cost.Exact*s.GoodsMicro);
                if((quote.PhysicalHalfMicro+quote.TariffHalfMicro)*goods>actual)
                    pricier=checked(pricier+goods);
            }
            nativeMissingQuote=checked(nativeMissingQuote+missing);
            nativePricierQuote=checked(nativePricierQuote+pricier);
            Console.WriteLine($"GA_PROVINCE_ECON07E2_GROUP workers={workers} owner={b.Source.Domain.Owner.Value} province={b.Source.Domain.Province.Value} domain={b.Source.Domain.Ordinal} commodity={b.Source.Commodity.Value} unsold={b.UnsoldMicro} quotes={original.Length} local_quotes={adjusted.Count(q=>access[(q.Target,b.Source.Domain.Owner)]==b.Source.Domain)} bounded_residual={before} netted_residual={after} native_self={self} native_missing_quote={missing} native_pricier_quote={pricier} reason={reason}");
        }
        Assert.Equal(plan.Supply.Aggregate(0UL,(sum,b)=>checked(sum+b.UnsoldMicro)),blockedGoods);
        Assert.Equal(blockedGoods,reasons.Values.Aggregate(0UL,(sum,r)=>checked(sum+r.Goods)));
        foreach(var row in reasons.OrderBy(p=>p.Key))
            Console.WriteLine($"GA_PROVINCE_ECON07E2_REASON workers={workers} reason={row.Key} groups={row.Value.Groups} goods={row.Value.Goods}");
        Console.WriteLine($"GA_PROVINCE_ECON07E2_SUMMARY workers={workers} blocked_groups={blockedGroups} blocked_goods={blockedGoods} netted_quotes={nettedQuotes} local_netted_global={localNettedGlobal} any_netted_global={allNettedGlobal} original_bounded_isolated={baselineBounded} netted_bounded_isolated={nettedBounded} native_same_tile={nativeLocal} native_missing_quote={nativeMissingQuote} native_pricier_quote={nativePricierQuote} simultaneous_feasibility=false");
    }
}
