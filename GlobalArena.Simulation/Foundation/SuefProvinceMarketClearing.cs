using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Price pools are explicit geographical market scopes, not civilization
// identities. The local compiler decides membership and route admission.
// The clearing engine cannot inspect a tile, a worker or a physical graph.
internal readonly record struct SuefProvinceSupplyKey(SuefProvinceLocalDomainKey Domain,CommodityId Commodity);
internal readonly record struct SuefProvincePricePoolKey(StrategicCellId Province,int Ordinal,CommodityId Commodity);
internal sealed record SuefProvinceMarketSupply(SuefProvinceSupplyKey Key,ulong ProducedMicro);
internal sealed record SuefProvinceMarketDemand(SuefProvincePricePoolKey Key,ulong DemandMicro);
internal sealed record SuefProvinceMarketQuote(SuefProvinceSupplyKey Source,SuefProvincePricePoolKey Target,
    BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro);
internal sealed record SuefProvinceMarketReceipt(SuefProvinceSupplyKey Source,SuefProvincePricePoolKey Target,
    ulong GoodsMicro,ulong CargoMicro,ulong PriceMicro,BigInteger GrossScaled,BigInteger FreightScaled,
    BigInteger TollScaled,BigInteger TaxScaled,BigInteger NetScaled);
internal sealed record SuefProvinceMarketBalance(SuefProvinceSupplyKey Source,ulong ProducedMicro,ulong SoldMicro)
{
    internal ulong UnsoldMicro=>ProducedMicro-SoldMicro;
}
internal sealed record SuefProvinceMarketPrice(SuefProvincePricePoolKey Pool,ulong DemandMicro,ulong ReceivedMicro,ulong? PriceMicro);
internal sealed record SuefProvinceMarketPlan(ulong SourceCycle,IReadOnlyList<SuefProvinceMarketBalance> Supply,
    IReadOnlyList<SuefProvinceMarketPrice> Prices,IReadOnlyList<SuefProvinceMarketReceipt> Receipts);

internal static class SuefProvinceMarketClearing
{
    private const ulong Micro=1_000_000UL;
    private const uint Basis=10_000U;
    private sealed record Buyer(SuefProvinceMarketQuote Quote,ulong DemandMicro,BigInteger BaseQuoteScaled,
        BigInteger CostScaled,ulong PreviousGoodsMicro,ulong CargoQuantum,
        ulong MaximumAdditionalGoodsMicro=ulong.MaxValue,ulong SafeCapacity=ulong.MaxValue):FoundationPhysicalMarginalMarketDistributor.IQuantityBuyer;

    // Same universal marginal law and integer threshold allocation as
    // the native engine, applied once per aggregate source/commodity.
    // Routes are conservative planning quotes, not payable physical
    // receipts. No canonical treasury update or stock creation.
    internal static SuefProvinceMarketPlan Clear(ulong cycle,IEnumerable<SuefProvinceMarketSupply> supplies,
        IEnumerable<SuefProvinceMarketDemand> demands,IEnumerable<SuefProvinceMarketQuote> quotes,
        FoundationCommodityCargoConversionPolicy cargo,IReadOnlyDictionary<CivilizationId,uint> taxes,
        IReadOnlySet<(SuefProvinceSupplyKey Source,SuefProvincePricePoolKey Target)>? localFallbacks=null,
        bool protectZeroCostCapacity=false,bool eagerCapacityReference=false)
    {
        if(cycle==0UL)throw new ArgumentOutOfRangeException(nameof(cycle));
        var sources=supplies.OrderBy(s=>s.Key.Domain.Owner.Value).ThenBy(s=>s.Key.Domain.Province.Value)
            .ThenBy(s=>s.Key.Domain.Ordinal).ThenBy(s=>s.Key.Commodity.Value).ToArray();
        var pools=demands.OrderBy(d=>d.Key.Province.Value).ThenBy(d=>d.Key.Ordinal)
            .ThenBy(d=>d.Key.Commodity.Value).ToArray();
        var sourceByKey=sources.ToDictionary(s=>s.Key);var poolByKey=pools.ToDictionary(d=>d.Key);
        var catalogue=cargo.Commodities.ToHashSet();
        if(sources.Any(s=>s.ProducedMicro==0UL||!s.Key.Domain.Owner.IsValid||!s.Key.Domain.Province.IsValid||
            s.Key.Domain.Ordinal<=0||!catalogue.Contains(s.Key.Commodity)||!taxes.ContainsKey(s.Key.Domain.Owner))||
            pools.Any(d=>d.DemandMicro==0UL||!d.Key.Province.IsValid||d.Key.Ordinal<=0||!catalogue.Contains(d.Key.Commodity))||
            taxes.Any(p=>!p.Key.IsValid||p.Value>Basis))
            throw new ArgumentException("Invalid provincial opening.");
        var routes=quotes.ToArray();
        if(routes.Any(q=>!sourceByKey.ContainsKey(q.Source)||!poolByKey.ContainsKey(q.Target)||
            q.Source.Commodity!=q.Target.Commodity||q.PhysicalHalfMicro.Sign<0||q.TariffHalfMicro.Sign<0)||
            routes.Select(q=>(q.Source,q.Target)).Distinct().Count()!=routes.Length)
            throw new ArgumentException("Invalid or duplicate admitted market quote.");
        var bySource=routes.ToLookup(q=>q.Source);
        var totalSupply=sources.GroupBy(s=>s.Key.Commodity).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,s)=>checked(sum+s.ProducedMicro)));
        var delivered=pools.ToDictionary(p=>p.Key,_=>0UL);
        // A non-null local fallback set selects bounded-capacity clearing.
        // The old global screen remains a control, not the target law.
        bool bounded=localFallbacks is not null;
        if(protectZeroCostCapacity&&(!bounded||localFallbacks!.Count!=0))
            throw new ArgumentException("Zero-cost feasibility guard requires open bounded clearing.");
        // The eager all-pairs capacity table is retained only as an
        // independent diagnostic reference. Normal clearing computes
        // each cap as its source is processed, and retains only the
        // eligible buyer's cap until the lot's allocations are locked.
        var caps=eagerCapacityReference&&bounded?
            new Dictionary<(SuefProvinceSupplyKey,SuefProvincePricePoolKey),ulong>():null;
        ulong Capacity(SuefProvinceMarketQuote q,ulong demand,BigInteger cost,uint tax)
            =>caps is null?FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(demand,cost,tax,2U):
                caps[(q.Source,q.Target)];
        ulong ReservationCapacity(SuefProvinceMarketQuote q)
            =>Capacity(q,poolByKey[q.Target].DemandMicro,new BigInteger(cargo.CargoMicro(q.Source.Commodity,Micro))*
                (q.PhysicalHalfMicro+q.TariffHalfMicro),taxes[q.Source.Domain.Owner]);
        var locked=new Dictionary<SuefProvincePricePoolKey,ulong>();
        var reserved=new Dictionary<SuefProvincePricePoolKey,ulong>();
        var protection=new Dictionary<SuefProvincePricePoolKey,SortedDictionary<ulong,int>>();
        var reservations=new Dictionary<SuefProvinceSupplyKey,(SuefProvincePricePoolKey Pool,ulong Goods,ulong Cap)>();
        ulong Protected(SuefProvincePricePoolKey key)=>protection.TryGetValue(key,out var book)&&book.Count>0
            ?book.First().Key:ulong.MaxValue;
        if(bounded)
        {
            if(caps is not null)
                foreach(var q in routes)
                    caps.Add((q.Source,q.Target),FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                        poolByKey[q.Target].DemandMicro,new BigInteger(cargo.CargoMicro(q.Source.Commodity,Micro))*
                        (q.PhysicalHalfMicro+q.TariffHalfMicro),taxes[q.Source.Domain.Owner],2U));
            if(localFallbacks!.Any(p=>p.Source.Domain.Province!=p.Target.Province||
                !(caps?.ContainsKey(p)??bySource[p.Source].Any(q=>q.Target==p.Target))))
                throw new ArgumentException("Local reservation requires an admitted same-domain offer.");
            // Historical geographic reservation remains a control only.
            // The zero-cost guard instead follows native localRemaining:
            // do not let a positive-cost sale lock a shared price pool
            // below the pending production with a proven zero-cost outlet.
            // Eligibility depends on the physical quote, not geography or
            // owner. No destination assignment or preferred price is made.
            // One zero-cost witness per source, released before clearing it.
            foreach(var source in sources)
            {
                var choices=bySource[source.Key].Where(q=>protectZeroCostCapacity?
                        q.PhysicalHalfMicro.IsZero&&q.TariffHalfMicro.IsZero:
                        localFallbacks!.Contains((q.Source,q.Target)))
                    .Select(q=>(Quote:q,Cap:ReservationCapacity(q)))
                    .Select(q=>(q.Quote,q.Cap,
                        Free:FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                            Math.Min(q.Cap,Protected(q.Quote.Target)),0UL,reserved.GetValueOrDefault(q.Quote.Target))))
                    .Where(q=>q.Free>=source.ProducedMicro)
                    .OrderByDescending(q=>q.Free).ThenBy(q=>q.Quote.Target.Province.Value)
                    .ThenBy(q=>q.Quote.Target.Ordinal).ToArray();
                if(choices.Length==0)continue;
                var choice=choices[0];var pool=choice.Quote.Target;
                reserved[pool]=checked(reserved.GetValueOrDefault(pool)+source.ProducedMicro);
                if(!protection.TryGetValue(pool,out var book))protection.Add(pool,book=new());
                book[choice.Cap]=checked(book.GetValueOrDefault(choice.Cap)+1);
                reservations.Add(source.Key,(pool,source.ProducedMicro,choice.Cap));
            }
        }
        var allocations=new List<(SuefProvinceMarketQuote Quote,ulong Goods)>();
        var balances=new List<SuefProvinceMarketBalance>();
        BigInteger reference=new BigInteger(FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit)*Micro*2;
        foreach(var source in sources)
        {
            ulong mass=cargo.CargoMicro(source.Key.Commodity,Micro);
            ulong quantum=Micro/FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,mass);
            if(source.ProducedMicro%quantum!=0UL)throw new ArgumentException("Unrepresentable source cargo.");
            uint tax=taxes[source.Key.Domain.Owner];
            if(reservations.TryGetValue(source.Key,out var reservation))
            {
                reserved[reservation.Pool]-=reservation.Goods;
                var book=protection[reservation.Pool];
                if(book[reservation.Cap]==1)book.Remove(reservation.Cap);
                else book[reservation.Cap]--;
            }
            var buyers=new List<Buyer>();
            ulong eligibleQuantity=0;
            foreach(var quote in bySource[source.Key].OrderBy(q=>q.Target.Province.Value).ThenBy(q=>q.Target.Ordinal))
            {
                ulong demand=poolByKey[quote.Target].DemandMicro;
                BigInteger cost=new BigInteger(mass)*(quote.PhysicalHalfMicro+quote.TariffHalfMicro);
                ulong additional=ulong.MaxValue,safeCapacity=ulong.MaxValue;
                if(bounded)
                {
                    safeCapacity=Capacity(quote,demand,cost,tax);
                    ulong cap=Math.Min(safeCapacity,Math.Min(
                        locked.GetValueOrDefault(quote.Target,ulong.MaxValue),Protected(quote.Target)));
                    additional=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                        cap,delivered[quote.Target],reserved.GetValueOrDefault(quote.Target));
                    additional-=additional%quantum;
                    if(additional==0)continue;
                    eligibleQuantity+=Math.Min(additional,source.ProducedMicro-eligibleQuantity);
                }
                else
                {
                    // Historical conservative control: the entire planet's
                    // supply could arrive here. Active native SUEF instead
                    // uses a destination capacity and local reservations.
                    var floor=FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                        new BigInteger(demand)*Micro*Micro/totalSupply[source.Key.Commodity]);
                    if(floor*Micro*2*(Basis-tax)<cost*Basis)continue;
                }
                buyers.Add(new(quote,demand,reference,cost,delivered[quote.Target],quantum,additional,safeCapacity));
            }
            if(buyers.Count==0)
            {
                // Explicit unallocated output for qualification; not a
                // warehouse, carried inventory or implicit local demand.
                balances.Add(new(source.Key,source.ProducedMicro,0UL));continue;
            }
            ulong quantity=bounded?eligibleQuantity:source.ProducedMicro;
            if(quantity==0){balances.Add(new(source.Key,source.ProducedMicro,0UL));continue;}
            var shares=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,quantity);
            ulong sold=0UL;
            for(int i=0;i<shares.Length;i++)
            {
                ulong goods=checked(shares[i]*quantum);
                if(goods==0UL)continue;
                var quote=buyers[i].Quote;
                delivered[quote.Target]=checked(delivered[quote.Target]+goods);
                if(bounded)
                {
                    ulong cap=Math.Min(buyers[i].SafeCapacity,locked.GetValueOrDefault(quote.Target,ulong.MaxValue));
                    locked[quote.Target]=cap;
                    ulong effective=Math.Min(cap,Protected(quote.Target));
                    if(delivered[quote.Target]>effective||reserved.GetValueOrDefault(quote.Target)>effective-delivered[quote.Target])
                        throw new InvalidOperationException("Bounded provincial destination exceeded its protected capacity.");
                }
                sold=checked(sold+goods);allocations.Add((quote,goods));
            }
            if(sold!=quantity)throw new InvalidOperationException("Aggregate lot not conserved.");
            // Explicit remainder is not accepted settlement or inventory.
            // The financial gate remains strict about full production sale.
            balances.Add(new(source.Key,source.ProducedMicro,sold));
        }
        var prices=pools.Select(p=>new SuefProvinceMarketPrice(p.Key,p.DemandMicro,delivered[p.Key],
            delivered[p.Key]==0UL?null:checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                new BigInteger(p.DemandMicro)*Micro*Micro/delivered[p.Key])))).ToArray();
        var byPrice=prices.ToDictionary(p=>p.Pool);
        var receipts=allocations.Select(a=>
        {
            var q=a.Quote;ulong price=byPrice[q.Target].PriceMicro!.Value;
            ulong mass=cargo.CargoMicro(q.Source.Commodity,a.Goods);
            BigInteger gross=new BigInteger(a.Goods)*price*Basis;
            BigInteger freight=new BigInteger(mass)*q.PhysicalHalfMicro*(Basis/2U);
            BigInteger toll=new BigInteger(mass)*q.TariffHalfMicro*(Basis/2U);
            BigInteger tax=new BigInteger(a.Goods)*price*taxes[q.Source.Domain.Owner];
            BigInteger net=gross-freight-toll-tax;
            if(net.Sign<0)throw new InvalidOperationException("Negative estimated seller return.");
            return new SuefProvinceMarketReceipt(q.Source,q.Target,a.Goods,mass,price,gross,freight,toll,tax,net);
        }).ToArray();
        return new(cycle,balances.AsReadOnly(),Array.AsReadOnly(prices),Array.AsReadOnly(receipts));
    }
}
