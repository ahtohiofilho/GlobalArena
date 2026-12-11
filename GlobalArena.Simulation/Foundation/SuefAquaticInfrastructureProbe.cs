using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Geographical potential only. Land crossing, longitudinal river
/// halves and bank accesses are distinct resources even on one border.
/// Identity is scoped by the containing integrated surface.</summary>
public sealed record SuefAquaticBorderObservation(
    PhysicalTacticalEdgeId Border, bool IsLandCrossing, bool IsOpenWaterCrossing,
    IReadOnlyList<FoundationAquaticPortQuote> PotentialPorts,
    IReadOnlyList<FoundationRiverHalfReachKey> RiverHalves);

/// <summary>LAB-06D detached inspection of potential port sites and river
/// resource identities after integrated retention. No operational naval
/// graph, navigation eligibility, ownership, new capital stock or ice policy.</summary>
public sealed class SuefAquaticInfrastructureProbe
{
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly StrategicTopology _topology;
    private readonly HashSet<StrategicEdgeId> _materialized;
    private readonly FoundationNaturalTransportCostBand _coast;
    private readonly ulong _referenceMoney;

    public SuefAquaticInfrastructureProbe(SuefRetentionIntegratedCandidate surface,
        long cutoffRaw, FoundationNaturalTransportSeedingPolicy operation,
        FoundationMonetaryConstructionPolicy money)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(money);
        if (operation.Coast.CargoMicroAtReferenceLoad == ulong.MaxValue)
            throw new ArgumentException("Port access requires finite reference capacity.", nameof(operation));
        _surface = surface;
        _topology = surface.Source.World.PhysicalTopology;
        _materialized = surface.MaterializedRivers(cutoffRaw).Select(x => x.Residual.Edge).ToHashSet();
        _coast = operation.Coast;
        _referenceMoney = money.CoastBaseCostMoneyMicro;
    }

    public SuefAquaticBorderObservation Inspect(PhysicalTacticalEdgeId border)
    {
        if (!border.IsValid || border.FineGoldbergParameters != _topology.Parameters)
            throw new ArgumentException("Border must belong to this physical topology.", nameof(border));
        var edge = _topology.Edges[checked((int)border.FineStrategicEdgeId.Value - 1)];
        var a = edge.IncidentCellIds[0];
        var b = edge.IncidentCellIds[1];
        var sa = _surface.SurfaceAt(a);
        var sb = _surface.SurfaceAt(b);
        bool land = sa == FoundationFineSurfaceKind.Land && sb == FoundationFineSurfaceKind.Land;
        bool open = sa == FoundationFineSurfaceKind.OpenWater && sb == FoundationFineSurfaceKind.OpenWater;
        var ports = new List<FoundationAquaticPortQuote>();
        var halves = new List<FoundationRiverHalfReachKey>();
        void Port(StrategicCellId bank, FoundationAquaticLocation water) =>
            ports.Add(new(new FoundationAquaticBankAccess(bank, water),
                _coast.FreePhysicalCostMicroPerWholeCargoUnit, _referenceMoney,
                _coast.CargoMicroAtReferenceLoad));

        // Existing tagged SeaTile identity also denotes open lake tiles
        // in this detached potential. It does not imply ocean connectivity.
        if (sa == FoundationFineSurfaceKind.Land && sb == FoundationFineSurfaceKind.OpenWater)
            Port(a, FoundationAquaticLocation.Sea(b));
        else if (sb == FoundationFineSurfaceKind.Land && sa == FoundationFineSurfaceKind.OpenWater)
            Port(b, FoundationAquaticLocation.Sea(a));
        if (land && _materialized.Contains(edge.Id))
        {
            Port(a, FoundationAquaticLocation.River(edge.Id));
            Port(b, FoundationAquaticLocation.River(edge.Id));
            foreach (var endpoint in edge.IncidentVertexIds.OrderBy(v => v.Value))
                halves.Add(new(edge.Id, endpoint));
        }
        return new(border, land, open, Array.AsReadOnly(ports.OrderBy(p => p.Access.Land.Value).ToArray()),
            Array.AsReadOnly(halves.ToArray()));
    }
}
