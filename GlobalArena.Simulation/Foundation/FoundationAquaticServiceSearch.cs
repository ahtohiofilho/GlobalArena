using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One continuous paid aquatic service. Its origin capability
/// remains fixed across river mouths. Retain nondominated labels in
/// (sea half-edge distance, directional river cost). No port reset inside
/// water and no artificial label budget. Detached research only.</summary>
internal sealed class FoundationAquaticServiceSearch
{
    internal sealed record Label(FoundationAquaticLocation At, ulong DistanceHalfEdges,
        ulong RiverHalfMicro, ulong TotalHalfMicro, Label? Parent, FoundationSpillMixedLink? Link)
    {
        // RiverHalfMicro is the existing additive frontier dimension.
        // Track the ocean-only part separately for witness accounting.
        internal ulong SeaConsolidationHalfMicro { get; init; }
    }
    private sealed record Arc(FoundationAquaticLocation To, ulong Distance, ulong River, FoundationSpillMixedLink Link);
    private readonly Dictionary<FoundationAquaticLocation, List<Arc>> _adj;
    private readonly ulong _seaReference, _autonomy;
    private readonly FoundationMaritimeAutonomyLaw _law;
    private Dictionary<FoundationAquaticLocation, List<Label>> _labels = new();
    private (FoundationAquaticLocation Water, ulong Capability)? _origin;
    internal int LastLabelCount { get; private set; }

    internal FoundationAquaticServiceSearch(FoundationSpillMixedFreightPreview graph,
        ulong seaReference, ulong autonomy, FoundationMaritimeAutonomyLaw law, bool allowSeaConsolidation = false)
        : this(graph.Locations,graph.Links,seaReference,autonomy,law,allowSeaConsolidation)
    { }

    // Reuse the exact same aquatic frontier on an already frozen native
    // subset, including a one-terminal remote military supply service.
    internal FoundationAquaticServiceSearch(IReadOnlyList<FoundationMixedLocation> locations,
        IReadOnlyList<FoundationSpillMixedLink> links,ulong seaReference,ulong autonomy,
        FoundationMaritimeAutonomyLaw law,bool allowSeaConsolidation=false)
    {
        _seaReference = seaReference; _autonomy = autonomy; _law = law;
        FoundationAquaticLocation Water(FoundationMixedLocation n) => n.Kind switch
        {
            FoundationMixedLocationKind.SeaTile => new(FoundationAquaticLocationKind.SeaTile, n.Ordinal),
            FoundationMixedLocationKind.RiverEdge => new(FoundationAquaticLocationKind.RiverEdge, n.Ordinal),
            _ => throw new InvalidOperationException("Aquatic service cannot enter land.")
        };
        _adj = locations.Where(n => n.Kind != FoundationMixedLocationKind.GroundTile)
            .ToDictionary(Water, _ => new List<Arc>());
        foreach (var l in links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic))
        {
            var a = Water(l.A); var b = Water(l.B);
            ulong d = (a.Kind == FoundationAquaticLocationKind.SeaTile ? 1UL : 0UL) +
                (b.Kind == FoundationAquaticLocationKind.SeaTile ? 1UL : 0UL);
            ulong oldSea = checked(d * seaReference);
            if (l.SellerTariffHalfMicro != 0UL || l.AtoBHalfMicro < oldSea || l.BtoAHalfMicro < oldSea ||
                (d == 2UL && ((!allowSeaConsolidation && (l.AtoBHalfMicro != oldSea || l.BtoAHalfMicro != oldSea)) ||
                    l.AtoBHalfMicro != l.BtoAHalfMicro)) ||
                (l.MouthSeaConsolidationHalfMicro != 0 && (!allowSeaConsolidation || d != 1UL)) ||
                (d < 2UL && (l.AtoBHalfMicro - oldSea <= l.MouthSeaConsolidationHalfMicro ||
                    l.BtoAHalfMicro - oldSea <= l.MouthSeaConsolidationHalfMicro)))
                throw new InvalidOperationException("Invalid frozen aquatic cost decomposition.");
            _adj[a].Add(new(b, d, l.AtoBHalfMicro - oldSea, l));
            _adj[b].Add(new(a, d, l.BtoAHalfMicro - oldSea, l));
        }
        foreach (var neighbors in _adj.Values)
            neighbors.Sort((a,b) =>
            {
                int c = a.To.Kind.CompareTo(b.To.Kind);
                return c != 0 ? c : a.To.Ordinal.CompareTo(b.To.Ordinal);
            });
    }

    internal bool EnsureOrigin(FoundationAquaticLocation origin, ulong capability)
    {
        if (_origin == (origin, capability)) return false;
        _labels = new();
        var queue = new PriorityQueue<Label, (ulong Cost, ulong Distance, ulong River, byte Kind, ulong Node, long Ordinal)>();
        long ordinal = 0;
        void Insert(Label label)
        {
            if (!_labels.TryGetValue(label.At, out var set))
                _labels.Add(label.At, set = new());
            // Componentwise dominance is safe for every continuation:
            // sea price is monotone in total distance; river cost additive.
            if (set.Any(x => x.DistanceHalfEdges <= label.DistanceHalfEdges &&
                x.RiverHalfMicro <= label.RiverHalfMicro)) return;
            set.RemoveAll(x => label.DistanceHalfEdges <= x.DistanceHalfEdges &&
                label.RiverHalfMicro <= x.RiverHalfMicro);
            set.Add(label);
            queue.Enqueue(label, (label.TotalHalfMicro, label.DistanceHalfEdges, label.RiverHalfMicro,
                (byte)label.At.Kind, label.At.Ordinal, checked(++ordinal)));
        }
        Insert(new(origin, 0, 0, 0, null, null));
        while (queue.TryDequeue(out var label, out _))
        {
            if (!_labels[label.At].Any(x => ReferenceEquals(x, label))) continue;
            foreach (var arc in _adj[label.At])
            {
                ulong distance = checked(label.DistanceHalfEdges + arc.Distance);
                ulong river = checked(label.RiverHalfMicro + arc.River);
                // Check dominance BEFORE nonlinear pricing and allocation.
                if (_labels.TryGetValue(arc.To, out var set) && set.Any(x =>
                    x.DistanceHalfEdges <= distance && x.RiverHalfMicro <= river)) continue;
                ulong cost = checked(river + FoundationMaritimeAutonomyPreview.Quote(
                    _seaReference, distance, _autonomy, capability, _law));
                Insert(new Label(arc.To, distance, river, cost, label, arc.Link) {
                    SeaConsolidationHalfMicro = checked(label.SeaConsolidationHalfMicro +
                        (arc.Distance == 2UL ? arc.River : arc.Link.MouthSeaConsolidationHalfMicro))
                });
            }
        }
        LastLabelCount = _labels.Values.Sum(x => x.Count);
        _origin = (origin, capability);
        return true;
    }

    internal Label? Best(FoundationAquaticLocation destination) =>
        _labels.TryGetValue(destination, out var labels) ? labels.OrderBy(x => x.TotalHalfMicro)
            .ThenBy(x => x.DistanceHalfEdges).ThenBy(x => x.RiverHalfMicro).First() : null;

    internal IReadOnlyList<FoundationSpillMixedLink> Witness(FoundationAquaticLocation destination)
    {
        var at = Best(destination) ?? throw new InvalidOperationException("Unreachable aquatic destination.");
        var path = new List<FoundationSpillMixedLink>();
        while (at.Parent is { } parent)
        {
            path.Add(at.Link!);
            at = parent;
        }
        path.Reverse();
        return Array.AsReadOnly(path.ToArray());
    }
}
