using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Physical-side ground admission only, not an external route or market.
// Both directions must already be admitted by the native ground provider.
internal readonly record struct SuefProvinceGroundConnection(PhysicalTacticalTileId A,PhysicalTacticalTileId B);
internal sealed record SuefProvinceGroundAdmission(CivilizationId Owner,
    IReadOnlyList<PhysicalTacticalTileId> Land,IReadOnlyList<SuefProvinceGroundConnection> Links)
{
    internal static SuefProvinceGroundAdmission From(SuefFrozenLandFreight land)
    {
        var nodes=land.KnownLand.ToDictionary(t=>t.FineStrategicCellId.Value);
        return new(land.Seller,land.KnownLand,Array.AsReadOnly(land.MixedGroundLinks.Select(l=>
            new SuefProvinceGroundConnection(nodes[l.A.Ordinal],nodes[l.B.Ordinal])).ToArray()));
    }
}

// Opaque ordinal is local to this owner's province and this opening.
// It is NOT a fine cell ID, persistent market identity or a price pool.
internal readonly record struct SuefProvinceLocalDomainKey(StrategicCellId Province,CivilizationId Owner,int Ordinal);
internal sealed record SuefProvinceLocalQuantity(CommodityId Commodity,ulong ProducedMicro,ulong DemandMicro);
// Private physical-side quantity rows, grouped by owner, tile and item.
internal sealed record SuefProvinceLocalSite(PhysicalTacticalTileId Tile,CommodityId Commodity,ulong ProducedMicro,ulong DemandMicro);
internal sealed record SuefProvinceLocalDomain(SuefProvinceLocalDomainKey Key,int GroundNodes,
    int InternalLinks,int BorderContacts,IReadOnlyList<SuefProvinceLocalQuantity> Quantities);

// One internal preparation pass, with no global route search and no market
// close. Ground connectivity is a necessary access condition, NOT proof of
// profitable trade, capacity, aquatic admission or a common price.
// A different owner may see a different component layout in the same region.
internal sealed class SuefProvinceLocalEconomy
{
    private readonly IReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),SuefProvinceLocalDomainKey> _membership;
    // Gross requested consumption at the universal unit reference price;
    // not actual expenditure, deliveries, or a sum of cargo capacities.
    private readonly IReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),ulong> _demandAt;
    private readonly IReadOnlyDictionary<SuefProvinceLocalDomainKey,IReadOnlyList<SuefProvinceLocalSite>> _sites;
    internal SuefProvinceEconomicOpening Gross {get;}
    internal bool SiteRefined {get;}
    private readonly Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId> _economicAnchors;
    internal bool TryEconomicAnchor(SuefProvinceLocalDomainKey key,out PhysicalTacticalTileId tile)=>_economicAnchors.TryGetValue(key,out tile);
    internal IReadOnlyList<SuefProvinceLocalDomain> Domains {get;}

    private SuefProvinceLocalEconomy(SuefProvinceEconomicOpening gross,
        SuefProvinceLocalDomain[] domains,
        Dictionary<(CivilizationId,PhysicalTacticalTileId),SuefProvinceLocalDomainKey> membership,
        Dictionary<(CivilizationId,PhysicalTacticalTileId),ulong> demandAt,
        Dictionary<SuefProvinceLocalDomainKey,IReadOnlyList<SuefProvinceLocalSite>> sites,bool siteRefined,
        Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId> economicAnchors)
    {
        Gross=gross;Domains=Array.AsReadOnly(domains);SiteRefined=siteRefined;_economicAnchors=economicAnchors;
        _sites=new System.Collections.ObjectModel.ReadOnlyDictionary<SuefProvinceLocalDomainKey,IReadOnlyList<SuefProvinceLocalSite>>(sites);
        _demandAt=new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),ulong>(demandAt);
        _membership=new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),SuefProvinceLocalDomainKey>(membership);
    }

    // Only internal physical preparation/settlement can use this lookup.
    internal SuefProvinceLocalDomainKey DomainOf(CivilizationId owner,PhysicalTacticalTileId tile)
        =>_membership.TryGetValue((owner,tile),out var key)?key:
            throw new InvalidOperationException("Economic tile is outside the owner's admitted ground.");

    // Internal anchor selection, not part of the external market payload.
    internal ulong ReferenceDemandAt(CivilizationId owner,PhysicalTacticalTileId tile)
    {
        _=DomainOf(owner,tile);
        return _demandAt.GetValueOrDefault((owner,tile));
    }

    internal IReadOnlyList<SuefProvinceLocalSite> SitesOf(SuefProvinceLocalDomainKey key)
        =>_sites.TryGetValue(key,out var sites)?sites:Array.Empty<SuefProvinceLocalSite>();

    // Reverse admission index for actual demand sites only. One scan of
    // the existing local inventory, not a seller/worker route matrix.
    internal ILookup<PhysicalTacticalTileId,SuefProvinceLocalDomainKey> ReadDemandAdmissions()
    {
        var sites=_demandAt.Keys.Select(k=>k.Item2).ToHashSet();
        return _membership.Where(p=>sites.Contains(p.Key.Item2)).ToLookup(p=>p.Key.Item2,p=>p.Value);
    }

    private sealed class Bucket
    {
        internal int Nodes,Links,Border;
        internal Dictionary<CommodityId,(ulong Produced,ulong Demand)> Goods=new();
        internal Dictionary<(PhysicalTacticalTileId Tile,CommodityId Item),(ulong Produced,ulong Demand)> Sites=new();
    }

    internal static SuefProvinceLocalEconomy Prepare(ulong cycle,FoundationPhysicalCommodityMarketInputs market,
        Func<PhysicalTacticalTileId,StrategicCellId> provinceOf,IEnumerable<SuefProvinceGroundAdmission> admissions,
        bool refineEconomicSites=false)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(provinceOf);
        ArgumentNullException.ThrowIfNull(admissions);
        var scopes=admissions.OrderBy(a=>a.Owner.Value).ToArray();
        if(scopes.Any(a=>!a.Owner.IsValid)||scopes.Select(a=>a.Owner).Distinct().Count()!=scopes.Length)
            throw new ArgumentException("Require one admitted ground inventory per owner.");
        var provinces=new Dictionary<PhysicalTacticalTileId,StrategicCellId>();
        StrategicCellId Province(PhysicalTacticalTileId tile)
        {
            if(!provinces.TryGetValue(tile,out var value))
            {
                if(!tile.IsValid)throw new ArgumentException("Invalid ground tile.");
                value=provinceOf(tile);
                if(!value.IsValid)throw new ArgumentException("Missing province.");
                provinces.Add(tile,value);
            }
            return value;
        }
        var gross=SuefProvinceEconomicOpeningProjector.Project(cycle,market,Province);
        var membership=new Dictionary<(CivilizationId,PhysicalTacticalTileId),SuefProvinceLocalDomainKey>();
        var buckets=new Dictionary<SuefProvinceLocalDomainKey,Bucket>();
        var demandAt=new Dictionary<(CivilizationId,PhysicalTacticalTileId),ulong>();
        // Shared physical seeds, irrespective of seller ownership. No
        // artificial province identifiers and no new right of admission.
        var economicSites=refineEconomicSites?market.SupplyLots.Where(l=>l.CapacityMicroPerTurn>0UL).Select(l=>l.Tile)
            .Concat(market.DemandByCivilization.Where(d=>d.DemandMicro>0UL).Select(d=>d.Tile)).ToHashSet():
            new HashSet<PhysicalTacticalTileId>();
        var economicAnchors=new Dictionary<SuefProvinceLocalDomainKey,PhysicalTacticalTileId>();
        foreach(var scope in scopes)
        {
            var nodes=scope.Land.OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
            if(nodes.Distinct().Count()!=nodes.Length||nodes.Any(t=>!t.IsValid)||
                nodes.Select(t=>t.FineGoldbergParameters).Distinct().Count()>1)
                throw new ArgumentException("Require unique admitted nodes from one physical topology.");
            var index=nodes.Select((t,i)=>(t,i)).ToDictionary(p=>p.t,p=>p.i);
            var regions=nodes.Select(Province).ToArray();
            var parent=Enumerable.Range(0,nodes.Length).ToArray();
            var size=Enumerable.Repeat(1,nodes.Length).ToArray();
            int Root(int i)
            {
                while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}
                return i;
            }
            var edges=new HashSet<(int A,int B)>();
            foreach(var link in scope.Links)
            {
                if(!index.TryGetValue(link.A,out int a)||!index.TryGetValue(link.B,out int b)||a==b||
                    !edges.Add((Math.Min(a,b),Math.Max(a,b))))
                    throw new ArgumentException("Require unique real admitted ground connections.");
            }
            // Deterministic multi-source flood within each actual
            // province and admitted graph. Each active site has its
            // own catchment; passive transit cells stay consolidated.
            var catchment=Enumerable.Repeat(-1,nodes.Length).ToArray();
            if(refineEconomicSites)
            {
                var adjacent=Enumerable.Range(0,nodes.Length).Select(_=>new List<int>()).ToArray();
                foreach(var (a,b) in edges)
                    if(regions[a]==regions[b]){adjacent[a].Add(b);adjacent[b].Add(a);}
                var queue=new Queue<int>();
                for(int i=0;i<nodes.Length;i++)
                    if(economicSites.Contains(nodes[i])){catchment[i]=i;queue.Enqueue(i);}
                while(queue.TryDequeue(out int at))
                    foreach(int next in adjacent[at].OrderBy(i=>i))
                    {
                        if(catchment[next]>=0)continue;
                        catchment[next]=catchment[at];queue.Enqueue(next);
                    }
            }
            foreach(var (a,b) in edges)
            {
                if(regions[a]!=regions[b]||catchment[a]!=catchment[b])continue;
                int ra=Root(a),rb=Root(b);
                if(ra==rb)continue;
                if(size[ra]<size[rb])(ra,rb)=(rb,ra);
                parent[rb]=ra;size[ra]=checked(size[ra]+size[rb]);
            }
            var keys=new SuefProvinceLocalDomainKey[nodes.Length];
            var roots=new Dictionary<int,SuefProvinceLocalDomainKey>();
            var ordinals=new Dictionary<StrategicCellId,int>();
            // Deterministic even if native link ordering or union roots change.
            for(int i=0;i<nodes.Length;i++)
            {
                int root=Root(i);
                if(!roots.TryGetValue(root,out var key))
                {
                    int ordinal=checked(ordinals.GetValueOrDefault(regions[i])+1);
                    ordinals[regions[i]]=ordinal;
                    key=new(regions[i],scope.Owner,ordinal);
                    roots.Add(root,key);buckets.Add(key,new());
                }
                keys[i]=key;membership.Add((scope.Owner,nodes[i]),key);
                buckets[key].Nodes++;
                if(refineEconomicSites&&economicSites.Contains(nodes[i]))economicAnchors.Add(key,nodes[i]);
            }
            foreach(var (a,b) in edges)
            {
                if(keys[a]==keys[b])buckets[keys[a]].Links++;
                else
                {
                    buckets[keys[a]].Border++;buckets[keys[b]].Border++;
                }
            }
        }
        void Accumulate(CivilizationId owner,PhysicalTacticalTileId tile,CommodityId item,ulong produced,ulong demand)
        {
            if(produced==0UL&&demand==0UL)return;
            if(!membership.TryGetValue((owner,tile),out var key))
                throw new InvalidOperationException("Supply or demand outside admitted owner ground.");
            var goods=buckets[key].Goods;var old=goods.GetValueOrDefault(item);
            goods[item]=(checked(old.Produced+produced),checked(old.Demand+demand));
            var sites=buckets[key].Sites;var site=sites.GetValueOrDefault((tile,item));
            sites[(tile,item)]=(checked(site.Produced+produced),checked(site.Demand+demand));
        }
        foreach(var lot in market.SupplyLots)Accumulate(lot.Owner,lot.Tile,lot.Commodity,lot.CapacityMicroPerTurn,0UL);
        foreach(var row in market.DemandByCivilization)
        {
            Accumulate(row.Owner,row.Tile,row.Commodity,0UL,row.DemandMicro);
            if(row.DemandMicro==0UL)continue;
            var key=(row.Owner,row.Tile);
            demandAt[key]=checked(demandAt.GetValueOrDefault(key)+row.DemandMicro);
        }
        var domains=buckets.OrderBy(p=>p.Key.Province.Value).ThenBy(p=>p.Key.Owner.Value).ThenBy(p=>p.Key.Ordinal)
            .Select(p=>new SuefProvinceLocalDomain(p.Key,p.Value.Nodes,p.Value.Links,p.Value.Border,
                Array.AsReadOnly(p.Value.Goods.OrderBy(g=>g.Key.Value)
                    .Select(g=>new SuefProvinceLocalQuantity(g.Key,g.Value.Produced,g.Value.Demand)).ToArray()))).ToArray();
        var reconciled=domains.SelectMany(d=>d.Quantities.Select(q=>
                new SuefProvinceCommodityOpening(new(d.Key.Province,d.Key.Owner,q.Commodity),q.ProducedMicro,q.DemandMicro)))
            .GroupBy(r=>r.Key).ToDictionary(g=>g.Key,g=>(
                Produced:g.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),
                Demand:g.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro))));
        if(reconciled.Count!=gross.Rows.Count||gross.Rows.Any(r=>!reconciled.TryGetValue(r.Key,out var q)||
            q.Produced!=r.ProducedMicro||q.Demand!=r.DemandMicro))
            throw new InvalidOperationException("Local domain quantities do not reconcile.");
        var siteRows=buckets.Where(p=>p.Value.Sites.Count>0).ToDictionary(p=>p.Key,p=>
            (IReadOnlyList<SuefProvinceLocalSite>)Array.AsReadOnly(p.Value.Sites.OrderBy(s=>s.Key.Tile.FineStrategicCellId.Value)
                .ThenBy(s=>s.Key.Item.Value).Select(s=>new SuefProvinceLocalSite(s.Key.Tile,s.Key.Item,s.Value.Produced,s.Value.Demand)).ToArray()));
        return new(gross,domains,membership,demandAt,siteRows,refineEconomicSites,economicAnchors);
    }
}
