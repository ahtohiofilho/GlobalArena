using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceGatewayAccessQuote(SuefProvinceAquaticGatewayKey Gateway,
    SuefProvinceGroundLegQuote Departure,SuefProvinceGroundLegQuote Arrival);

// Pure coarse state: economic anchor, admitted water gateway or the
// arrival side of a selected terrestrial corridor. No physical identities.
internal readonly record struct SuefProvinceMixedNode(SuefProvinceLocalDomainKey Domain,
    int GatewayOrdinal=0,SuefProvinceGroundCorridorKey? GroundArrival=null);
internal enum SuefProvinceMixedLegKind { GroundDeparture, GroundArrival, GroundTransit, ToGateway, FromGateway, Water }
internal sealed record SuefProvinceMixedLeg(SuefProvinceMixedNode From,SuefProvinceMixedNode To,
    SuefProvinceMixedLegKind Kind,BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro)
{
    internal BigInteger Cost=>PhysicalHalfMicro+TariffHalfMicro;
}
internal sealed record SuefProvinceMixedRoute(BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro,
    IReadOnlyList<SuefProvinceMixedLeg> Legs);

// This is the outer routing boundary. It receives only immutable coarse
// DTOs. It cannot request another physical route or inspect a tile.
internal sealed class SuefProvinceMixedNetwork
{
    private readonly Dictionary<SuefProvinceMixedNode,SuefProvinceMixedLeg[]> _outgoing;
    private readonly HashSet<SuefProvinceLocalDomainKey> _domains;
    internal IReadOnlyList<SuefProvinceMixedLeg> Legs {get;}
    internal int Nodes=>_outgoing.Count;

    private SuefProvinceMixedNetwork(SuefProvinceLocalDomainKey[] domains,SuefProvinceMixedLeg[] legs)
    {
        _domains=domains.ToHashSet();
        Legs=Array.AsReadOnly(legs);
        var byOrigin=legs.ToLookup(l=>l.From);
        _outgoing=domains.Select(d=>new SuefProvinceMixedNode(d))
            .Concat(legs.SelectMany(l=>new[]{l.From,l.To})).Distinct()
            .ToDictionary(n=>n,n=>byOrigin[n].ToArray());
    }

    internal static SuefProvinceMixedNetwork Compile(IEnumerable<SuefProvinceLocalDomainKey> domains,
        IEnumerable<SuefProvinceGroundPassageQuote> passages,IEnumerable<SuefProvinceGroundTransitQuote> transits,
        IEnumerable<SuefProvinceGatewayAccessQuote> access,IEnumerable<SuefProvinceAquaticQuote> water,bool allowInternalCrossings=false)
    {
        var keys=domains.OrderBy(d=>d.Owner.Value).ThenBy(d=>d.Province.Value).ThenBy(d=>d.Ordinal).ToArray();
        if(keys.Distinct().Count()!=keys.Length||keys.Any(d=>!d.Owner.IsValid||!d.Province.IsValid||d.Ordinal<=0))
            throw new ArgumentException("Invalid domain catalog.");
        var known=keys.ToHashSet();
        var ground=passages.ToDictionary(p=>p.Key);var ports=access.ToDictionary(p=>p.Gateway);
        var legs=new List<SuefProvinceMixedLeg>();
        void Add(SuefProvinceMixedNode from,SuefProvinceMixedNode to,SuefProvinceMixedLegKind kind,
            BigInteger physical,BigInteger tariff)
        {
            if(!known.Contains(from.Domain)||!known.Contains(to.Domain)||from.Domain.Owner!=to.Domain.Owner||
                from==to||physical.Sign<0||tariff.Sign<0)
                throw new ArgumentException("Invalid coarse mixed leg.");
            legs.Add(new(from,to,kind,physical,tariff));
        }
        SuefProvinceMixedNode Anchor(SuefProvinceLocalDomainKey d)=>new(d);
        SuefProvinceMixedNode Arrival(SuefProvinceGroundCorridorKey k)=>new(k.To,GroundArrival:k);
        SuefProvinceMixedNode Gateway(SuefProvinceAquaticGatewayKey k)=>new(k.Domain,k.Ordinal);
        foreach(var p in ground.Values.OrderBy(p=>p.Key.From.Owner.Value).ThenBy(p=>p.Key.From.Province.Value)
            .ThenBy(p=>p.Key.From.Ordinal).ThenBy(p=>p.Key.To.Province.Value).ThenBy(p=>p.Key.To.Ordinal))
        {
            if(p.Key.From==p.Key.To||(!allowInternalCrossings&&p.Key.From.Province==p.Key.To.Province)||p.Border.PhysicalHalfMicro<=0)
                throw new ArgumentException("Invalid terrestrial crossing.");
            Add(Anchor(p.Key.From),Arrival(p.Key),SuefProvinceMixedLegKind.GroundDeparture,
                p.Departure.PhysicalHalfMicro+p.Border.PhysicalHalfMicro,p.Departure.TariffHalfMicro+p.Border.TariffHalfMicro);
            Add(Arrival(p.Key),Anchor(p.Key.To),SuefProvinceMixedLegKind.GroundArrival,
                p.Arrival.PhysicalHalfMicro,p.Arrival.TariffHalfMicro);
        }
        foreach(var t in transits.OrderBy(t=>t.Key.Incoming.From.Owner.Value)
            .ThenBy(t=>t.Key.Incoming.From.Province.Value).ThenBy(t=>t.Key.Incoming.From.Ordinal)
            .ThenBy(t=>t.Key.Incoming.To.Province.Value).ThenBy(t=>t.Key.Incoming.To.Ordinal)
            .ThenBy(t=>t.Key.Outgoing.To.Province.Value).ThenBy(t=>t.Key.Outgoing.To.Ordinal))
        {
            if(!ground.ContainsKey(t.Key.Incoming)||!ground.TryGetValue(t.Key.Outgoing,out var next)||
                t.Key.Incoming.To!=t.Key.Outgoing.From)
                throw new ArgumentException("Disconnected coarse transit.");
            Add(Arrival(t.Key.Incoming),Arrival(t.Key.Outgoing),SuefProvinceMixedLegKind.GroundTransit,
                t.Local.PhysicalHalfMicro+next.Border.PhysicalHalfMicro,t.Local.TariffHalfMicro+next.Border.TariffHalfMicro);
        }
        foreach(var p in ports.Values.OrderBy(p=>p.Gateway.Domain.Owner.Value).ThenBy(p=>p.Gateway.Domain.Province.Value)
            .ThenBy(p=>p.Gateway.Domain.Ordinal).ThenBy(p=>p.Gateway.Ordinal))
        {
            if(p.Gateway.Ordinal<=0)throw new ArgumentException("Invalid gateway ordinal.");
            Add(Anchor(p.Gateway.Domain),Gateway(p.Gateway),SuefProvinceMixedLegKind.ToGateway,
                p.Departure.PhysicalHalfMicro,p.Departure.TariffHalfMicro);
            Add(Gateway(p.Gateway),Anchor(p.Gateway.Domain),SuefProvinceMixedLegKind.FromGateway,
                p.Arrival.PhysicalHalfMicro,p.Arrival.TariffHalfMicro);
        }
        foreach(var q in water.OrderBy(q=>q.From.Domain.Owner.Value).ThenBy(q=>q.From.Domain.Province.Value)
            .ThenBy(q=>q.From.Domain.Ordinal).ThenBy(q=>q.From.Ordinal).ThenBy(q=>q.To.Domain.Province.Value)
            .ThenBy(q=>q.To.Domain.Ordinal).ThenBy(q=>q.To.Ordinal))
        {
            if(!ports.ContainsKey(q.From)||!ports.ContainsKey(q.To)||q.PhysicalHalfMicro<=0)
                throw new ArgumentException("Unknown or invalid water service.");
            Add(Gateway(q.From),Gateway(q.To),SuefProvinceMixedLegKind.Water,q.PhysicalHalfMicro,q.TariffHalfMicro);
        }
        if(legs.Select(l=>(l.From,l.To,l.Kind)).Distinct().Count()!=legs.Count)
            throw new ArgumentException("Duplicate coarse service.");
        return new(keys,legs.ToArray());
    }

    // One coarse frontier per source domain, not per physical producer.
    // Ground-arrival states preserve previously qualified transit bypasses.
    internal IReadOnlyDictionary<SuefProvinceLocalDomainKey,SuefProvinceMixedRoute?> FindRoutes(
        SuefProvinceLocalDomainKey origin,IEnumerable<SuefProvinceLocalDomainKey> destinations)
    {
        var targets=destinations.Distinct().ToArray();
        if(!_domains.Contains(origin)||targets.Any(t=>!_domains.Contains(t)||t.Owner!=origin.Owner))
            throw new ArgumentException("Require domains of the same admitted seller.");
        var pending=targets.ToHashSet();
        var result=targets.ToDictionary(t=>t,_=>(SuefProvinceMixedRoute?)null);
        var start=new SuefProvinceMixedNode(origin);
        var labels=new Dictionary<SuefProvinceMixedNode,BigInteger>{{start,BigInteger.Zero}};
        var parents=new Dictionary<SuefProvinceMixedNode,SuefProvinceMixedLeg>();
        var queue=new PriorityQueue<SuefProvinceMixedNode,(BigInteger Cost,long Order)>();
        long order=0;queue.Enqueue(start,(BigInteger.Zero,order));
        while(pending.Count>0&&queue.TryDequeue(out var at,out var priority))
        {
            if(labels[at]!=priority.Cost)continue;
            if(at.GatewayOrdinal==0&&at.GroundArrival is null&&pending.Remove(at.Domain))
            {
                var path=new List<SuefProvinceMixedLeg>();var cursor=at;
                while(cursor!=start)
                {
                    var step=parents[cursor];path.Add(step);cursor=step.From;
                }
                path.Reverse();
                result[at.Domain]=new(path.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalHalfMicro),
                    path.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.TariffHalfMicro),path.AsReadOnly());
            }
            if(pending.Count==0)break;
            foreach(var leg in _outgoing[at])
            {
                var cost=priority.Cost+leg.Cost;
                if(labels.TryGetValue(leg.To,out var old)&&old<=cost)continue;
                labels[leg.To]=cost;parents[leg.To]=leg;
                queue.Enqueue(leg.To,(cost,checked(++order)));
            }
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<SuefProvinceLocalDomainKey,SuefProvinceMixedRoute?>(result);
    }
}
