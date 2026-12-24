namespace GlobalArena.World;

// Detached domain partition. The routed flow is retained for mass
// conservation; only exposed spans can carry candidate river geometry.
// A water span never inherits a river section or a navigation quote.
public static class SuefLakeRiverRegimes
{
    public enum Domain { River,Lake,Ocean,UnresolvedWater }
    public readonly record struct Span(decimal Start,decimal End,Domain Regime,
        SuefLakeRiverReview.WaterBody? Body);
    public sealed record Segment(Span Span,decimal LengthMicro,
        IReadOnlyList<SuefRiverTransverseGeometry.Sample> Samples)
    {
        public SuefRiverTransverseGeometry.Sample? LimitingSample=>Samples.Count==0?null:
            Samples.OrderBy(s=>s.Section.EffectiveWidthPico!.Value).ThenBy(s=>s.Index).First();
    }
    public sealed record Reach(int Link,long RoutedFlowRaw,long BankLengthMicro,
        IReadOnlyList<Segment> Segments,SuefLakeHydraulicReplay.Terminal? RadialApproach)
    {
        public decimal RiverFraction=>Segments.Where(s=>s.Span.Regime==Domain.River)
            .Sum(s=>s.Span.End-s.Span.Start);
    }
    public readonly record struct Junction(int UpstreamLink,int DownstreamLink,int Node,
        Domain Incoming,Domain Outgoing);
    public sealed record Reading(IReadOnlyList<Reach> Reaches,IReadOnlyList<Junction> Junctions,
        int UnsupportedBanks,int ParallelEdges);

    // All positive-length intervals are partitioned by actual boundaries.
    // Distinct competing water identities remain unresolved, never river.
    public static IReadOnlyList<Span> Partition(IReadOnlyList<SuefLakeRiverReview.WetSpan> wet,bool forward)
    {
        if(wet.Any(w=>w.Interval.Start<0m||w.Interval.End>1m||w.Interval.Start>=w.Interval.End||
            w.Body.Ocean==w.Body.Basin.HasValue))
            throw new ArgumentException("Invalid wet body interval.");
        var cuts=wet.SelectMany(w=>new[]{w.Interval.Start,w.Interval.End})
            .Append(0m).Append(1m).Distinct().OrderBy(f=>f).ToArray();
        var spans=new List<Span>();
        for(int i=0;i+1<cuts.Length;i++)
        {
            decimal a=cuts[i],b=cuts[i+1];
            var bodies=wet.Where(w=>w.Interval.Start<b&&w.Interval.End>a).Select(w=>w.Body).Distinct().ToArray();
            var domain=bodies.Length==0?Domain.River:bodies.Length>1?Domain.UnresolvedWater:
                bodies[0].Ocean?Domain.Ocean:Domain.Lake;
            SuefLakeRiverReview.WaterBody? body=bodies.Length==1?bodies[0]:null;
            if(spans.Count>0&&spans[^1].Regime==domain&&spans[^1].Body==body)
                spans[^1]=spans[^1] with {End=b};
            else spans.Add(new(a,b,domain,body));
        }
        // Express progression in actual flow direction, not edge order.
        return Array.AsReadOnly((forward?spans.ToArray():
            spans.AsEnumerable().Reverse().Select(s=>s with {Start=1m-s.End,End=1m-s.Start}).ToArray()));
    }

    public static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate)
    {
        var hydraulic=SuefLakeHydraulicReplay.Read(world,candidate);
        return Read(world,candidate,hydraulic,SuefLakeRiverReview.Read(world,candidate,hydraulic));
    }

    internal static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate,
        SuefLakeHydraulicReplay.Reading hydraulic,SuefLakeRiverReview.Reading review)
    {
        var flows=candidate.Consumers.Rivers.Rivers.ToDictionary(r=>r.Flow.Link,r=>r.Flow);
        var graph=world.Geography.Graph;
        var rows=new List<Reach>();
        foreach(var r in review.Reaches)
        {
            var flow=flows[r.Link];
            var edge=world.Topology.Edges[checked((int)r.Edge.Value-1)];
            bool forward=graph.Nodes[flow.From].Vertex==edge.IncidentVertexIds[0];
            var spans=Partition(r.WetSpans,forward);
            var geometry=hydraulic.Rivers[r.Link];
            var samples=hydraulic.Sections is { } sections&&sections.Reaches.TryGetValue(r.Link,out var section)?
                section.Samples:Array.Empty<SuefRiverTransverseGeometry.Sample>();
            var segments=spans.Select(s=>{
                var own=s.Regime==Domain.River?samples.Where(p=>{
                    decimal f=forward?p.Index/4m:1m-p.Index/4m;
                    // Samples exactly on the shoreline are not evidence
                    // of a positive-length exposed cross section.
                    return f>s.Start&&f<s.End;
                }).OrderBy(p=>forward?p.Index:-p.Index).ToArray():Array.Empty<SuefRiverTransverseGeometry.Sample>();
                return new Segment(s,geometry.LengthMicro*(s.End-s.Start),Array.AsReadOnly(own));
            }).ToArray();
            rows.Add(new(r.Link,flow.Raw,geometry.LengthMicro,Array.AsReadOnly(segments),r.Continuation));
        }
        // A direct continuation at the same hydraulic node can cross a
        // regime boundary. Do not connect omitted links or jump tiers.
        var outgoing=rows.ToDictionary(r=>flows[r.Link].From);
        var junctions=new List<Junction>();
        foreach(var r in rows)
        {
            int node=flows[r.Link].To;
            if(outgoing.TryGetValue(node,out var next))
                junctions.Add(new(r.Link,next.Link,node,r.Segments[^1].Span.Regime,next.Segments[0].Span.Regime));
        }
        return new(rows.AsReadOnly(),junctions.AsReadOnly(),review.UnsupportedBanks,review.ParallelEdges);
    }
}
