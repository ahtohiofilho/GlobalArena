using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Exactly one physical ground link or a complete paid maritime
/// leg. A maritime leg includes both terminal charges and its sea witness.
/// This is deliberately not the legacy additive-link settlement route.</summary>
public sealed record FoundationCoastalRouteStep(ulong FromLand, ulong ToLand,
    ulong CostHalfMicro, FoundationSpillMixedLink? GroundLink,
    FoundationMaritimeLegQuote? MaritimeLeg);

public sealed record FoundationCoastalRouteResult(ulong CostHalfMicro,
    IReadOnlyList<FoundationCoastalRouteStep> Steps,
    int SettledGroundNodes, long MaritimePairsExamined, int SeaSearches);

/// <summary>Detached exact ground/coastal routing under a frozen snapshot.
/// Dijkstra on real ground links and complete maritime legs. A new sea
/// service requires arrival on land and a paid departure from land. Passing
/// a coastal sea tile never resets autonomy. Optional river navigation
/// is provided by the same aquatic leg index; transverse resistance is retained. No global all-pairs
/// cache; price candidate legs lazily and reconstruct only winning witnesses.</summary>
public sealed class FoundationCoastalMultimodalRoutePreview
{
    private readonly FoundationMaritimeLegIndex _index;
    private readonly FoundationAquaticBankAccess[] _ports;
    private readonly Dictionary<ulong, FoundationAquaticBankAccess[]> _departures;
    private readonly Dictionary<ulong, List<(ulong To, FoundationSpillMixedLink Link, ulong Cost)>> _ground;

    public FoundationCoastalMultimodalRoutePreview(FoundationMaritimeLegIndex index)
        : this(index, index.Ports) { }

    // Explicit restricted terminal roster for independent small oracle tests.
    // The public entry always uses the complete real eligible aquatic roster.
    internal FoundationCoastalMultimodalRoutePreview(FoundationMaritimeLegIndex index,
        IEnumerable<FoundationAquaticBankAccess> terminals)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _ports = terminals.Distinct().OrderBy(p => p.Land.Value).ThenBy(p => p.Water.Kind).ThenBy(p => p.Water.Ordinal).ToArray();
        if (_ports.Any(p => !index.Ports.Contains(p)))
            throw new ArgumentException("Unknown terminal.", nameof(terminals));
        _departures = _ports.GroupBy(p => p.Land.Value).ToDictionary(g => g.Key, g => g.ToArray());
        _ground = index.Graph.Locations.Where(l => l.Kind == FoundationMixedLocationKind.GroundTile)
            .ToDictionary(l => l.Ordinal, _ => new List<(ulong To, FoundationSpillMixedLink Link, ulong Cost)>());
        foreach (var link in index.Graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Ground))
        {
            _ground[link.A.Ordinal].Add((link.B.Ordinal, link, checked(link.AtoBHalfMicro + link.SellerTariffHalfMicro)));
            _ground[link.B.Ordinal].Add((link.A.Ordinal, link, checked(link.BtoAHalfMicro + link.SellerTariffHalfMicro)));
        }
        foreach (var neighbors in _ground.Values) neighbors.Sort((a,b) => a.To.CompareTo(b.To));
    }

    private sealed record Arc(ulong From, ulong To, ulong Cost,
        FoundationSpillMixedLink? Ground,
        FoundationAquaticBankAccess? Departure, FoundationAquaticBankAccess? Arrival);

    public FoundationCoastalRouteResult? FindRoute(StrategicCellId origin, StrategicCellId destination)
    {
        ulong start = origin.Value, end = destination.Value;
        if (!_ground.ContainsKey(start) || !_ground.ContainsKey(end))
            throw new ArgumentException("Route requires known ground endpoints.");
        var distances = new Dictionary<ulong, ulong> { [start] = 0UL };
        var previous = new Dictionary<ulong, Arc>();
        var queue = new PriorityQueue<ulong, (ulong Cost, ulong Node)>();
        queue.Enqueue(start, (0UL, start));
        int settled = 0, initialSearches = _index.SearchCount;
        long pairs = 0;
        void Relax(Arc arc, ulong cost)
        {
            ulong next = checked(cost + arc.Cost);
            if (distances.TryGetValue(arc.To, out ulong old) && old <= next) return;
            distances[arc.To] = next;
            previous[arc.To] = arc;
            queue.Enqueue(arc.To, (next, arc.To));
        }
        bool reached = false;
        while (queue.TryDequeue(out ulong at, out var priority))
        {
            if (distances[at] != priority.Cost) continue;
            settled = checked(settled + 1);
            if (at == end) { reached = true; break; }
            foreach (var (to, link, cost) in _ground[at])
                Relax(new(at, to, cost, link, null, null), priority.Cost);
            if (!_departures.TryGetValue(at, out var departures)) continue;
            foreach (var departure in departures)
            foreach (var arrival in _ports)
            {
                if (arrival.Land.Value == at) continue;
                pairs = checked(pairs + 1);
                var price = _index.PriceHalfMicro(departure, arrival);
                if (price.HasValue)
                    Relax(new(at, arrival.Land.Value, price.Value, null, departure, arrival), priority.Cost);
            }
        }
        if (!reached) return null;
        var arcs = new List<Arc>();
        for (ulong at = end; at != start; at = previous[at].From)
            arcs.Add(previous[at]);
        arcs.Reverse();
        var steps = arcs.Select(a =>
        {
            FoundationMaritimeLegQuote? sea = null;
            if (a.Departure is { } departure && a.Arrival is { } arrival)
            {
                sea = _index.Quote(departure, arrival) ??
                    throw new InvalidOperationException("Winning maritime witness disappeared.");
                if (sea.TotalHalfMicro != a.Cost)
                    throw new InvalidOperationException("Winning maritime witness changed price.");
            }
            return new FoundationCoastalRouteStep(a.From, a.To, a.Cost, a.Ground, sea);
        }).ToArray();
        ulong total = steps.Aggregate(0UL, (sum, step) => checked(sum + step.CostHalfMicro));
        if (total != distances[end]) throw new InvalidOperationException("Coastal route did not reconcile.");
        return new(total, Array.AsReadOnly(steps), settled, pairs, _index.SearchCount - initialSearches);
    }
}
