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

    // Distance in existing geometric micro units of a nominal half-edge.
    // Integer routes are bit-identical to the original autonomy law.
    // No intermediate monetary rounding or floating-point accumulation.
    internal const ulong DistanceScale=1_000_000UL;
    internal static ulong QuoteFractional(ulong seaReferenceUnitCostMicro,ulong distanceQuanta,
        ulong referenceAutonomyHalfEdges,ulong capabilityMicro,FoundationMaritimeAutonomyLaw law)
    {
        if(seaReferenceUnitCostMicro==0||referenceAutonomyHalfEdges==0||
            capabilityMicro<CapabilityScale||!Enum.IsDefined(law))
            throw new ArgumentOutOfRangeException(nameof(referenceAutonomyHalfEdges));
        if(distanceQuanta%DistanceScale==0)
            return Quote(seaReferenceUnitCostMicro,distanceQuanta/DistanceScale,
                referenceAutonomyHalfEdges,capabilityMicro,law);
        BigInteger c=seaReferenceUnitCostMicro,d=distanceQuanta,q=DistanceScale;
        BigInteger a=referenceAutonomyHalfEdges,f=capabilityMicro,s=CapabilityScale;
        BigInteger g=law==FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy?f:s;
        BigInteger divisor=a*f*g*q*q;
        BigInteger numerator=c*d*s*(a*g*q+d*s);
        return checked((ulong)((numerator+divisor-1)/divisor));
    }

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

/// <summary>Stationary stop after exactly this many actual aquatic links.
/// Its access identifies a coastal resource, not a traversed land link.
/// This witness requires separate audit before economic use.</summary>
public sealed record FoundationCoastalScaleWitness(int AfterAquaticLinks,
    FoundationAquaticBankAccess Access,ulong PhysicalHalfMicro,ulong TariffHalfMicro);

public sealed record FoundationMaritimeLegQuote(
    FoundationAquaticBankAccess Origin, FoundationAquaticBankAccess Destination,
    ulong DistanceHalfEdges, ulong OriginCapabilityMicro,
    ulong DeparturePhysicalHalfMicro, ulong ArrivalPhysicalHalfMicro,
    ulong DepartureTariffHalfMicro, ulong ArrivalTariffHalfMicro,
    ulong SeaPhysicalHalfMicro, IReadOnlyList<FoundationSpillMixedLink> SeaWitness,
    ulong RiverPhysicalHalfMicro = 0UL)
{
    public ulong SeaConsolidationHalfMicro { get; init; }
    public IReadOnlyList<FoundationCoastalScaleWitness> CoastalScales { get; init; } =
        Array.Empty<FoundationCoastalScaleWitness>();
    public ulong PhysicalHalfMicro => checked(DeparturePhysicalHalfMicro + SeaPhysicalHalfMicro + RiverPhysicalHalfMicro +
        SeaConsolidationHalfMicro + ArrivalPhysicalHalfMicro +
        CoastalScales.Aggregate(0UL,(sum,p)=>checked(sum+p.PhysicalHalfMicro)));
    // Legacy SeaWitness name retained; in river-enabled mode it contains the entire aquatic path.
    public IReadOnlyList<FoundationSpillMixedLink> AquaticWitness => SeaWitness;
    public ulong TariffHalfMicro => checked(DepartureTariffHalfMicro + ArrivalTariffHalfMicro +
        CoastalScales.Aggregate(0UL,(sum,p)=>checked(sum+p.TariffHalfMicro)));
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
    private readonly FoundationAquaticServiceSearch? _aquatic;
    public bool IncludesRiverNavigation => _aquatic is not null;
    public int LastAquaticLabelCount => _aquatic?.LastLabelCount ?? 0;
    public int SearchCount { get; private set; }
    public int LastVisitedSeaTiles { get; private set; }
    public IReadOnlyList<FoundationAquaticBankAccess> Ports { get; }
    internal FoundationSpillMixedFreightPreview Graph { get; }

    internal FoundationMaritimeLegIndex(FoundationSpillMixedFreightPreview graph, WorldState snapshot,
        ulong seaReference, ulong autonomy, FoundationMaritimeAutonomyLaw law, bool includeRiverNavigation,
        bool allowSeaConsolidation = false)
    {
        if (allowSeaConsolidation && !includeRiverNavigation)
            throw new ArgumentException("Nonuniform sea costs require the exact aquatic frontier.");
        _ = FoundationMaritimeAutonomyPreview.Quote(seaReference, 0, autonomy,
            FoundationMaritimeAutonomyPreview.CapabilityScale, law);
        Graph = graph;
        _seaReference = seaReference; _autonomy = autonomy; _law = law;
        _ports = graph.Links.Where(l => l.Kind == FoundationMixedFreightLinkKind.PortAccess &&
                l.PortAccess is { } p && (includeRiverNavigation || p.Water.Kind == FoundationAquaticLocationKind.SeaTile))
            .ToDictionary(l => l.PortAccess!.Value);
        Ports = Array.AsReadOnly(_ports.Keys.OrderBy(p => p.Land.Value).ThenBy(p => p.Water.Kind).ThenBy(p => p.Water.Ordinal).ToArray());
        var inventory = snapshot.Transport.Edges.ToDictionary(e => e.Edge);
        _capabilities = _ports.ToDictionary(p => p.Key, p =>
        {
            if (p.Key.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
                return FoundationMaritimeAutonomyPreview.CapabilityScale; // no authoritative river-bank capital yet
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
            if (link.SellerTariffHalfMicro != 0UL || link.AtoBHalfMicro < checked(2UL * seaReference) ||
                (!allowSeaConsolidation && link.AtoBHalfMicro != checked(2UL * seaReference)) ||
                link.BtoAHalfMicro != link.AtoBHalfMicro)
                throw new InvalidOperationException("Expected uniform uncharged open-sea adjacency.");
            _adj[link.A.Ordinal].Add((link.B.Ordinal, link));
            _adj[link.B.Ordinal].Add((link.A.Ordinal, link));
        }
        foreach (var neighbors in _adj.Values) neighbors.Sort((a,b) => a.To.CompareTo(b.To));
        if (includeRiverNavigation)
            _aquatic = new FoundationAquaticServiceSearch(graph, seaReference, autonomy, law,allowSeaConsolidation);
    }

    public static FoundationMaritimeLegIndex FromSnapshot(WorldState snapshot, WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operating, FoundationMonetaryConstructionPolicy monetary,
        CivilizationId seller, ulong referenceAutonomyHalfEdges, FoundationMaritimeAutonomyLaw law,
        bool includeRiverNavigation = false)
    {
        var graph = FoundationSpillMixedFreightPreview.FromSnapshot(snapshot, world, incidence, geography,
            operating, monetary, seller);
        return new(graph, snapshot, operating.Sea.FreePhysicalCostMicroPerWholeCargoUnit,
            referenceAutonomyHalfEdges, law, includeRiverNavigation);
    }

    // Read-only frozen pricing inputs for independent witness audit.
    internal FoundationSpillMixedLink Terminal(FoundationAquaticBankAccess access) =>
        _ports.TryGetValue(access, out var link) ? link :
            throw new InvalidOperationException("Unknown service terminal.");
    // Same membership as Ports, without scanning the ordered public roster.
    internal bool ContainsTerminal(FoundationAquaticBankAccess access) => _ports.ContainsKey(access);
    internal ulong OriginCapability(FoundationAquaticBankAccess access) => _capabilities[access];
    internal ulong SeaReference => _seaReference;
    internal ulong SeaQuote(ulong distance, ulong capability) =>
        FoundationMaritimeAutonomyPreview.Quote(_seaReference, distance, _autonomy, capability, _law);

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
        ulong DepartureTariff, ulong ArrivalTariff, ulong Sea, ulong River, ulong SeaConsolidation)? Price(
        FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (origin.Land == destination.Land || !_ports.TryGetValue(origin, out var departure) ||
            !_ports.TryGetValue(destination, out var arrival))
            throw new ArgumentException("Distinct real aquatic land terminals required.");
        ulong capability = _capabilities[origin];
        ulong distance, river = 0UL, seaConsolidation = 0UL;
        if (_aquatic is not null)
        {
            if (_aquatic.EnsureOrigin(origin.Water, capability)) SearchCount = checked(SearchCount + 1);
            if (_aquatic.Best(destination.Water) is not { } best) return null;
            distance = best.DistanceHalfEdges;
            seaConsolidation = best.SeaConsolidationHalfMicro;
            river = checked(best.RiverHalfMicro-seaConsolidation);
        }
        else
        {
            EnsureOrigin(origin.Water.Ordinal);
            if (!_distances.TryGetValue(destination.Water.Ordinal, out distance)) return null;
        }
        return (distance, capability,
            departure.A.Kind == FoundationMixedLocationKind.GroundTile ? departure.AtoBHalfMicro : departure.BtoAHalfMicro,
            arrival.A.Kind == FoundationMixedLocationKind.SeaTile ? arrival.AtoBHalfMicro : arrival.BtoAHalfMicro,
            departure.SellerTariffHalfMicro, arrival.SellerTariffHalfMicro,
            FoundationMaritimeAutonomyPreview.Quote(_seaReference, distance, _autonomy, capability, _law), river,seaConsolidation);
    }

    // Scalar only: no witness allocation for losing candidate arcs.
    internal ulong? PriceHalfMicro(FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (Price(origin, destination) is not { } p) return null;
        return checked(p.Departure + p.Arrival + p.DepartureTariff + p.ArrivalTariff + p.Sea + p.River + p.SeaConsolidation);
    }

    public FoundationMaritimeLegQuote? Quote(FoundationAquaticBankAccess origin, FoundationAquaticBankAccess destination)
    {
        if (Price(origin, destination) is not { } p) return null;
        IReadOnlyList<FoundationSpillMixedLink> path;
        if (_aquatic is not null)
            path = _aquatic.Witness(destination.Water);
        else
        {
            var sea = new List<FoundationSpillMixedLink>();
            ulong at = destination.Water.Ordinal;
            while (at != origin.Water.Ordinal)
            {
                var step = _previous[at];
                sea.Add(step.Link);
                at = step.Parent;
            }
            sea.Reverse();
            path = Array.AsReadOnly(sea.ToArray());
        }
        var quote = new FoundationMaritimeLegQuote(origin, destination, p.Distance, p.Capability,
            p.Departure, p.Arrival, p.DepartureTariff, p.ArrivalTariff, p.Sea,
            path, p.River) { SeaConsolidationHalfMicro = p.SeaConsolidation };
        _ = quote.TotalHalfMicro;
        return quote;
    }
}
