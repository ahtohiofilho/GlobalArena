using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Physical side only: retain actual buyers for subsequent local settlement.
internal sealed record SuefProvincePoolMember(SuefProvincePricePoolKey Pool,
    CivilizationId Buyer,PhysicalTacticalTileId Tile,ulong DemandMicro);
internal sealed record SuefProvincePoolSite(SuefProvincePricePoolKey Pool,
    PhysicalTacticalTileId Tile,ulong DemandMicro);
internal sealed record SuefProvincePoolAccessQuote(SuefProvincePricePoolKey Pool,
    SuefProvinceLocalDomainKey Domain,ulong DemandMicro,BigInteger SinkPhysicalWeighted,BigInteger SinkTariffWeighted);

// A price pool is common to every admitted seller, not a seller's private
// demand copy. Partition actual demand sites by province and identical
// admitted-domain signatures: each seller sees either the whole pool
// within one connected local domain or none of it.
internal sealed class SuefProvinceSharedDemand
{
    internal ulong SourceCycle {get;}
    internal IReadOnlyList<SuefProvinceMarketDemand> Pools {get;}
    internal IReadOnlyList<SuefProvincePoolMember> Members {get;}
    private readonly ILookup<SuefProvinceLocalDomainKey,SuefProvincePoolSite> _access;
    internal IEnumerable<SuefProvincePoolSite> SitesFor(SuefProvinceLocalDomainKey key)=>_access[key];
    internal int AccessDomains=>_access.Count;

    private SuefProvinceSharedDemand(ulong cycle,SuefProvinceMarketDemand[] pools,
        SuefProvincePoolMember[] members,ILookup<SuefProvinceLocalDomainKey,SuefProvincePoolSite> access)
    {
        SourceCycle=cycle;Pools=Array.AsReadOnly(pools);Members=Array.AsReadOnly(members);_access=access;
    }

    internal static SuefProvinceSharedDemand Prepare(SuefProvinceLocalEconomy local)
    {
        ArgumentNullException.ThrowIfNull(local);
        var admissions=local.ReadDemandAdmissions();
        var sites=local.Domains.SelectMany(d=>local.SitesOf(d.Key)
            .Where(s=>s.DemandMicro>0UL).Select(s=>(Domain:d.Key,Site:s)))
            .GroupBy(p=>p.Site.Tile).OrderBy(g=>g.Key.FineStrategicCellId.Value);
        var ordinals=new Dictionary<StrategicCellId,int>();
        var signatures=new Dictionary<(StrategicCellId Province,string Signature),int>();
        var quantities=new Dictionary<SuefProvincePricePoolKey,ulong>();
        var members=new List<SuefProvincePoolMember>();
        var access=new List<(SuefProvinceLocalDomainKey Domain,SuefProvincePoolSite Site)>();
        foreach(var site in sites)
        {
            var domains=admissions[site.Key].OrderBy(d=>d.Owner.Value).ThenBy(d=>d.Ordinal).ToArray();
            if(domains.Length==0||domains.Select(d=>d.Owner).Distinct().Count()!=domains.Length||
                domains.Any(d=>d.Province!=domains[0].Province)||
                site.Any(p=>!domains.Contains(p.Domain)))
                throw new InvalidOperationException("Demand admission does not reconcile.");
            var province=domains[0].Province;
            // Opening-local signature; IDs do not escape into pool identity.
            var signature=string.Join(";",domains.Select(d=>FormattableString.Invariant($"{d.Owner.Value}:{d.Ordinal}")));
            var key=(province,signature);
            if(!signatures.TryGetValue(key,out int ordinal))
            {
                ordinal=checked(ordinals.GetValueOrDefault(province)+1);
                ordinals[province]=ordinal;signatures.Add(key,ordinal);
            }
            foreach(var item in site.GroupBy(p=>p.Site.Commodity).OrderBy(g=>g.Key.Value))
            {
                var pool=new SuefProvincePricePoolKey(province,ordinal,item.Key);
                ulong demand=0UL;
                foreach(var row in item.OrderBy(p=>p.Domain.Owner.Value))
                {
                    demand=checked(demand+row.Site.DemandMicro);
                    members.Add(new(pool,row.Domain.Owner,site.Key,row.Site.DemandMicro));
                }
                quantities[pool]=checked(quantities.GetValueOrDefault(pool)+demand);
                foreach(var domain in domains)access.Add((domain,new(pool,site.Key,demand)));
            }
        }
        var pools=quantities.OrderBy(p=>p.Key.Province.Value).ThenBy(p=>p.Key.Ordinal).ThenBy(p=>p.Key.Commodity.Value)
            .Select(p=>new SuefProvinceMarketDemand(p.Key,p.Value)).ToArray();
        var expected=local.Gross.Rows.Where(r=>r.DemandMicro>0UL).GroupBy(r=>(r.Key.Province,r.Key.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        var actual=pools.GroupBy(p=>(p.Key.Province,p.Key.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.DemandMicro)));
        if(expected.Count!=actual.Count||expected.Any(p=>actual.GetValueOrDefault(p.Key)!=p.Value))
            throw new InvalidOperationException("Shared pools lost or duplicated demand.");
        return new(local.Gross.SourceCycle,pools,members.ToArray(),access.ToLookup(p=>p.Domain,p=>p.Site));
    }
}
