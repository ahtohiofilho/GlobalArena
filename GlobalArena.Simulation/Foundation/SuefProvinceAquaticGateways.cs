using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal readonly record struct SuefProvinceAquaticGatewayKey(SuefProvinceLocalDomainKey Domain,int Ordinal);
internal sealed record SuefProvinceAquaticGateway(SuefProvinceAquaticGatewayKey Key,int RepresentedWaterComponents);
internal sealed record SuefProvinceAquaticQuote(SuefProvinceAquaticGatewayKey From,SuefProvinceAquaticGatewayKey To,
    BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro);

// A bounded physical-side qualification batch, not a callback available to
// the global market. The future outer market receives only compiled quotes.
internal sealed class SuefProvinceAquaticBatch
{
    internal SuefProvinceAquaticGateways Opening {get;}
    internal IReadOnlyList<SuefProvinceAquaticQuote> Quotes {get;}
    internal int Searches {get;}
    internal int RequestedTargets {get;}
    private readonly Dictionary<SuefProvinceAquaticGatewayKey,FoundationExactAutonomySearchResult> _witnesses;
    internal SuefProvinceAquaticBatch(SuefProvinceAquaticGateways opening,SuefProvinceAquaticQuote[] quotes,int searches,int targets,
        Dictionary<SuefProvinceAquaticGatewayKey,FoundationExactAutonomySearchResult> witnesses)
    {
        Opening=opening;Quotes=Array.AsReadOnly(quotes);Searches=searches;RequestedTargets=targets;_witnesses=witnesses;
    }
    internal FoundationExactAutonomySearchResult Witness(SuefProvinceAquaticGatewayKey target)=>_witnesses[target];
}

// Select one representative admitted land terminal per local domain and
// coarse water component; deduplicate identical land terminals. Connectivity
// is only a grouping heuristic, not a navigation grant. Real quotes must
// pass the native stateful water-only search with autonomy and continuity.
internal sealed partial class SuefProvinceAquaticGateways
{
    private readonly Dictionary<SuefProvinceAquaticGatewayKey,PhysicalTacticalTileId> _tiles;
    private readonly IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> _openings;
    internal ulong SourceCycle {get;}
    internal IReadOnlyList<SuefProvinceAquaticGateway> Gateways {get;}
    internal int AdmittedPorts {get;}
    private SuefProvinceAquaticGateways(ulong cycle,SuefProvinceAquaticGateway[] gateways,int ports,
        Dictionary<SuefProvinceAquaticGatewayKey,PhysicalTacticalTileId> tiles,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> openings)
    {
        SourceCycle=cycle;Gateways=Array.AsReadOnly(gateways);AdmittedPorts=ports;_tiles=tiles;_openings=openings;
    }
    // Physical-side diagnostics only; no fine identity crosses the quote DTO.
    internal PhysicalTacticalTileId TileOf(SuefProvinceAquaticGatewayKey key)=>_tiles[key];

    internal static SuefProvinceAquaticGateways Prepare(SuefProvinceLocalEconomy local,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> openings)
    {
        ArgumentNullException.ThrowIfNull(local);ArgumentNullException.ThrowIfNull(openings);
        if(!local.Domains.Select(d=>d.Key.Owner).ToHashSet().IsSubsetOf(openings.Keys))
            throw new ArgumentException("Missing native aquatic owner scope.");
        var tiles=new Dictionary<SuefProvinceAquaticGatewayKey,PhysicalTacticalTileId>();
        var gateways=new List<SuefProvinceAquaticGateway>();int ports=0;
        foreach(var (owner,opening) in openings.OrderBy(p=>p.Key.Value))
        {
            if(!owner.IsValid||opening.Graph.Seller!=owner)throw new ArgumentException("Foreign aquatic scope.");
            var graph=opening.Graph;
            var water=graph.Locations.Where(n=>n.Kind!=FoundationMixedLocationKind.GroundTile)
                .OrderBy(n=>n.Kind).ThenBy(n=>n.Ordinal).ToArray();
            var index=water.Select((n,i)=>(n,i)).ToDictionary(p=>p.n,p=>p.i);
            var parent=Enumerable.Range(0,water.Length).ToArray();
            var size=Enumerable.Repeat(1,water.Length).ToArray();
            int Root(int i)
            {
                while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}
                return i;
            }
            foreach(var l in graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic))
            {
                int a=Root(index[l.A]),b=Root(index[l.B]);if(a==b)continue;
                if(size[a]<size[b])(a,b)=(b,a);parent[b]=a;size[a]=checked(size[a]+size[b]);
            }
            var best=new Dictionary<(SuefProvinceLocalDomainKey Domain,int Component),(PhysicalTacticalTileId Tile,BigInteger Cost)>();
            foreach(var l in graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess))
            {
                var port=l.PortAccess??throw new InvalidOperationException("Unidentified native terminal.");
                _=opening.Capability(port); // real boarding admission, not just coastal geography
                var ground=FoundationMixedLocation.Ground(port.Land);
                var wet=FoundationMixedLocation.Water(port.Water);
                var tile=new PhysicalTacticalTileId(graph.PhysicalParameters,port.Land);
                var domain=local.DomainOf(owner,tile);
                var key=(domain,Root(index[wet]));
                BigInteger cost=opening.Directed(ground,wet).Exact+opening.Directed(wet,ground).Exact+
                    2*new BigInteger(l.SellerTariffHalfMicro);
                ports=checked(ports+1);
                if(!best.TryGetValue(key,out var old)||cost<old.Cost||
                    (cost==old.Cost&&tile.FineStrategicCellId.Value<old.Tile.FineStrategicCellId.Value))
                    best[key]=(tile,cost);
            }
            foreach(var domain in best.GroupBy(p=>p.Key.Domain).OrderBy(g=>g.Key.Province.Value).ThenBy(g=>g.Key.Ordinal))
            {
                int ordinal=0;
                foreach(var group in domain.GroupBy(p=>p.Value.Tile).OrderBy(g=>g.Key.FineStrategicCellId.Value))
                {
                    var key=new SuefProvinceAquaticGatewayKey(domain.Key,++ordinal);
                    tiles.Add(key,group.Key);gateways.Add(new(key,group.Count()));
                }
            }
        }
        return new(local.Gross.SourceCycle,gateways.ToArray(),ports,tiles,
            new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening>(
                openings.ToDictionary(p=>p.Key,p=>p.Value)));
    }

    // Explicit detached batch; no automatic all-pairs compilation. One
    // native water frontier for a selected source and target set. Ground
    // transit cannot silently substitute for a water connection.
    internal SuefProvinceAquaticBatch Qualify(SuefProvinceAquaticGatewayKey source,
        IEnumerable<SuefProvinceAquaticGatewayKey> destinations)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        if(!_tiles.TryGetValue(source,out var origin))throw new ArgumentException("Unknown gateway.");
        var targets=destinations.Distinct().OrderBy(k=>k.Domain.Province.Value)
            .ThenBy(k=>k.Domain.Ordinal).ThenBy(k=>k.Ordinal).ToArray();
        if(targets.Any(k=>k==source||k.Domain.Owner!=source.Domain.Owner||!_tiles.ContainsKey(k)))
            throw new ArgumentException("Require other admitted gateways of the same seller.");
        var quotes=new List<SuefProvinceAquaticQuote>();
        var witnesses=new Dictionary<SuefProvinceAquaticGatewayKey,FoundationExactAutonomySearchResult>();
        if(targets.Length==0)return new(this,Array.Empty<SuefProvinceAquaticQuote>(),0,0,witnesses);
        var opening=_openings[source.Domain.Owner];
        var search=opening.CreateAquaticSearch();
        var found=opening.FindKnownRoutes(search,origin.FineStrategicCellId,targets.Select(k=>_tiles[k].FineStrategicCellId));
        foreach(var target in targets)
        {
            var route=found[_tiles[target].FineStrategicCellId];
            if(route is null)continue;
            if(route.Steps.Count==0||route.Steps.Any(s=>s.Link?.Kind==FoundationMixedFreightLinkKind.Ground))
                throw new InvalidOperationException("Invalid water-only witness.");
            BigInteger toll=route.Steps.Aggregate(BigInteger.Zero,(sum,s)=>sum+
                (s.Link?.SellerTariffHalfMicro??0UL)+(s.Stop?.TariffHalfMicro??0UL));
            BigInteger physical=route.Cost.Exact-toll;
            if(physical.Sign<0)throw new InvalidOperationException("Invalid aquatic cost reconciliation.");
            quotes.Add(new(source,target,physical,toll));witnesses.Add(target,route);
        }
        return new(this,quotes.ToArray(),1,targets.Length,witnesses);
    }
}
