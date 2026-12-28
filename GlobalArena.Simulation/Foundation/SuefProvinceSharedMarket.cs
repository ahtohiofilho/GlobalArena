using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceDirectGroundStep(PhysicalTacticalTileId From,PhysicalTacticalTileId To,
    PhysicalTacticalEdgeId Edge,ulong Rate,ulong Tariff,ulong Reference,CivilizationId? InfrastructureOwner);
internal sealed record SuefProvinceReceiptRoute(SuefProvinceLocalDomainKey Destination,SuefProvinceMixedRoute Route)
{
    internal SuefProvinceLocalDomainKey? PhysicalSource {get;init;}
    internal IReadOnlyList<SuefProvinceDirectGroundStep>? DirectGround {get;init;}
}
internal sealed record SuefProvinceSharedMarketPlan(SuefProvinceMarketPlan Market,int CoarseSearches,int AdmittedQuotes,
    IReadOnlyList<SuefProvinceReceiptRoute> ReceiptRoutes)
{
    internal int RegionalSearches {get;init;}
    internal int RegionalReceipts {get;init;}
}

// Outer compiler receives only consolidated quantities and already
// qualified seller-specific pool access. No physical graph or callbacks.
internal static class SuefProvinceSharedMarket
{
    internal static SuefProvinceSharedMarketPlan Clear(ulong cycle,
        IEnumerable<SuefProvinceGroundAccessQuote> supplyAccess,
        IEnumerable<SuefProvinceMarketDemand> demand,
        IEnumerable<SuefProvincePoolAccessQuote> poolAccess,
        SuefProvinceMixedNetwork network,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes,
        Action<IReadOnlyList<SuefProvinceMarketQuote>>? inspectQuotes=null,bool boundedCapacity=false,
        bool reserveLocal=false,IReadOnlyList<SuefProvinceMarketQuote>? nettedLocalQuotes=null,bool protectZeroCostCapacity=false)
    {
        var sellers=supplyAccess.Where(q=>q.ProducedMicro>0UL).OrderBy(q=>q.Domain.Owner.Value)
            .ThenBy(q=>q.Domain.Province.Value).ThenBy(q=>q.Domain.Ordinal).ThenBy(q=>q.Commodity.Value).ToArray();
        var pools=demand.ToArray();var poolByKey=pools.ToDictionary(p=>p.Key);
        var access=poolAccess.ToArray();
        if(sellers.Select(q=>(q.Domain,q.Commodity)).Distinct().Count()!=sellers.Length||
            sellers.Any(q=>q.SourcePhysicalWeighted.Sign<0||q.SourceTariffWeighted.Sign<0)||
            access.Select(q=>(q.Pool,q.Domain.Owner)).Distinct().Count()!=access.Length||
            access.Any(q=>!poolByKey.TryGetValue(q.Pool,out var p)||p.DemandMicro!=q.DemandMicro||
                q.DemandMicro==0UL||q.Domain.Province!=q.Pool.Province||
                q.SinkPhysicalWeighted.Sign<0||q.SinkTariffWeighted.Sign<0))
            throw new ArgumentException("Incomplete or duplicated shared pool admission.");
        var buyerIndex=access.ToLookup(q=>(q.Domain.Owner,q.Pool.Commodity));
        var quotes=new List<SuefProvinceMarketQuote>();
        var witnesses=new Dictionary<(SuefProvinceLocalDomainKey Source,SuefProvinceLocalDomainKey Destination),SuefProvinceMixedRoute>();
        var destinations=access.ToDictionary(q=>(q.Pool,q.Domain.Owner),q=>q.Domain);
        var internalQuotes=nettedLocalQuotes?.ToDictionary(q=>(q.Source,q.Target));
        int searches=0;
        static BigInteger Mean(BigInteger weighted,ulong quantity)=>(weighted+quantity-1)/quantity;
        foreach(var group in sellers.GroupBy(q=>q.Domain))
        {
            var targets=group.SelectMany(q=>buyerIndex[(q.Domain.Owner,q.Commodity)]).Select(q=>q.Domain).Distinct().ToArray();
            if(targets.Length==0)continue;
            var routes=network.FindRoutes(group.Key,targets);searches++;
            foreach(var (target,route) in routes)
                if(route is not null)witnesses.Add((group.Key,target),route);
            foreach(var source in group)
            foreach(var buyer in buyerIndex[(source.Domain.Owner,source.Commodity)])
            {
                var route=routes[buyer.Domain];if(route is null)continue;
                var original=new SuefProvinceMarketQuote(new(source.Domain,source.Commodity),buyer.Pool,
                    route.PhysicalHalfMicro+Mean(source.SourcePhysicalWeighted,source.ProducedMicro)+
                        Mean(buyer.SinkPhysicalWeighted,buyer.DemandMicro),
                    route.TariffHalfMicro+Mean(source.SourceTariffWeighted,source.ProducedMicro)+
                        Mean(buyer.SinkTariffWeighted,buyer.DemandMicro));
                if(internalQuotes is not null&&internalQuotes.Remove((original.Source,original.Target),out var replacement))
                {
                    if(buyer.Domain!=source.Domain||replacement.PhysicalHalfMicro.Sign<0||replacement.TariffHalfMicro.Sign<0||
                        replacement.PhysicalHalfMicro>original.PhysicalHalfMicro||replacement.TariffHalfMicro>original.TariffHalfMicro)
                        throw new ArgumentException("Invalid netted internal quote.");
                    quotes.Add(replacement);
                }
                else quotes.Add(original);
            }
        }
        if(internalQuotes is {Count:>0})throw new ArgumentException("Unused netted internal quote.");
        // Optional detached diagnostic only; the production caller retains
        // no extra quote matrix. No fine identities or callbacks to routing.
        inspectQuotes?.Invoke(quotes.AsReadOnly());
        if(reserveLocal&&!boundedCapacity)
            throw new ArgumentException("Local reservation is only available as a bounded-control experiment.");
        // Open competition is the default bounded candidate. The empty
        // reservation set selects the same native capacity and waterfilling
        // machinery, without privileging sellers in the receiving domain.
        // The older geographic reservation is retained only as a control.
        IReadOnlySet<(SuefProvinceSupplyKey Source,SuefProvincePricePoolKey Target)>? localFallbacks=null;
        if(boundedCapacity)
            localFallbacks=reserveLocal
                ?quotes.Where(q=>destinations[(q.Target,q.Source.Domain.Owner)]==q.Source.Domain)
                    .Select(q=>(q.Source,q.Target)).ToHashSet()
                :new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>();
        var plan=SuefProvinceMarketClearing.Clear(cycle,
            sellers.Select(q=>new SuefProvinceMarketSupply(new(q.Domain,q.Commodity),q.ProducedMicro)),
            pools,quotes,cargo,taxes,localFallbacks,protectZeroCostCapacity);
        // Only successful receipt routes survive compilation. Multiple
        // items may reference the same coarse path; never search again.
        var receiptRoutes=plan.Receipts.Select(r=>
        {
            var target=destinations[(r.Target,r.Source.Domain.Owner)];
            return new SuefProvinceReceiptRoute(target,witnesses[(r.Source.Domain,target)]);
        }).ToArray();
        return new(plan,searches,quotes.Count,Array.AsReadOnly(receiptRoutes));
    }
}
