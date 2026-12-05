using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Two directed costs for a genuine logical adjacency. Cost units
/// are HALF money-micro per whole cargo, so odd whole-reach quotes divide
/// exactly. No rendered distances or artificial extra navigable positions.</summary>
public sealed record FoundationSpillMixedLink(
    FoundationMixedLocation A, FoundationMixedLocation B, FoundationMixedFreightLinkKind Kind,
    ulong AtoBHalfMicro, ulong BtoAHalfMicro, ulong ReferenceCargoMicro,
    StrategicEdgeId? GroundEdge = null, FoundationAquaticBankAccess? PortAccess = null);

public sealed record FoundationSpillMixedRoute(ulong CostHalfMicro, IReadOnlyList<FoundationSpillMixedLink> Links);

/// <summary>Opt-in detached B.2 natural multimodal graph, not a market,
/// installed capital inventory or unit movement authorization.</summary>
public sealed class FoundationSpillMixedFreightPreview
{
    public FoundationFineAquaticTopology Topology { get; }
    public FoundationFineRiverThermalNavigation Thermal { get; }
    public FoundationRiverDirectionalFreightPreview Directional { get; }
    public IReadOnlyList<FoundationMixedLocation> Locations { get; }
    public IReadOnlyList<FoundationSpillMixedLink> Links { get; }
    private readonly Dictionary<FoundationMixedLocation, int> _indices;
    private readonly List<(int To, int Link, ulong Cost)>[] _adj;

    private FoundationSpillMixedFreightPreview(FoundationFineAquaticTopology topology,
        FoundationFineRiverThermalNavigation thermal, FoundationRiverDirectionalFreightPreview directional,
        FoundationMixedLocation[] locations, FoundationSpillMixedLink[] links)
    {
        Topology = topology;
        Thermal = thermal;
        Directional = directional;
        Locations = Array.AsReadOnly(locations);
        Links = Array.AsReadOnly(links);
        _indices = locations.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        _adj = locations.Select(_ => new List<(int To, int Link, ulong Cost)>()).ToArray();
        for (int i = 0; i < links.Length; i++)
        {
            var l = links[i];
            int a = _indices[l.A], b = _indices[l.B];
            if (a == b || l.AtoBHalfMicro == 0 || l.BtoAHalfMicro == 0)
                throw new InvalidOperationException("Nonpositive or self link.");
            _adj[a].Add((b, i, l.AtoBHalfMicro));
            _adj[b].Add((a, i, l.BtoAHalfMicro));
        }
    }

    public static FoundationSpillMixedFreightPreview Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy, uint crossingMultiplier = 4U)
    {
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var topology = FoundationFineAquaticTopology.GenerateSpillThermal(world, incidence, geography);
        if (thermal.SourceIdentity != topology.SourceIdentity || !topology.UsesSpillThermal)
            throw new InvalidOperationException("Mismatched spill topology.");
        ulong seaRate = operatingPolicy.Sea.FreePhysicalCostMicroPerWholeCargoUnit;
        var directional = FoundationRiverDirectionalFreightPreview.Generate(thermal, seaRate);
        var rates = directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        var barrier = thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => r.Hydraulic.Edge.Flow.Edge).ToHashSet();
        var riverPolicy = new FoundationExperimentalRiverFreightPolicy(
            FoundationFineRiverThresholds.R243GProvisionalG18, crossingMultiplier);
        var ports = FoundationAquaticPortPreview.Generate(topology, operatingPolicy, monetaryPolicy);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, geography, operatingPolicy, monetaryPolicy);
        var rows = natural.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var fine = incidence.FineTopology;
        var locations = fine.Cells.Where(c => geography.CanTraverseOnFoot(checked((int)c.Id.Value - 1)))
            .Select(c => FoundationMixedLocation.Ground(c.Id))
            .Concat(topology.Locations.Select(FoundationMixedLocation.Water))
            .OrderBy(n => n.Kind).ThenBy(n => n.Ordinal).ToArray();
        var links = new List<FoundationSpillMixedLink>();
        foreach (var e in fine.Edges)
        {
            var a = e.IncidentCellIds[0]; var b = e.IncidentCellIds[1];
            if (geography.CrossingAtIndices(checked((int)a.Value - 1), checked((int)b.Value - 1))
                != FoundationFineTransportCrossingKind.Ground) continue;
            var row = rows[e.Id];
            ulong rate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row);
            if (barrier.Contains(e.Id)) rate = riverPolicy.Apply(rate);
            ulong twice = checked(2UL * rate);
            links.Add(new(FoundationMixedLocation.Ground(a), FoundationMixedLocation.Ground(b),
                FoundationMixedFreightLinkKind.Ground, twice, twice, row.CargoMicroAtReferenceLoad, GroundEdge: e.Id));
        }
        foreach (var p in ports.Ports)
        {
            ulong twice = checked(2UL * p.EffectiveUnitCostMicro);
            links.Add(new(FoundationMixedLocation.Ground(p.Access.Land), FoundationMixedLocation.Water(p.Access.Water),
                FoundationMixedFreightLinkKind.PortAccess, twice, twice, p.ReferenceCargoMicro, PortAccess: p.Access));
        }
        // For a junction, depart one midpoint to the common endpoint, then
        // enter the next midpoint. Each half contributes one whole quote in
        // half-micro units. Tributary-to-tributary turns are not forced to be
        // downhill in both halves. Sea/river mouths use half each as well.
        ulong Half(FoundationAquaticLocation loc, StrategicVertexId junction, bool leaving)
        {
            if (loc.Kind == FoundationAquaticLocationKind.SeaTile) return seaRate;
            var r = rates[loc.Ordinal];
            var f = r.River.Hydraulic.Edge.Flow;
            if (junction != f.From && junction != f.To) throw new InvalidOperationException("Invalid junction.");
            bool downstream = leaving ? junction == f.To : junction == f.From;
            return downstream ? r.Rate.DownstreamUnitCostMicro : r.Rate.UpstreamUnitCostMicro;
        }
        foreach (var l in topology.Links)
        {
            ulong ab, ba;
            if (l.A.Kind == FoundationAquaticLocationKind.SeaTile && l.B.Kind == FoundationAquaticLocationKind.SeaTile)
                ab = ba = checked(2UL * seaRate);
            else
            {
                StrategicVertexId junction;
                if (l.A.Kind == FoundationAquaticLocationKind.RiverEdge && l.B.Kind == FoundationAquaticLocationKind.RiverEdge)
                {
                    var a = rates[l.A.Ordinal].River.Hydraulic.Edge.Flow;
                    var b = rates[l.B.Ordinal].River.Hydraulic.Edge.Flow;
                    junction = new[] { a.From, a.To }.Intersect(new[] { b.From, b.To }).Single();
                }
                else
                {
                    var river = l.A.Kind == FoundationAquaticLocationKind.RiverEdge ? l.A : l.B;
                    junction = rates[river.Ordinal].River.Hydraulic.Edge.Flow.To;
                }
                ab = checked(Half(l.A, junction, true) + Half(l.B, junction, false));
                ba = checked(Half(l.B, junction, true) + Half(l.A, junction, false));
            }
            links.Add(new(FoundationMixedLocation.Water(l.A), FoundationMixedLocation.Water(l.B),
                FoundationMixedFreightLinkKind.Aquatic, ab, ba, ulong.MaxValue));
        }
        return new(topology, thermal, directional, locations, links.ToArray());
    }

    public FoundationSpillMixedRoute? FindRoute(FoundationMixedLocation origin,
        FoundationMixedLocation destination, bool groundOnly = false)
    {
        if (!_indices.TryGetValue(origin, out int start) || !_indices.TryGetValue(destination, out int end))
            throw new ArgumentException("Unknown endpoint.");
        if (groundOnly && (origin.Kind != FoundationMixedLocationKind.GroundTile || destination.Kind != FoundationMixedLocationKind.GroundTile))
            throw new ArgumentException("Ground-only route requires ground endpoints.");
        var dist = new ulong?[Locations.Count];
        var prev = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var via = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var queue = new PriorityQueue<int, (ulong Cost, int Node)>();
        dist[start] = 0;
        queue.Enqueue(start, (0, start));
        while (queue.TryDequeue(out int at, out var p))
        {
            if (dist[at] != p.Cost) continue;
            if (at == end) break;
            foreach (var (to, link, cost) in _adj[at])
            {
                if (groundOnly && Links[link].Kind != FoundationMixedFreightLinkKind.Ground) continue;
                ulong next = checked(p.Cost + cost);
                if (dist[to].HasValue && dist[to]!.Value <= next) continue;
                dist[to] = next; prev[to] = at; via[to] = link;
                queue.Enqueue(to, (next, to));
            }
        }
        if (!dist[end].HasValue) return null;
        var path = new List<FoundationSpillMixedLink>();
        for (int at = end; at != start; at = prev[at]) path.Add(Links[via[at]]);
        path.Reverse();
        return new(dist[end]!.Value, Array.AsReadOnly(path.ToArray()));
    }
}
