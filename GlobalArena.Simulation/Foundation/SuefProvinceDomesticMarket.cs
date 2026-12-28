using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceDomesticMembership(SuefProvincePricePoolKey Pool,SuefProvinceLocalDomainKey Domain);
internal sealed record SuefProvinceDomesticPlan(SuefProvinceMarketPlan Market,int CoarseSearches,int AdmittedQuotes,
    IReadOnlyList<SuefProvinceDomesticMembership> Membership);

// First end-to-end coarse qualification. Only same-owner admission is
// compiled here, because the current representative graph is seller-scoped.
// The pure clearing engine itself has no same-owner or owner-price rule.
internal static class SuefProvinceDomesticMarket
{
    internal static SuefProvinceDomesticPlan Clear(ulong cycle,IEnumerable<SuefProvinceGroundAccessQuote> access,
        SuefProvinceMixedNetwork network,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlyDictionary<CivilizationId,uint> taxes)
    {
        var rows=access.OrderBy(q=>q.Domain.Province.Value).ThenBy(q=>q.Domain.Owner.Value)
            .ThenBy(q=>q.Domain.Ordinal).ThenBy(q=>q.Commodity.Value).ToArray();
        if(rows.Select(q=>(q.Domain,q.Commodity)).Distinct().Count()!=rows.Length||
            rows.Any(q=>q.ProducedMicro==0UL&&q.DemandMicro==0UL||
                q.SourcePhysicalWeighted.Sign<0||q.SourceTariffWeighted.Sign<0||
                q.SinkPhysicalWeighted.Sign<0||q.SinkTariffWeighted.Sign<0))
            throw new ArgumentException("Invalid aggregate access quantities.");
        // Explicit provisional pools per connected admitted domain. Do not
        // treat these owner-scoped pools as the canonical price partition.
        var ordinals=rows.Select(q=>q.Domain).Distinct().GroupBy(d=>d.Province)
            .SelectMany(g=>g.Select((d,i)=>(Domain:d,Ordinal:i+1))).ToDictionary(p=>p.Domain,p=>p.Ordinal);
        SuefProvincePricePoolKey Pool(SuefProvinceGroundAccessQuote q)=>new(q.Domain.Province,ordinals[q.Domain],q.Commodity);
        var buyers=rows.Where(q=>q.DemandMicro>0UL).ToArray();
        var sellers=rows.Where(q=>q.ProducedMicro>0UL).ToArray();
        var buyerIndex=buyers.ToLookup(q=>(q.Domain.Owner,q.Commodity));
        var quotes=new List<SuefProvinceMarketQuote>();
        int searches=0;
        // Quote in whole cargo half-money-micro. Round upward once per
        // component of the planning signal, never round shipped mass.
        static BigInteger Mean(BigInteger weighted,ulong quantity)=>(weighted+quantity-1)/quantity;
        foreach(var group in sellers.GroupBy(q=>q.Domain))
        {
            var targets=group.SelectMany(q=>buyerIndex[(q.Domain.Owner,q.Commodity)])
                .Select(q=>q.Domain).Distinct().ToArray();
            if(targets.Length==0)continue;
            var routes=network.FindRoutes(group.Key,targets);
            searches++;
            foreach(var source in group)
            foreach(var buyer in buyerIndex[(source.Domain.Owner,source.Commodity)])
            {
                var route=routes[buyer.Domain];
                if(route is null)continue;
                quotes.Add(new(new(source.Domain,source.Commodity),Pool(buyer),
                    route.PhysicalHalfMicro+Mean(source.SourcePhysicalWeighted,source.ProducedMicro)+
                        Mean(buyer.SinkPhysicalWeighted,buyer.DemandMicro),
                    route.TariffHalfMicro+Mean(source.SourceTariffWeighted,source.ProducedMicro)+
                        Mean(buyer.SinkTariffWeighted,buyer.DemandMicro)));
            }
        }
        var plan=SuefProvinceMarketClearing.Clear(cycle,
            sellers.Select(q=>new SuefProvinceMarketSupply(new(q.Domain,q.Commodity),q.ProducedMicro)),
            buyers.Select(q=>new SuefProvinceMarketDemand(Pool(q),q.DemandMicro)),quotes,cargo,taxes);
        return new(plan,searches,quotes.Count,Array.AsReadOnly(buyers.Select(q=>new SuefProvinceDomesticMembership(Pool(q),q.Domain)).ToArray()));
    }
}
