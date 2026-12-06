using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public enum FoundationMaritimeAutonomyLaw : byte
{
    OriginCapabilityInRateAndAutonomy = 1,
    OriginCapabilityInRateOnly = 2
}

/// <summary>Detached arithmetic. D and A0 are half logical sea edges;
/// result is half-money-micro per whole cargo. No hard range or sea congestion.</summary>
public static class FoundationMaritimeAutonomyPreview
{
    public const ulong CapabilityScale = FoundationInfrastructureCapitalResponse.PrimitiveEfficiencyScale;
    public static ulong Capability(ulong activatedCapital, ulong constructionReference) =>
        FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            CapabilityScale, activatedCapital, constructionReference);

    public static ulong Quote(ulong seaReferenceUnitCostMicro, ulong distanceHalfEdges,
        ulong referenceAutonomyHalfEdges, ulong capabilityMicro, FoundationMaritimeAutonomyLaw law)
    {
        if (seaReferenceUnitCostMicro == 0UL || referenceAutonomyHalfEdges == 0UL ||
            capabilityMicro < CapabilityScale || !Enum.IsDefined(law))
            throw new ArgumentOutOfRangeException(nameof(referenceAutonomyHalfEdges));
        if (distanceHalfEdges == 0UL) return 0UL;
        BigInteger c = seaReferenceUnitCostMicro, d = distanceHalfEdges;
        BigInteger a = referenceAutonomyHalfEdges, f = capabilityMicro, s = CapabilityScale;
        // c0*D/F*(1+D/(A0*F)), or comparison without the second F.
        BigInteger g = law == FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy ? f : s;
        BigInteger divisor = a * f * g;
        BigInteger numerator = c * d * s * (a * g + d * s);
        return checked((ulong)((numerator + divisor - BigInteger.One) / divisor));
    }
}

public sealed record FoundationMaritimeLegQuote(
    FoundationAquaticBankAccess Origin, FoundationAquaticBankAccess Destination,
    ulong DistanceHalfEdges, ulong OriginCapabilityMicro,
    ulong DeparturePhysicalHalfMicro, ulong ArrivalPhysicalHalfMicro,
    ulong DepartureTariffHalfMicro, ulong ArrivalTariffHalfMicro,
    ulong SeaPhysicalHalfMicro, IReadOnlyList<FoundationSpillMixedLink> SeaWitness)
{
    public ulong PhysicalHalfMicro => checked(DeparturePhysicalHalfMicro + SeaPhysicalHalfMicro + ArrivalPhysicalHalfMicro);
    public ulong TariffHalfMicro => checked(DepartureTariffHalfMicro + ArrivalTariffHalfMicro);
    public ulong TotalHalfMicro => checked(PhysicalHalfMicro + TariffHalfMicro);
}

/// <summary>Snapshot-bound detached coastal leg index. Monotone leg price
/// makes uniform sea-distance BFS exact for a fixed pair. Cache one origin
/// tree, not all pairs. Not a general mixed solver or settlement evidence.</summary>
public sealed class FoundationMaritimeLegIndex
{
    private readonly Dictionary<FoundationAquaticBankAccess, FoundationSpillMixedLink> _ports;
    private readonly Dictionary<ulong, List<(ulong To, FoundationSpillMixedLink Link)>> _adj;
    private readonly Dictionary<FoundationAquaticBankAccess, ulong> _capabilities;
    private readonly ulong _seaReference, _autonomy;
    private readonly FoundationMaritimeAutonomyLaw _law;
    private Dictionary<ulong, (ulong Parent, FoundationSpillMixedLink Link)> _previous = new();
    private Dictionary<ulong, ulong> _distances = new();
    private ulong? _origin;
    public int SearchCount { get; private set; }
    public int LastVisitedSeaTiles { get; private set; }
    public IReadOnlyList<FoundationAquaticBankAccess> Ports { get; }
    internal FoundationSpillMixedFreightPreview Graph { get; }

    private FoundationMaritimeLegIndex(FoundationSpillMixedFreightPreview graph, WorldState snapshot,
        ulong seaReference, ulong autonomy, FoundationMaritimeAutonomyLaw law)
    {
        _ = FoundationMaritimeAutonomyPreview.Quote(seaReference, 0, autonomy,
            FoundationMaritimeAutonomyPreview.CapabilityScale, law);
        Graph = graph;
        _seaReference = seaReference; _autonomy = autonomy; _law = law;
        _ports = graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.PortAccess &&
                l.PortAccess is { } p && p.Water.Kind == FoundationAquaticLocationKind.SeaTile)
            .ToDictionary(l => l.PortAccess!.Value);
        Ports = Array.AsReadOnly(_ports.Keys.OrderBy(p => p.Land.Value).ThenBy(p => p.Water.Ordinal).ToArray());
        var inventory = snapshot.Transport.Edges.ToDictionary(e => e.Edge);
        _capabilities = _ports.ToDictionary(p => p.Key, p =>
        {
            var asset = inventory[p.Value.InventoryEdge ??
                throw new InvalidOperationException("Maritime port requires real coastal inventory.")];
            return FoundationMaritimeAutonomyPreview.Capability(asset.CommittedInvestmentMoneyMicro ?? 0UL,
                asset.NaturalConstructionCostMoneyMicro ??
                    throw new InvalidOperationException("Missing port construction reference."));
        });
        _adj = graph.Locations.Where(l => l.Kind == FoundationMixedLocationKind.SeaTile)
            .ToDictionary(l => l.Ordinal, _ => new List<(ulong To, FoundationSpillMixedLink Link)>());
        foreach (var link in graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.Aquatic &&
            l.A.Kind == FoundationMixedLocationKind.SeaTile && l.B.Kind == FoundationMixedLocationKind.SeaTile))
        {
            if (link.SellerTariffHalfMicro != 0UL || link.AtoBHalfMicro != checked(2UL * seaReference) ||
                link.BtoAHalfMicro != link.AtoBHalfMicro)
                throw new InvalidOperationException("Expected uniform uncharged open-sea adjacency.");
            _adj[link.A.Ordinal].Add((link.B.Ordinal, link));
            _adj[link.B.Ordinal].Add((link.A.Ordinal, link));
        }
        foreach (var neighbors in _adj.Values) neighbors.Sort((a,b) => a.To.CompareTo(b.To));
    }

    public static FoundationMaritimeLegIndex FromSnapshot(WorldState snapshot, WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operating, FoundationMonetaryConstructionPolicy monetary,
        CivilizationId seller, ulong referenceAutonomyHalfEdges, FoundationMaritimeAutonomyLaw law)
    {
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot, world, incidence, geography,
            operating, monetary, seller);
        return new(graph, snapshot, operating.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
            referenceAutonomyHalfEdges, law);
    }

    private void EnsureOrigin(ulong origin)
    {
        if (_origin == origin) return;
        _previous = new();
        _distances = new() { [origin] = 0UL };
        var queue = new Queue<ulong>();
        queue.Enqueue(origin);
        while (queue.TryDequeue(out ulong at))
        {
            foreach (var (next, link) in _adj[at])
            {
                if (!_distances.TryAdd(next, checked(_distances[at] + 2UL))) continue;
                _previous.Add(next, (at, link));
                queue.Enqueue(next);
            }
        }
        _origin = origin;
        SearchCount = checked(SearchCount + 1);
        LastVisitedSeaTiles = _distances.Count;
    }

    private (ulong Distance, ulong Capability, ulong Departure, ulong Arrival,
        ulong DepartureTariff, ulong ArrivalTariff, ulong Sea)? Price(
        FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (origin.Land == destination.Land || !_ports.TryGetValue(origin, out var departure) ||
            !_ports.TryGetValue(destination, out var arrival))
            throw new ArgumentException("Distinct real coastal land terminals required.");
        EnsureOrigin(origin.Water.Ordinal);
        if (!_distances.TryGetValue(destination.Water.Ordinal, out ulong distance)) return null;
        ulong capability = _capabilities[origin];
        return (distance, capability,
            departure.A.Kind == FoundationMixedLocationKind.GroundTile ? departure.AtoBHalfMicro : departure.BtoAHalfMicro,
            arrival.A.Kind == FoundationMixedLocationKind.SeaTile ? arrival.AtoBHalfMicro : arrival.BtoAHalfMicro,
            departure.SellerTariffHalfMicro, arrival.SellerTariffHalfMicro,
            FoundationMaritimeAutonomyPreview.Quote(_seaReference, distance, _autonomy, capability, _law));
    }

    // Scalar only: no witness allocation for losing candidate arcs.
    internal ulong? PriceHalfMicro(FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (Price(origin, destination) is not { } p) return null;
        return checked(p.Departure + p.Arrival + p.DepartureTariff + p.ArrivalTariff + p.Sea);
    }

    public FoundationMaritimeLegQuote? Quote(FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (Price(origin, destination) is not { } p) return null;
        var path = new List<FoundationSpillMixedLink>();
        ulong at = destination.Water.Ordinal;
        while (at != origin.Water.Ordinal)
        {
            var step = _previous[at];
            path.Add(step.Link);
            at = step.Parent;
        }
        path.Reverse();
        var quote = new FoundationMaritimeLegQuote(origin, destination, p.Distance, p.Capability,
            p.Departure, p.Arrival, p.DepartureTariff, p.ArrivalTariff, p.Sea,
            Array.AsReadOnly(path.ToArray()));
        _ = quote.TotalHalfMicro;
        return quote;
    }
}
