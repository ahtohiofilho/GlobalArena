using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Whole-effort natural mineral output. Mineralized area is retained
/// as a distinct geological measure, not an output multiplier.</summary>
public readonly record struct FoundationMineralProductionQuote(
    FoundationMineralId Mineral, CommodityId Commodity, long AreaPico,
    int GradeMicro, ulong WholeTurnOutputMicro);

/// <summary>Read-only natural production contract for a mineral-signed world.
/// The same base yield and concentration response apply to all minerals.
/// No owner, market price, route, capital, or labor allocation is inferred.
/// This policy is not yet installed in the persistent worker scheduler.</summary>
public sealed class FoundationMineralProductionPolicy
{
    private readonly FoundationFineFirstPhysicalGeography _geography;
    public RuntimeWorldBinding WorldBinding { get; }
    internal FoundationFineFirstPhysicalGeography Geography => _geography;
    public ulong BaseWholeTurnOutputMicro { get; }

    public FoundationMineralProductionPolicy(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, RuntimeWorldBinding binding,
        ulong baseWholeTurnOutputMicro)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(binding);
        if (baseWholeTurnOutputMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(baseWholeTurnOutputMicro));
        if (!binding.HasMineralWorldIdentity)
            throw new ArgumentException("Mineral production requires a mineral-signed world.", nameof(binding));
        var identity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography);
        if (binding != RuntimeWorldBinding.FromFineFirst(world, incidence, geography, identity))
            throw new ArgumentException("Mineral production cannot use foreign world geography.", nameof(binding));
        _geography = geography;
        WorldBinding = binding;
        BaseWholeTurnOutputMicro = baseWholeTurnOutputMicro;
    }

    public FoundationMineralProductionQuote Resolve(PhysicalTacticalTileId node, FoundationMineralId mineral)
    {
        CommodityId commodity = FoundationMineralCommodityCatalog.CommodityFor(mineral);
        if (!node.IsValid || node.FineGoldbergParameters != _geography.FineParameters ||
            node.FineStrategicCellId.Value > (ulong)_geography.FineElevationRaw.Count)
            throw new ArgumentOutOfRangeException(nameof(node));
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        var potential = _geography.Minerals.GetTerrestrial(index, mineral);
        ulong output = checked((ulong)((UInt128)BaseWholeTurnOutputMicro *
            (uint)potential.PeakGradeMicro / (uint)FoundationPlanetaryMineralField.Scale));
        return new(mineral, commodity, potential.AreaPico, potential.PeakGradeMicro, output);
    }

    /// <summary>Primitive technical output, independent of stone capital.
    /// Mineral-specific invested capital will be supplied by its own ledger
    /// in a subsequent revision, not borrowed from generic Mining.</summary>
    internal (CommodityId Commodity, ulong WholeTurnOutput) ResolvePrimitive(
        PhysicalTacticalTileId node, FoundationMineralId mineral)
    {
        var natural = Resolve(node, mineral);
        return (natural.Commodity, FoundationTechnicalProductionCatalog.For(natural.Commodity)
            .Output(natural.WholeTurnOutputMicro, 0UL));
    }

    // Opening-only owner capital. The older three-pool opt-in fixtures
    // remain primitive; the full ledger must use the same technical K.
    internal (CommodityId Commodity, ulong WholeTurnOutput) ResolveWithCapital(
        WorldState opening, CivilizationId owner, PhysicalTacticalTileId node, FoundationMineralId mineral)
    {
        if (opening.WorldBinding != WorldBinding)
            throw new InvalidOperationException("Foreign mineral production world.");
        if (!opening.ProductiveInfrastructure.HasMineralReferences)
            return ResolvePrimitive(node, mineral);
        var natural = Resolve(node, mineral);
        var technical = FoundationTechnicalProductionCatalog.For(natural.Commodity);
        var capital = opening.ProductiveInfrastructure.Read(new FoundationProductiveTarget(
            node, FoundationProductiveActivity.Mining, mineral));
        if (capital.ReferenceMoneyMicro != technical.ReferenceCapitalMoneyMicro)
            throw new InvalidOperationException("Mineral reference differs from technical profile.");
        ulong invested = capital.ReservedOwner == owner ? capital.ActivatedCapitalMoneyMicro : 0UL;
        return (natural.Commodity, technical.Output(natural.WholeTurnOutputMicro, invested));
    }

    /// <summary>Natural candidates only, in canonical mineral order.
    /// Ownership, visibility and assignment admission belong to callers.
    /// Marine and absent minerals cannot enter this enumeration.</summary>
    public IReadOnlyList<FoundationMineralProductionQuote> AvailableAt(PhysicalTacticalTileId node) =>
        Array.AsReadOnly(FoundationMineralCommodityCatalog.Minerals
            .Select(m => Resolve(node, m))
            .Where(q => q.WholeTurnOutputMicro > 0UL).ToArray());
}
