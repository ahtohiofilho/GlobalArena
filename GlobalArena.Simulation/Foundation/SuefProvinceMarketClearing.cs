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
        ulong MaximumAdditionalGoodsMicro=ulong.MaxValue):FoundationPhysicalMarginalMarketDistributor.IQuantityBuyer;

    // Same universal marginal law and integer threshold allocation as
    // the native engine, applied once per aggregate source/commodity.
    // Routes are conservative planning quotes, not payable physical
    // receipts. No canonical treasury update or stock creation.
    internal static SuefProvinceMarketPlan Clear(ulong cycle,IEnumerable<SuefProvinceMarketSupply> supplies,
        IEnumerable<SuefProvinceMarketDemand> demands,IEnumerable<SuefProvinceMarketQuote> quotes,
        FoundationCommodityCargoConversionPolicy cargo,IReadOnlyDictionary<CivilizationId,uint> taxes)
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
        var allocations=new List<(SuefProvinceMarketQuote Quote,ulong Goods)>();
        var balances=new List<SuefProvinceMarketBalance>();
        BigInteger reference=new BigInteger(FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit)*Micro*2;
        foreach(var source in sources)
        {
            ulong mass=cargo.CargoMicro(source.Key.Commodity,Micro);
            ulong quantum=Micro/FoundationPhysicalMarginalMarketDistributor.Gcd(Micro,mass);
            if(source.ProducedMicro%quantum!=0UL)throw new ArgumentException("Unrepresentable source cargo.");
            uint tax=taxes[source.Key.Domain.Owner];
            var buyers=new List<Buyer>();
            foreach(var quote in bySource[source.Key].OrderBy(q=>q.Target.Province.Value).ThenBy(q=>q.Target.Ordinal))
            {
                ulong demand=poolByKey[quote.Target].DemandMicro;
                BigInteger cost=new BigInteger(mass)*(quote.PhysicalHalfMicro+quote.TariffHalfMicro);
                // Match the native conservative worst-final-supply screen.
                // It may omit profitable partial deliveries; it never
                // admits a negative estimated return at final price.
                var floor=FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                    new BigInteger(demand)*Micro*Micro/totalSupply[source.Key.Commodity]);
                if(floor*Micro*2*(Basis-tax)<cost*Basis)continue;
                buyers.Add(new(quote,demand,reference,cost,delivered[quote.Target],quantum));
            }
            if(buyers.Count==0)
            {
                // Explicit unallocated output for qualification; not a
                // warehouse, carried inventory or implicit local demand.
                balances.Add(new(source.Key,source.ProducedMicro,0UL));continue;
            }
            var shares=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,source.ProducedMicro);
            ulong sold=0UL;
            for(int i=0;i<shares.Length;i++)
            {
                ulong goods=checked(shares[i]*quantum);
                if(goods==0UL)continue;
                var quote=buyers[i].Quote;
                delivered[quote.Target]=checked(delivered[quote.Target]+goods);
                sold=checked(sold+goods);allocations.Add((quote,goods));
            }
            if(sold!=source.ProducedMicro)throw new InvalidOperationException("Aggregate lot not conserved.");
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
