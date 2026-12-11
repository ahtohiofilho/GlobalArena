using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached hypothetical cargo on a known land leg.</summary>
public sealed record SuefGroundCargoLeg(IReadOnlyList<PhysicalTacticalTileId> Tiles, ulong CargoMicro);

/// <summary>Detached hypothetical cargo between potential bank accesses.</summary>
public sealed record SuefAquaticCargoLeg(FoundationAquaticBankAccess Entry,
    IReadOnlyList<FoundationAquaticLocation> WaterLeg, FoundationAquaticBankAccess Exit, ulong CargoMicro);

/// <summary>LAB-07A adapter onto existing direction-independent finite resource keys.
/// One traversal adds cargo once to each consumed physical resource. Repeated
/// traversals are real extra load, not a duplicated asset. Ocean legs do not
/// have finite congestion resources; consolidation is a separate ledger.
/// Inputs are hypothetical, not settled deliveries or operating permission.
/// Keys are scoped to this integrated surface, not persisted world identity.</summary>
public sealed class SuefPhysicalLoadProbe
{
    private readonly SuefPhysicalInfrastructureCandidate _ground;
    private readonly SuefAquaticContinuityProbe _aquatic;

    public SuefPhysicalLoadProbe(SuefRetentionIntegratedCandidate surface, long cutoffRaw)
    {
        _ground = new SuefPhysicalInfrastructureCandidate(surface);
        _aquatic = new SuefAquaticContinuityProbe(surface, cutoffRaw);
    }

    public IReadOnlyList<FoundationLogisticsResourceLoad> Project(
        SuefMovementExplorationCandidate scout, IEnumerable<SuefGroundCargoLeg> ground,
        IEnumerable<SuefAquaticCargoLeg> aquatic) =>
        ProjectCore(scout, ground, aquatic, null);

    // Existing finite resource identities feed the universal memory policy;
    // open water adds learning resources only. No capacity is invented.
    internal (IReadOnlyList<FoundationLogisticsResourceLoad> Finite,
        IReadOnlyDictionary<FoundationUseConsolidationKey, ulong> Observed)
        ProjectWithConsolidation(SuefMovementExplorationCandidate scout,
            IEnumerable<SuefGroundCargoLeg> ground, IEnumerable<SuefAquaticCargoLeg> aquatic)
    {
        var memory = new Dictionary<FoundationUseConsolidationKey, ulong>();
        var finite = ProjectCore(scout, ground, aquatic, memory);
        foreach (var row in finite)
            memory.Add(FoundationUniversalUseConsolidationPreview.Finite(row.Resource), row.CargoMicro);
        return (finite, new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationUseConsolidationKey, ulong>(
            memory.OrderBy(p => p.Key.Kind).ThenBy(p => p.Key.Primary).ThenBy(p => p.Key.Secondary)
                .ToDictionary(p => p.Key, p => p.Value)));
    }

    private IReadOnlyList<FoundationLogisticsResourceLoad> ProjectCore(
        SuefMovementExplorationCandidate scout, IEnumerable<SuefGroundCargoLeg> ground,
        IEnumerable<SuefAquaticCargoLeg> aquatic,
        Dictionary<FoundationUseConsolidationKey, ulong>? memory)
    {
        ArgumentNullException.ThrowIfNull(scout);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(aquatic);
        var totals = new Dictionary<FoundationLogisticsResourceKey, ulong>();
        void Add(FoundationLogisticsResourceKey key, ulong cargo) =>
            totals[key] = checked(totals.GetValueOrDefault(key) + cargo);
        void Port(FoundationAquaticBankAccess access, ulong cargo)
        {
            var kind = access.Water.Kind == FoundationAquaticLocationKind.RiverEdge
                ? FoundationLogisticsResourceKind.RiverBankAccess : FoundationLogisticsResourceKind.MaritimeAccess;
            Add(new(kind, access.Land.Value, access.Water.Ordinal), cargo);
        }
        foreach (var leg in ground)
        {
            if (leg is null || leg.Tiles is null || leg.Tiles.Count < 2 || leg.CargoMicro == 0)
                throw new ArgumentException("Invalid hypothetical land cargo leg.", nameof(ground));
            for (int i = 1; i < leg.Tiles.Count; i++)
            {
                var edge = _ground.KnownFootprint(scout, new[] { leg.Tiles[i - 1], leg.Tiles[i] }).Single();
                Add(new(FoundationLogisticsResourceKind.GroundCrossing, edge.FineStrategicEdgeId.Value), leg.CargoMicro);
            }
        }
        foreach (var leg in aquatic)
        {
            if (leg is null || leg.WaterLeg is null || leg.CargoMicro == 0 ||
                !_aquatic.IsPotentialVoyage(leg.Entry, leg.WaterLeg, leg.Exit))
                throw new ArgumentException("Invalid hypothetical aquatic cargo leg.", nameof(aquatic));
            Port(leg.Entry, leg.CargoMicro);
            for (int i = 1; i < leg.WaterLeg.Count; i++)
            {
                var from = leg.WaterLeg[i - 1];
                var to = leg.WaterLeg[i];
                var join = _aquatic.LinkBetween(from, to)!;
                foreach (var half in join.RiverHalves)
                    Add(new(FoundationLogisticsResourceKind.RiverHalfReach, half.Edge.Value, half.Endpoint.Value), leg.CargoMicro);
                if (memory is null) continue;
                // Same existing typed, direction-independent key convention.
                // Geometry has already validated this exact link. Open lake
                // tiles provisionally use the same water-memory abstraction.
                FoundationUseConsolidationKey? key = null;
                if (join.OpenWaterBorder.HasValue)
                    key = new(FoundationUseConsolidationKind.OpenSeaEdge,
                        Math.Min(from.Ordinal, to.Ordinal), Math.Max(from.Ordinal, to.Ordinal));
                else if (from.Kind != to.Kind)
                    key = new(FoundationUseConsolidationKind.MouthSeaHalf,
                        from.Kind == FoundationAquaticLocationKind.RiverEdge ? from.Ordinal : to.Ordinal,
                        from.Kind == FoundationAquaticLocationKind.SeaTile ? from.Ordinal : to.Ordinal);
                if (key is { } k)
                    memory[k] = checked(memory.GetValueOrDefault(k) + leg.CargoMicro);
            }
            Port(leg.Exit, leg.CargoMicro);
        }
        return Array.AsReadOnly(totals.OrderBy(p => p.Key.Kind).ThenBy(p => p.Key.Primary)
            .ThenBy(p => p.Key.Secondary).Select(p => new FoundationLogisticsResourceLoad(p.Key, p.Value)).ToArray());
    }
}
