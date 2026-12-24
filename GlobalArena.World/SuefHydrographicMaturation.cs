namespace GlobalArena.World;

public readonly record struct SuefOutletIncision(StrategicVertexId Basin,StrategicVertexId System,
    StrategicEdgeId Edge,long MaturityMicro,long OutletFlowRaw,long CrestRaw,long BaseRaw,long DepthRaw);

/// <summary>One bounded, generation-time incision of overflowing basin
/// outlets. No additional water, sediment transport or per-turn geology.</summary>
public static class SuefHydrographicMaturation
{
    public const long ErosionScaleRaw=250_000L;
    private const double ReferenceTiles=23_042.0;
    private const long Scale=1_000_000L;

    // Independent seed domain; all outlets draining to the same original
    // coastal terminal share one effective geological maturity.
    public static long MaturityMicro(ulong seed,StrategicVertexId system)
    {
        unchecked
        {
            ulong x=seed^0xB85C07D4A3791E62UL^(system.Value*0x9E3779B97F4A7C15UL);
            x=(x^(x>>30))*0xBF58476D1CE4E5B9UL;
            x=(x^(x>>27))*0x94D049BB133111EBUL;
            return (long)((x^(x>>31))%1_000_001UL);
        }
    }

    public static long IncisionDepth(long headRaw,long flowRaw,long maturityMicro,double edgeRadians,int tileCount)
    {
        if(headRaw<0||flowRaw<0||maturityMicro is <0 or >Scale||
            !double.IsFinite(edgeRadians)||edgeRadians<=0||tileCount<=0)
            throw new ArgumentOutOfRangeException(nameof(headRaw));
        // Reference runoff is one tile-equivalent, not a gameplay cut.
        double q=flowRaw/(Scale*tileCount/ReferenceTiles);
        double gradient=(headRaw/(double)Scale)*(Math.Sqrt(4*Math.PI/ReferenceTiles)/2)/edgeRadians;
        double potential=ErosionScaleRaw*(maturityMicro/(double)Scale)*Math.Sqrt(q)*gradient;
        return (long)Math.Floor(Math.Min(headRaw,potential));
    }

    internal static IReadOnlyList<SuefOutletIncision> Plan(SuefEdgeDrainageCandidate drainage,
        SuefLakeEquilibrium equilibrium,StrategicSphericalGeometry geometry)
    {
        var field=drainage.SharedRelief??throw new ArgumentException("Shared relief required.");
        var topology=drainage.World.PhysicalTopology;
        int I(ulong id)=>checked((int)id-1);
        var incoming=drainage.Edges.ToLookup(e=>e.Flow.To,e=>e.Flow.From);
        var systems=new Dictionary<StrategicVertexId,StrategicVertexId>();
        var queue=new Queue<StrategicVertexId>();
        foreach(var terminal in equilibrium.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal))
        {systems.Add(terminal.Vertex,terminal.Vertex);queue.Enqueue(terminal.Vertex);}
        while(queue.TryDequeue(out var at))
            foreach(var from in incoming[at])
            {systems.Add(from,systems[at]);queue.Enqueue(from);}
        var basins=drainage.Basins.ToDictionary(b=>b.Id);
        var cuts=new List<SuefOutletIncision>();
        foreach(var row in equilibrium.Basins)
        {
            var balance=row.Balance;
            if(balance.OutletRaw<=0||balance.AreaMicro<=0||balance.StorageSumRaw<=0)continue;
            var b=basins[row.Basin];
            var system=systems[b.OutletFrom];
            long maturity=MaturityMicro(drainage.World.Seed,system);
            long downstream=drainage.SpillLevelsSumRaw[b.OutletTo];
            long floor=Math.Max(drainage.World.SeaLevelRaw+1,downstream/2+(downstream>0&&downstream%2!=0?1:0));
            long crest=field.Boundaries[I(b.OutletEdge.Value)].MaximumSampleRaw;
            long head=Math.Max(0,crest-floor);
            var edge=topology.Edges[I(b.OutletEdge.Value)];
            var p=geometry.Vertices[I(edge.IncidentVertexIds[0].Value)].Position;
            var q=geometry.Vertices[I(edge.IncidentVertexIds[1].Value)].Position;
            double angle=Math.Acos(Math.Clamp(p.X*q.X+p.Y*q.Y+p.Z*q.Z,-1.0,1.0));
            long depth=IncisionDepth(head,balance.OutletRaw,maturity,angle,topology.Cells.Count);
            if(depth>0)cuts.Add(new(b.Id,system,b.OutletEdge,maturity,balance.OutletRaw,crest,floor,depth));
        }
        return Array.AsReadOnly(cuts.OrderBy(c=>c.Edge.Value).ToArray());
    }

    // The chronological recipe plans the same bounded incision only
    // after actual fault banks, climate and connected ocean are known.
    // A vertical or split-bank outlet is not a certified common notch.
    internal static IReadOnlyList<SuefOutletIncision> PlanBankAware(StrategicTopology topology,
        StrategicSphericalGeometry geometry,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,ulong seed)
    {
        var graph=geography.Graph;
        var routes=geography.Balance.Flows.ToDictionary(f=>f.From,f=>f.To);
        var systems=new Dictionary<int,StrategicVertexId>();
        foreach(var n in graph.Nodes.Where(n=>n.Coast))systems.Add(n.Index,n.Vertex);
        StrategicVertexId SystemAt(int at)
        {
            var path=new List<int>();
            while(!systems.ContainsKey(at))
            {
                path.Add(at);at=routes[at];
            }
            var system=systems[at];
            foreach(int n in path)systems.Add(n,system);
            return system;
        }
        var basins=geography.Basins.Basins.ToDictionary(b=>b.Id);
        var cuts=new List<SuefOutletIncision>();
        foreach(var row in geography.Balance.Basins)
        {
            var balance=row.Balance;
            if(balance.OutletRaw<=0||balance.AreaMicro<=0||balance.StorageSumRaw<=0)continue;
            var b=basins[row.Basin];var link=graph.Links[b.OutletLink];
            if(link.Edge is not { } eid||link.SeaContact||relief.IsSplit(eid))continue;
            var e=topology.Edges[checked((int)eid.Value-1)];
            var profile=relief.Bank(eid,e.IncidentCellIds[0]);
            long crest=Enumerable.Range(0,5).Max(profile.At);
            long downstream=geography.Drainage.EscapeLevels[b.OutletTo];
            long floor=Math.Max(geography.SeaLevelRaw+1,downstream/2+(downstream>0&&downstream%2!=0?1:0));
            long head=Math.Max(0,crest-floor);
            var system=SystemAt(b.OutletFrom);
            long maturity=MaturityMicro(seed,system);
            var p=geometry.GetVertex(e.IncidentVertexIds[0]).Position;
            var q=geometry.GetVertex(e.IncidentVertexIds[1]).Position;
            double angle=Math.Acos(Math.Clamp(p.X*q.X+p.Y*q.Y+p.Z*q.Z,-1d,1d));
            long depth=IncisionDepth(head,balance.OutletRaw,maturity,angle,topology.Cells.Count);
            if(depth>0)cuts.Add(new(graph.Nodes[b.Id].Vertex,system,eid,maturity,balance.OutletRaw,crest,floor,depth));
        }
        return Array.AsReadOnly(cuts.OrderBy(c=>c.Edge.Value).ThenBy(c=>c.Basin.Value).ToArray());
    }

    // Compact continuous notches: plateau covers the complete sampled
    // outlet edge, smooth falloff outside. Overlaps take maximum incision,
    // not summed erosion. Original ocean samples and sea datum stay fixed.
    internal static Func<SphericalPoint3,long> CreateSampler(StrategicTopology topology,
        StrategicSphericalGeometry geometry,Func<SphericalPoint3,long> original,
        IReadOnlyList<SuefOutletIncision> cuts)
    {
        var transform=CreateHeightTransform(topology,geometry,cuts);
        return p=>transform(p,original(p));
    }

    // Same notch math, independently of the source of the height sample.
    internal static Func<SphericalPoint3,long,long> CreateHeightTransform(StrategicTopology topology,
        StrategicSphericalGeometry geometry,IReadOnlyList<SuefOutletIncision> cuts)
    {
        int I(ulong id)=>checked((int)id-1);
        static double D2(SphericalPoint3 a,SphericalPoint3 b)
            =>(a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)+(a.Z-b.Z)*(a.Z-b.Z);
        var notches=cuts.Select(c=>{
            var e=topology.Edges[I(c.Edge.Value)];
            var p=geometry.Vertices[I(e.IncidentVertexIds[0].Value)].Position;
            var q=geometry.Vertices[I(e.IncidentVertexIds[1].Value)].Position;
            var mid=new SphericalPoint3(p.X+q.X,p.Y+q.Y,p.Z+q.Z);
            double inner=Math.Max(D2(mid,p),D2(mid,q))*1.000001;
            return (Cut:c,Mid:mid,Inner:inner,Outer:inner*2.25);
        }).ToArray();
        return (p,h)=>{
            long lower=0;
            foreach(var n in notches)
            {
                if(h<=n.Cut.BaseRaw)continue;
                double d=D2(p,n.Mid);
                if(d>=n.Outer)continue;
                double t=Math.Clamp((n.Outer-d)/(n.Outer-n.Inner),0.0,1.0);
                double weight=t*t*(3-2*t);
                long amount=(long)Math.Floor(n.Cut.DepthRaw*weight);
                lower=Math.Max(lower,Math.Min(amount,h-n.Cut.BaseRaw));
            }
            return checked(h-lower);
        };
    }
}
