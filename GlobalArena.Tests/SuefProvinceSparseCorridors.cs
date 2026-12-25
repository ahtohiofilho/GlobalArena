using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Experimental sparse terrestrial candidate, not an authoritative market.
// Installed edges and query endpoints are the retained nodes. Natural
// connections are bounded-hop physical witnesses, never new resources.
internal sealed class SuefProvinceSparseCorridors
{
    private sealed record Arc(ulong To,UInt128 Cost,IReadOnlyList<FoundationSpillMixedLink> Links);
    private sealed record Label(UInt128 Cost,Label? Previous,Arc? Step);
    private sealed record Local(Arc[] Arcs,UInt128 LongPathLowerBound);
    internal enum Mode { Candidate, ReachabilityFallback, Certified }
    private readonly Dictionary<ulong,List<Arc>> _physical;
    private readonly Dictionary<ulong,List<Arc>> _installed;
    private readonly HashSet<ulong> _anchors;
    private readonly Dictionary<ulong,Local> _cache=new();
    private readonly SuefProvinceGroundOverlay _fine;
    private readonly int _radius;
    internal int Anchors=>_anchors.Count;
    internal int CachedSources=>_cache.Count;
    internal int CachedArcs=>_cache.Values.Sum(l=>l.Arcs.Length);
    internal long LocalStates {get;private set;}
    internal long SparseSettled {get;private set;}
    internal long FineSettled=>_fine.FineSettled;
    internal long FallbackPairs {get;private set;}
    internal long CertifiedPairs {get;private set;}

    internal SuefProvinceSparseCorridors(IReadOnlyDictionary<ulong,ulong> provinces,
        IEnumerable<FoundationSpillMixedLink> links,IEnumerable<ulong> anchors,int radius=3)
    {
        if(radius<1||radius>6)throw new ArgumentOutOfRangeException(nameof(radius));
        _radius=radius;
        var stock=links.ToArray();
        _anchors=anchors.ToHashSet();
        // Reuse the exact reference's graph validation and fallback.
        _fine=new SuefProvinceGroundOverlay(provinces,stock,_anchors);
        _physical=provinces.Keys.ToDictionary(n=>n,_=>new List<Arc>());
        _installed=provinces.Keys.ToDictionary(n=>n,_=>new List<Arc>());
        foreach(var link in stock)
        {
            ulong a=link.A.Ordinal,b=link.B.Ordinal;
            var witness=Array.AsReadOnly(new[]{link});
            var ab=new Arc(b,(UInt128)link.AtoBHalfMicro+link.SellerTariffHalfMicro,witness);
            var ba=new Arc(a,(UInt128)link.BtoAHalfMicro+link.SellerTariffHalfMicro,witness);
            _physical[a].Add(ab);_physical[b].Add(ba);
            if(link.InfrastructureOwner.HasValue)
            {
                _anchors.Add(a);_anchors.Add(b);
                _installed[a].Add(ab);_installed[b].Add(ba);
            }
        }
        foreach(var arcs in _physical.Values.Concat(_installed.Values))
            arcs.Sort((a,b)=>a.To.CompareTo(b.To));
    }

    private Local Access(ulong source)
    {
        if(_cache.TryGetValue(source,out var cached))return cached;
        // Exact best cost for each (node, hop count), not one label per
        // node: a cheaper longer prefix cannot suppress a shorter prefix.
        var layer=new Dictionary<ulong,Label>{{source,new(0UL,null,null)}};
        var best=new Dictionary<ulong,Label>();
        for(int hop=1;hop<=_radius;hop++)
        {
            var next=new Dictionary<ulong,Label>();
            foreach(var pair in layer.OrderBy(p=>p.Key))
            {
                LocalStates++;
                foreach(var arc in _physical[pair.Key])
                {
                    UInt128 cost=checked(pair.Value.Cost+arc.Cost);
                    if(next.TryGetValue(arc.To,out var old)&&old.Cost<=cost)continue;
                    next[arc.To]=new(cost,pair.Value,arc);
                }
            }
            foreach(var pair in next)
                if(pair.Key!=source&&_anchors.Contains(pair.Key)&&
                    (!best.TryGetValue(pair.Key,out var old)||pair.Value.Cost<old.Cost))
                    best[pair.Key]=pair.Value;
            layer=next;
        }
        // Every walk longer than radius has a radius-edge prefix; with
        // positive weights its total cost exceeds this minimum prefix.
        // This bound is conservative (prefixes may contain cycles).
        UInt128 bound=layer.Count==0?UInt128.MaxValue:layer.Values.Min(l=>l.Cost);
        var result=new Local(best.OrderBy(p=>p.Key).Select(p=>new Arc(p.Key,p.Value.Cost,Unpack(p.Value))).ToArray(),bound);
        _cache.Add(source,result);
        return result;
    }

    internal IReadOnlyDictionary<ulong,SuefProvinceGroundOverlay.Route?> Find(
        ulong source,IEnumerable<ulong> targets,Mode mode)
    {
        var ordered=targets.Distinct().Order().ToArray();
        if(!_anchors.Contains(source)||ordered.Any(n=>!_anchors.Contains(n)))
            throw new ArgumentException("Unknown sparse query anchor.");
        var labels=new Dictionary<ulong,Label>{{source,new(0UL,null,null)}};
        var queue=new PriorityQueue<ulong,(UInt128 Cost,ulong Node)>();
        queue.Enqueue(source,(0UL,source));
        var remaining=ordered.ToHashSet();
        while(queue.TryDequeue(out var node,out var priority))
        {
            var prior=labels[node];
            if(prior.Cost!=priority.Cost)continue;
            SparseSettled++;
            remaining.Remove(node);
            if(remaining.Count==0)break;
            foreach(var arc in _installed[node].Concat(Access(node).Arcs))
            {
                UInt128 cost=checked(prior.Cost+arc.Cost);
                if(labels.TryGetValue(arc.To,out var old)&&old.Cost<=cost)continue;
                labels[arc.To]=new(cost,prior,arc);
                queue.Enqueue(arc.To,(cost,arc.To));
            }
        }
        var result=ordered.ToDictionary(n=>n,n=>labels.TryGetValue(n,out var label)?
            new SuefProvinceGroundOverlay.Route(label.Cost,Unpack(label)):null);
        if(mode==Mode.Candidate)return result;
        var fallback=new List<ulong>();
        UInt128 bound=mode==Mode.Certified?Access(source).LongPathLowerBound:0UL;
        foreach(var target in ordered)
        {
            var route=result[target];
            if(route is null||(mode==Mode.Certified&&route.Cost>bound))fallback.Add(target);
            else if(mode==Mode.Certified)CertifiedPairs++;
        }
        if(fallback.Count>0)
        {
            FallbackPairs+=fallback.Count;
            foreach(var pair in _fine.FindFine(source,fallback))result[pair.Key]=pair.Value;
        }
        return result;
    }

    private static IReadOnlyList<FoundationSpillMixedLink> Unpack(Label label)
    {
        var stack=new Stack<IReadOnlyList<FoundationSpillMixedLink>>();
        for(var current=label;current.Step is { } step;current=current.Previous!)
            stack.Push(step.Links);
        return Array.AsReadOnly(stack.SelectMany(l=>l).ToArray());
    }
}
