using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

using Arc = GlobalArena.Simulation.Foundation.SuefProvinceDirectGroundStep;

namespace GlobalArena.Simulation.Foundation;

// The outer graph can use nonnegative segmented rates instead of treating
// an economic anchor as a mandatory stop for through traffic. No fine
// endpoints, routes or physical callbacks in these quote records.
internal sealed record SuefProvinceGroundLegQuote(BigInteger PhysicalHalfMicro,BigInteger TariffHalfMicro,
    ulong? BottleneckReferenceCargoMicro);
internal sealed record SuefProvinceGroundPassageQuote(SuefProvinceGroundCorridorKey Key,
    SuefProvinceGroundLegQuote Departure,SuefProvinceGroundLegQuote Border,SuefProvinceGroundLegQuote Arrival);
internal readonly record struct SuefProvinceGroundTransitKey(
    SuefProvinceGroundCorridorKey Incoming,SuefProvinceGroundCorridorKey Outgoing);
internal sealed record SuefProvinceGroundTransitQuote(SuefProvinceGroundTransitKey Key,
    SuefProvinceGroundLegQuote Local,int RemovedEdges);
internal sealed record SuefProvinceGroundJourneyAudit(SuefProvinceGroundLegQuote UnitQuote,
    IReadOnlyDictionary<PhysicalTacticalEdgeId,ulong> Loads);

internal sealed partial class SuefProvinceGroundCorridors
{
    private sealed record Passage(Arc[] Departure,Arc Border,Arc[] Arrival);
    private readonly Dictionary<SuefProvinceGroundCorridorKey,Passage> _passages;
    private readonly Dictionary<SuefProvinceGroundTransitKey,Arc[]> _transit;
    internal IReadOnlyList<SuefProvinceGroundPassageQuote> PassageQuotes {get;}
    internal IReadOnlyList<SuefProvinceGroundTransitQuote> TransitQuotes {get;}

    private static SuefProvinceGroundLegQuote Rate(IEnumerable<Arc> path)
    {
        BigInteger physical=0,tariff=0;ulong? reference=null;
        foreach(var step in path)
        {
            physical+=step.Rate;tariff+=step.Tariff;
            reference=reference.HasValue?Math.Min(reference.Value,step.Reference):step.Reference;
        }
        return new(physical,tariff,reference);
    }

    private static SuefProvinceGroundPassageQuote ReadPassage(SuefProvinceGroundCorridorKey key,Passage passage)
        =>new(key,Rate(passage.Departure),Rate(new[]{passage.Border}),Rate(passage.Arrival));

    // Erase closed walks from the two already-admitted local tree legs.
    // Positive directional costs and actual remaining edges are retained.
    // This is not a fresh shortest-path search: non-overlapping shortcuts
    // and other border choices may still exist.
    private static Arc[] WithoutLoops(PhysicalTacticalTileId start,IEnumerable<Arc> steps)
    {
        var path=new List<Arc>();
        var position=new Dictionary<PhysicalTacticalTileId,int>{{start,0}};
        var cursor=start;
        foreach(var step in steps)
        {
            if(step.From!=cursor)throw new InvalidOperationException("Disconnected local transit witness.");
            if(position.TryGetValue(step.To,out int keep))
            {
                for(int i=path.Count-1;i>=keep;i--)position.Remove(path[i].To);
                path.RemoveRange(keep,path.Count-keep);
            }
            else
            {
                path.Add(step);position.Add(step.To,path.Count);
            }
            cursor=step.To;
        }
        if((path.Count==0?start:path[^1].To)!=cursor)
            throw new InvalidOperationException("Transit changed its destination.");
        return path.ToArray();
    }

    private static (SuefProvinceGroundTransitQuote[] Quotes,Dictionary<SuefProvinceGroundTransitKey,Arc[]> Paths)
        BuildTransit(IReadOnlyList<SuefProvinceGroundCorridorQuote> quotes,
            Dictionary<SuefProvinceGroundCorridorKey,Passage> passages)
    {
        var byDeparture=quotes.ToLookup(q=>q.Key.From);
        var output=new List<SuefProvinceGroundTransitQuote>();
        var paths=new Dictionary<SuefProvinceGroundTransitKey,Arc[]>();
        foreach(var incoming in quotes)
        foreach(var outgoing in byDeparture[incoming.Key.To])
        {
            // Immediate reversal to the same domain is not a candidate
            // in this first simple itineraries prototype.
            if(incoming.Key.From==outgoing.Key.To)continue;
            var a=passages[incoming.Key];var b=passages[outgoing.Key];
            var key=new SuefProvinceGroundTransitKey(incoming.Key,outgoing.Key);
            var reduced=WithoutLoops(a.Border.To,a.Arrival.Concat(b.Departure));
            if((reduced.Length==0?a.Border.To:reduced[^1].To)!=b.Border.From)
                throw new InvalidOperationException("Transit did not reach the selected exit.");
            paths.Add(key,reduced);
            output.Add(new(key,Rate(reduced),checked(a.Arrival.Length+b.Departure.Length-reduced.Length)));
        }
        return (output.ToArray(),paths);
    }

    // Physical-side qualification of an itinerary chosen on the coarse
    // graph. Replace both middle anchor legs with the actual transit
    // witness. No charge or congestion update is published here.
    internal SuefProvinceGroundJourneyAudit ReadJourney(IReadOnlyList<SuefProvinceGroundCorridorKey> itinerary,ulong cargoMicro)
    {
        ArgumentNullException.ThrowIfNull(itinerary);
        if(itinerary.Count==0||cargoMicro==0UL)throw new ArgumentException("Require nonempty positive cargo journey.");
        var path=new List<Arc>();
        if(!_passages.TryGetValue(itinerary[0],out var first))throw new ArgumentException("Unknown corridor.");
        path.AddRange(first.Departure);path.Add(first.Border);
        var prior=first;
        for(int i=1;i<itinerary.Count;i++)
        {
            var key=new SuefProvinceGroundTransitKey(itinerary[i-1],itinerary[i]);
            if(!_transit.TryGetValue(key,out var local)||!_passages.TryGetValue(itinerary[i],out var next))
                throw new ArgumentException("Unknown or disconnected transit.");
            path.AddRange(local);path.Add(next.Border);prior=next;
        }
        path.AddRange(prior.Arrival);
        var loads=new Dictionary<PhysicalTacticalEdgeId,ulong>();
        for(int i=0;i<path.Count;i++)
        {
            if(i>0&&path[i-1].To!=path[i].From)throw new InvalidOperationException("Disconnected journey.");
            var edge=path[i].Edge;
            loads[edge]=checked(loads.GetValueOrDefault(edge)+cargoMicro);
        }
        return new(Rate(path),new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalEdgeId,ulong>(loads));
    }
}
