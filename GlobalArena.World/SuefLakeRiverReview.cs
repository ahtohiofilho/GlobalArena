namespace GlobalArena.World;

// Detached river presentation on the same physical banks and candidate
// water field. Exposed segments only; no changes to the routed DAG.
public static class SuefLakeRiverReview
{
    public readonly record struct Interval(decimal Start,decimal End);
    public sealed record Reach(int Link,StrategicEdgeId Edge,StrategicCellId Bank,long FlowRaw,
        IReadOnlyList<Interval> Exposed,SuefLakeHydraulicReplay.Terminal? Continuation)
    {
        public SuefRiverReliefChannel.Profile? Channel {get;init;}
        public IReadOnlyList<SuefRiverReliefChannel.SurfaceBank> SurfaceBanks {get;init;}=
            Array.Empty<SuefRiverReliefChannel.SurfaceBank>();
    }
    public sealed record Reading(IReadOnlyList<Reach> Reaches,int Partial,int EntirelyWet,int Continuations,
        int UnsupportedBanks,int ParallelEdges);

    // Linear positive-depth interval, in the canonical bank orientation.
    // A zero-depth endpoint is a shoreline, not a positive interval.
    public static Interval? Wet(long a,long b)
    {
        if(a<=0&&b<=0)return null;
        decimal start=a>=0?0m:-(decimal)a/((decimal)b-a);
        decimal end=b>=0?1m:(decimal)a/((decimal)a-b);
        return new(start,end);
    }

    public static IReadOnlyList<Interval> Exposed(IEnumerable<Interval> wet)
    {
        var result=new List<Interval>();decimal end=0m;
        foreach(var p in wet.OrderBy(p=>p.Start).ThenBy(p=>p.End))
        {
            if(p.Start<0m||p.End>1m||p.Start>=p.End)throw new ArgumentException("Invalid wet interval.");
            if(p.Start>end)result.Add(new(end,p.Start));
            end=Math.Max(end,p.End);
        }
        if(end<1m)result.Add(new(end,1m));
        return result.AsReadOnly();
    }

    public static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate)
        =>Read(world,candidate,SuefLakeHydraulicReplay.Read(world,candidate));

    internal static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate,
        SuefLakeHydraulicReplay.Reading hydraulic,
        IReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>? coastal=null)
    {
        var graph=world.Geography.Graph;var topology=world.Topology;var corners=graph.CornerNodes!;
        var terminals=hydraulic.Terminals.ToDictionary(t=>t.Link);
        var wet=candidate.Support.WetFaces;
        var modeled=candidate.Connectivity.Select(r=>r.Basin).ToHashSet();
        var legacy=candidate.Consumers.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)&&
            !modeled.Contains(r.Basin)).ToDictionary(r=>r.Cell,r=>r.Basin);
        var stages=candidate.Candidate.Basins.ToDictionary(r=>r.Basin,r=>r.Balance.LevelSumRaw);
        var rows=new List<Reach>();int unsupported=0,partial=0,entire=0,continued=0;
        var groups=candidate.Consumers.Rivers.Rivers.GroupBy(r=>r.Edge!.Value).OrderBy(g=>g.Key.Value).ToArray();
        foreach(var group in groups)
        {
            // Do not collapse parallel independent hydraulic reaches.
            if(group.Count()!=1)continue;
            var reach=group.Single();var flow=reach.Flow;var link=graph.Links[flow.Link];
            var edge=topology.Edges[checked((int)group.Key.Value-1)];
            var from=graph.Nodes[flow.From].Vertex;var to=graph.Nodes[flow.To].Vertex;
            var banks=edge.IncidentCellIds.Where(c=>(!link.Bank.HasValue||link.Bank.Value==c)&&
                corners.TryGetValue((from,c),out int a)&&a==flow.From&&
                corners.TryGetValue((to,c),out int b)&&b==flow.To).OrderBy(c=>c.Value).ToArray();
            if(banks.Length==0){unsupported++;continue;}
            var profile=world.Relief.Bank(edge.Id,banks[0]);
            if(banks.Any(c=>world.Relief.Bank(edge.Id,c)!=profile)){unsupported++;continue;}
            var inundated=new List<Interval>();
            foreach(var bank in banks)
                for(int q=0;q<4;q++)
                {
                    long level;
                    if(world.Geography.Ocean.Contains(bank))level=checked(2L*world.Geography.SeaLevelRaw);
                    else if(coastal is not null&&coastal.ContainsKey(new(bank,edge.Id,q)))
                    {
                        level=checked(2L*world.Geography.SeaLevelRaw);
                        if(wet.TryGetValue(new(bank,edge.Id,q),out var inland))level=Math.Max(level,inland.LevelSumRaw);
                    }
                    else if(wet.TryGetValue(new(bank,edge.Id,q),out var face))level=face.LevelSumRaw;
                    else if(legacy.TryGetValue(bank,out int basin))level=stages[basin];
                    else continue;
                    var part=Wet(checked(level-2L*profile.At(q)),checked(level-2L*profile.At(q+1)));
                    if(part is { } p)inundated.Add(new((q+p.Start)/4m,(q+p.End)/4m));
                }
            var exposed=Exposed(inundated);
            if(exposed.Count==0)entire++;
            else if(inundated.Count>0)partial++;
            // Only continue a still-exposed endpoint to the uniquely
            // certified receiving shoreline. Do not draw through water.
            bool endAtStart=to==edge.IncidentVertexIds[0];
            bool endpointDry=exposed.Any(p=>endAtStart?p.Start==0m:p.End==1m);
            var terminal=endpointDry&&terminals.TryGetValue(flow.Link,out var t)&&t.Approach.RequiresContinuation?t:null;
            if(terminal is not null)continued++;
            // Incise only an intact dry two-bank fan. Lake fringe, fault
            // scarps and uncertified sections retain the accepted clipped
            // stroke, including the receiving radial approach.
            var channel=banks.Length==2&&!world.Relief.IsSplit(edge.Id)&&
                exposed.Count==1&&exposed[0].Start==0m&&exposed[0].End==1m&&
                !banks.Any(c=>Enumerable.Range(0,4).Any(q=>wet.ContainsKey(new(c,edge.Id,q))||
                    coastal?.ContainsKey(new(c,edge.Id,q))==true))&&
                hydraulic.Sections is { } sections&&sections.Reaches.TryGetValue(flow.Link,out var section)?
                SuefRiverReliefChannel.Read(edge,section):null;
            IReadOnlyList<SuefRiverReliefChannel.SurfaceBank> surface=Array.Empty<SuefRiverReliefChannel.SurfaceBank>();
            if(exposed.Count>0&&world.CalibratedAquatic is { } calibration)
            {
                var measured=hydraulic.Sections?.Reaches.GetValueOrDefault(flow.Link);
                surface=SuefRiverReliefChannel.ReadSurface(world,edge,banks,flow.Raw,calibration.Dimensions,measured);
            }
            rows.Add(new(flow.Link,edge.Id,banks[0],flow.Raw,exposed,terminal){Channel=channel,SurfaceBanks=surface});
        }
        return new(rows.AsReadOnly(),partial,entire,continued,unsupported,groups.Count(g=>g.Count()!=1));
    }
}
