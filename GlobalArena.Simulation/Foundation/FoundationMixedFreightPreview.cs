using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public enum FoundationMixedLocationKind : byte
{
    GroundTile = 1, SeaTile = 2, RiverEdge = 3
}

public readonly record struct FoundationMixedLocation(FoundationMixedLocationKind Kind, ulong Ordinal)
{
    public static FoundationMixedLocation Ground(StrategicCellId cell) =>
        new(FoundationMixedLocationKind.GroundTile, cell.Value);
    public static FoundationMixedLocation Water(FoundationAquaticLocation location) =>
        new(location.Kind switch
        {
            FoundationAquaticLocationKind.SeaTile => FoundationMixedLocationKind.SeaTile,
            FoundationAquaticLocationKind.RiverEdge => FoundationMixedLocationKind.RiverEdge,
            _ => throw new ArgumentOutOfRangeException(nameof(location))
        }, location.Ordinal);
}

public enum FoundationMixedFreightLinkKind : byte
{
    Ground = 1, PortAccess = 2, Aquatic = 3
}

/// <summary>Positive frozen physical quote, not a settlement or tariff.
/// Aquatic links are unbounded and cannot acquire congestion or capital.</summary>
public sealed record FoundationMixedFreightLink(
    FoundationMixedLocation A, FoundationMixedLocation B,
    FoundationMixedFreightLinkKind Kind, ulong UnitCostMicro,
    ulong ReferenceCargoMicro, StrategicEdgeId? GroundEdge = null,
    FoundationAquaticBankAccess? PortAccess = null);

public sealed record FoundationMixedFreightRoute(ulong UnitCostMicro,
    IReadOnlyList<FoundationMixedFreightLink> Links);

/// <summary>Detached natural/counterfactual freight comparison on the signed
/// topology. No waterfilling, treasury, runtime route receipts or boarding
/// authorization. Quotes are immutable for all searches on this graph.</summary>
public sealed class FoundationMixedFreightPreview
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public FoundationFineRiverThresholds Thresholds { get; }
    public IReadOnlyList<FoundationMixedLocation> Locations { get; }
    public IReadOnlyList<FoundationMixedFreightLink> Links { get; }
    private readonly Dictionary<FoundationMixedLocation, int> _indices;
    private readonly List<(int Next, int Link)>[] _adjacency;

    private FoundationMixedFreightPreview(FoundationFineFirstWorldgenIdentity identity,
        FoundationFineRiverThresholds thresholds, FoundationMixedLocation[] locations,
        FoundationMixedFreightLink[] links)
    {
        SourceIdentity = identity;
        Thresholds = thresholds;
        Locations = Array.AsReadOnly(locations);
        Links = Array.AsReadOnly(links);
        _indices = locations.Select((node, i) => (node, i)).ToDictionary(x => x.node, x => x.i);
        _adjacency = locations.Select(_ => new List<(int Next, int Link)>()).ToArray();
        for (int i = 0; i < links.Length; i++)
        {
            var a = _indices[links[i].A];
            var b = _indices[links[i].B];
            if (a == b || links[i].UnitCostMicro == 0UL)
                throw new InvalidOperationException("Invalid mixed freight link.");
            _adjacency[a].Add((b, i));
            _adjacency[b].Add((a, i));
        }
    }

    /// <summary>Experimental lagged port congestion uses the same historical
    /// surcharge function for every access, keyed independently per bank.
    /// Input load is a research observation, not authoritative settled history.</summary>
    public static ulong NextPortSurcharge(FoundationAquaticPortQuote port,
        ulong priorSurcharge, ulong observedCargo, uint smoothingDenominator)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (port.ReferenceCargoMicro == 0UL || port.ReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(port));
        return FoundationPhysicalLaggedFreightCyclePlanner.NextSurcharge(
            port.EffectiveUnitCostMicro, priorSurcharge, observedCargo,
            port.ReferenceCargoMicro, smoothingDenominator);
    }

    public static FoundationMixedFreightPreview Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy,
        FoundationExperimentalRiverFreightPolicy riverPolicy,
        FoundationAquaticPortPreview? hypotheticalPorts = null,
        IReadOnlyDictionary<FoundationAquaticBankAccess, ulong>? frozenPortSurcharges = null)
    {
        ArgumentNullException.ThrowIfNull(riverPolicy);
        var topology = FoundationFineAquaticTopology.Generate(world, incidence, geography, riverPolicy.Thresholds);
        var naturalPorts = FoundationAquaticPortPreview.Generate(topology, operatingPolicy, monetaryPolicy);
        var ports = hypotheticalPorts ?? naturalPorts;
        if (ports.SourceIdentity != topology.SourceIdentity || ports.Thresholds != topology.Thresholds ||
            !ports.Ports.Select(p => p.Access).SequenceEqual(topology.BankAccesses) ||
            !ports.Ports.Zip(naturalPorts.Ports).All(pair =>
                pair.First.NaturalUnitCostMicro == pair.Second.NaturalUnitCostMicro &&
                pair.First.ReferenceConstructionMoneyMicro == pair.Second.ReferenceConstructionMoneyMicro &&
                pair.First.ReferenceCargoMicro == pair.Second.ReferenceCargoMicro))
            throw new InvalidOperationException("Port preview belongs to a different world or policy.");
        var knownPorts = topology.BankAccesses.ToHashSet();
        if (frozenPortSurcharges is not null && frozenPortSurcharges.Keys.Any(key => !knownPorts.Contains(key)))
            throw new ArgumentException("Surcharge references unknown access.", nameof(frozenPortSurcharges));

        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, geography, operatingPolicy, monetaryPolicy, researchRiver: riverPolicy);
        var rows = natural.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var fine = incidence.FineTopology;
        var nodes = fine.Cells.Where(c => geography.CanTraverseOnFoot(checked((int)c.Id.Value - 1)))
            .Select(c => FoundationMixedLocation.Ground(c.Id))
            .Concat(topology.Locations.Select(FoundationMixedLocation.Water))
            .OrderBy(n => n.Kind).ThenBy(n => n.Ordinal).ToArray();
        var links = new List<FoundationMixedFreightLink>();
        foreach (var edge in fine.Edges)
        {
            var a = edge.IncidentCellIds[0];
            var b = edge.IncidentCellIds[1];
            if (geography.CrossingAtIndices(checked((int)a.Value - 1), checked((int)b.Value - 1))
                != FoundationFineTransportCrossingKind.Ground) continue;
            var row = rows[edge.Id];
            links.Add(new(FoundationMixedLocation.Ground(a), FoundationMixedLocation.Ground(b),
                FoundationMixedFreightLinkKind.Ground,
                FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row),
                row.CargoMicroAtReferenceLoad, GroundEdge: edge.Id));
        }
        foreach (var port in ports.Ports)
        {
            ulong surcharge = 0UL;
            frozenPortSurcharges?.TryGetValue(port.Access, out surcharge);
            links.Add(new(FoundationMixedLocation.Ground(port.Access.Land),
                FoundationMixedLocation.Water(port.Access.Water), FoundationMixedFreightLinkKind.PortAccess,
                checked(port.EffectiveUnitCostMicro + surcharge), port.ReferenceCargoMicro, PortAccess: port.Access));
        }
        foreach (var link in topology.Links)
            links.Add(new(FoundationMixedLocation.Water(link.A), FoundationMixedLocation.Water(link.B),
                FoundationMixedFreightLinkKind.Aquatic, operatingPolicy.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
                FoundationPhysicalEndogenousCongestionFeedback.UnboundedNaturalCargoCapacity));
        return new(topology.SourceIdentity, topology.Thresholds, nodes, links.ToArray());
    }

    /// <summary>Shortest physical freight for a whole cargo unit, with fixed
    /// positive weights and canonical tie ordering. Null means disconnected.
    /// A ground-only comparison never uses a port or water link.</summary>
    public FoundationMixedFreightRoute? FindRoute(FoundationMixedLocation origin,
        FoundationMixedLocation destination, bool groundOnly = false)
    {
        if (!_indices.TryGetValue(origin, out var start) || !_indices.TryGetValue(destination, out var end))
            throw new ArgumentException("Unknown mixed freight endpoint.");
        if (groundOnly && (origin.Kind != FoundationMixedLocationKind.GroundTile ||
            destination.Kind != FoundationMixedLocationKind.GroundTile))
            throw new ArgumentException("Ground-only route requires ground endpoints.");
        var costs = Enumerable.Repeat(ulong.MaxValue, Locations.Count).ToArray();
        var hops = Enumerable.Repeat(int.MaxValue, Locations.Count).ToArray();
        var previous = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var via = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var queue = new PriorityQueue<int, (ulong Cost, int Hops, int Node)>();
        costs[start] = 0UL;
        hops[start] = 0;
        queue.Enqueue(start, (0UL, 0, start));
        while (queue.TryDequeue(out var at, out var priority))
        {
            if (costs[at] != priority.Cost || hops[at] != priority.Hops) continue;
            if (at == end) break;
            foreach (var (next, index) in _adjacency[at])
            {
                var link = Links[index];
                if (groundOnly && link.Kind != FoundationMixedFreightLinkKind.Ground) continue;
                ulong cost = checked(costs[at] + link.UnitCostMicro);
                int count = checked(hops[at] + 1);
                if (cost > costs[next] || (cost == costs[next] && count > hops[next]) ||
                    (cost == costs[next] && count == hops[next] && previous[next] >= 0 && at >= previous[next]))
                    continue;
                costs[next] = cost;
                hops[next] = count;
                previous[next] = at;
                via[next] = index;
                queue.Enqueue(next, (cost, count, next));
            }
        }
        if (hops[end] == int.MaxValue) return null;
        var path = new List<FoundationMixedFreightLink>();
        for (int at = end; at != start; at = previous[at])
            path.Add(Links[via[at]]);
        path.Reverse();
        return new(costs[end], Array.AsReadOnly(path.ToArray()));
    }
}
