using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Tests;

// Detached exact additive terrestrial reference. No market or runtime hook.
// One frozen seller graph, one primary province per physical node.
// Preserve every cross-province link; do not impose a trade radius.
internal sealed class SuefProvinceGroundOverlay
{
    internal sealed record Route(UInt128 Cost,IReadOnlyList<FoundationSpillMixedLink> Links);
    private sealed record Arc(ulong To,UInt128 Cost,IReadOnlyList<FoundationSpillMixedLink> Links);
    private sealed record Tree(Dictionary<ulong,UInt128> Distances,Dictionary<ulong,(ulong From,Arc Arc)> Previous);
    private readonly Dictionary<ulong,ulong> _province;
    private readonly Dictionary<ulong,List<Arc>> _physical;
    private readonly Dictionary<ulong,List<Arc>> _crossing;
    private readonly Dictionary<ulong,ulong[]> _terminalsByProvince;
    private readonly HashSet<ulong> _terminals;
    private readonly Dictionary<ulong,Arc[]> _localCache=new();
    internal int FineNodes=>_physical.Count;
    internal int FineDirectedArcs {get;}
    internal int TerminalCount=>_terminals.Count;
    internal int CrossingDirectedArcs {get;}
    internal int CachedSources=>_localCache.Count;
    internal int CachedShortcuts=>_localCache.Values.Sum(a=>a.Length);
    internal long CachedWitnessLinks=>_localCache.Values.SelectMany(a=>a).Sum(a=>(long)a.Links.Count);
    internal long LocalSettled {get;private set;}
    internal long OverlaySettled {get;private set;}
    internal long FineSettled {get;private set;}
    internal long CacheHits {get;private set;}

    internal SuefProvinceGroundOverlay(IReadOnlyDictionary<ulong,ulong> provinces,
        IEnumerable<FoundationSpillMixedLink> links,IEnumerable<ulong> anchors)
    {
        _province=provinces.ToDictionary(p=>p.Key,p=>p.Value);
        if(_province.Count==0||_province.Any(p=>p.Key==0UL||p.Value==0UL))
            throw new ArgumentException("Every admitted physical node needs a primary province.");
        _physical=_province.Keys.ToDictionary(n=>n,_=>new List<Arc>());
        _crossing=_province.Keys.ToDictionary(n=>n,_=>new List<Arc>());
        _terminals=anchors.ToHashSet();
        if(_terminals.Any(n=>!_province.ContainsKey(n)))throw new ArgumentException("Unknown anchor.");
        var pairs=new HashSet<(ulong,ulong)>();
        foreach(var link in links)
        {
            ulong a=link.A.Ordinal,b=link.B.Ordinal;
            if(link.Kind!=FoundationMixedFreightLinkKind.Ground||
                link.A.Kind!=FoundationMixedLocationKind.GroundTile||link.B.Kind!=FoundationMixedLocationKind.GroundTile||
                !link.GroundEdge.HasValue||a==b||!_province.ContainsKey(a)||!_province.ContainsKey(b)||
                link.AtoBHalfMicro==0UL||link.BtoAHalfMicro==0UL||
                !pairs.Add((Math.Min(a,b),Math.Max(a,b))))
                throw new ArgumentException("Require distinct admitted physical ground links.");
            var witness=Array.AsReadOnly(new[]{link});
            var ab=new Arc(b,(UInt128)link.AtoBHalfMicro+link.SellerTariffHalfMicro,witness);
            var ba=new Arc(a,(UInt128)link.BtoAHalfMicro+link.SellerTariffHalfMicro,witness);
            _physical[a].Add(ab);_physical[b].Add(ba);
            FineDirectedArcs+=2;
            if(_province[a]!=_province[b])
            {
                _terminals.Add(a);_terminals.Add(b);
                _crossing[a].Add(ab);_crossing[b].Add(ba);
                CrossingDirectedArcs+=2;
            }
            // An installed edge endpoint is a relevant potential logistics
            // anchor, not a compulsory stop on any route.
            if(link.InfrastructureOwner.HasValue){_terminals.Add(a);_terminals.Add(b);}
        }
        foreach(var list in _physical.Values.Concat(_crossing.Values))
            list.Sort((a,b)=>a.To.CompareTo(b.To));
        _terminalsByProvince=_terminals.GroupBy(n=>_province[n]).ToDictionary(g=>g.Key,g=>g.Order().ToArray());
    }

    internal IReadOnlyDictionary<ulong,Route?> FindFine(ulong source,IEnumerable<ulong> targets)
        =>Find(source,targets,false);
    internal IReadOnlyDictionary<ulong,Route?> FindOverlay(ulong source,IEnumerable<ulong> targets)
        =>Find(source,targets,true);

    private IReadOnlyDictionary<ulong,Route?> Find(ulong source,IEnumerable<ulong> targets,bool overlay)
    {
        var ordered=targets.Distinct().Order().ToArray();
        if(!_terminals.Contains(source)||ordered.Any(n=>!_terminals.Contains(n)))
            throw new ArgumentException("Register all query endpoints as anchors before freezing.");
        var tree=Search(source,n=>overlay?OverlayArcs(n):_physical[n],
            overlay?()=>OverlaySettled++:()=>FineSettled++);
        return ordered.ToDictionary(n=>n,n=>tree.Distances.TryGetValue(n,out var cost)
            ?new Route(cost,Unpack(tree,source,n)):null);
    }

    private IEnumerable<Arc> OverlayArcs(ulong node)
        =>_crossing[node].Concat(LocalShortcuts(node));

    private Arc[] LocalShortcuts(ulong node)
    {
        if(_localCache.TryGetValue(node,out var cached)){CacheHits++;return cached;}
        ulong province=_province[node];
        // Only paths wholly inside this province. Crossings remain explicit,
        // including natural direct connections that bypass installed roads.
        var tree=Search(node,n=>_physical[n].Where(a=>_province[a.To]==province),()=>LocalSettled++);
        var arcs=_terminalsByProvince[province].Where(n=>n!=node&&tree.Distances.ContainsKey(n))
            .Select(n=>new Arc(n,tree.Distances[n],Unpack(tree,node,n))).ToArray();
        _localCache.Add(node,arcs);
        return arcs;
    }

    private static Tree Search(ulong source,Func<ulong,IEnumerable<Arc>> adjacent,Action settled)
    {
        var distances=new Dictionary<ulong,UInt128>{{source,0UL}};
        var previous=new Dictionary<ulong,(ulong From,Arc Arc)>();
        var queue=new PriorityQueue<ulong,(UInt128 Cost,ulong Node)>();
        queue.Enqueue(source,(0UL,source));
        while(queue.TryDequeue(out var n,out var priority))
        {
            if(distances[n]!=priority.Cost)continue;
            settled();
            foreach(var arc in adjacent(n))
            {
                UInt128 cost=checked(priority.Cost+arc.Cost);
                if(distances.TryGetValue(arc.To,out var old)&&old<=cost)continue;
                distances[arc.To]=cost;
                previous[arc.To]=(n,arc);
                queue.Enqueue(arc.To,(cost,arc.To));
            }
        }
        return new(distances,previous);
    }

    private static IReadOnlyList<FoundationSpillMixedLink> Unpack(Tree tree,ulong source,ulong target)
    {
        var segments=new Stack<IReadOnlyList<FoundationSpillMixedLink>>();
        while(target!=source)
        {
            var step=tree.Previous[target];
            segments.Push(step.Arc.Links);
            target=step.From;
        }
        return Array.AsReadOnly(segments.SelectMany(s=>s).ToArray());
    }
}
