using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Candidate technical parameters, separate from geological yield
/// and worker demand. Immutable for the lifetime of the candidate profile.
/// No capital threshold is encoded.</summary>
public readonly record struct FoundationTechnicalProductionProfile(
    CommodityId Commodity, uint PrimitiveEfficiencyMicro, ulong ReferenceCapitalMoneyMicro)
{
    public ulong Output(ulong geographicReferenceMicro, ulong activatedCapitalMoneyMicro) =>
        FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            geographicReferenceMicro, activatedCapitalMoneyMicro,
            ReferenceCapitalMoneyMicro, PrimitiveEfficiencyMicro);
}

/// <summary>R238E.1D.2 industrial-scale candidate only; not yet selected by the game host.
/// All crops share the existing agricultural reference and pool.
/// The reference values below govern the curve, not a minimum project
/// price. No changes to natural geography or freight seeding.</summary>
public static class FoundationTechnicalProductionCatalog
{
    private static FoundationTechnicalProductionProfile P(uint id, uint efficiency, ulong reference) =>
        new(new CommodityId(id), efficiency, checked(reference * 1_000_000UL));

    public static IReadOnlyList<FoundationTechnicalProductionProfile> Profiles { get; } =
        Array.AsReadOnly(new[]
        {
            P(1, 600_000, 5), // Wood
            P(2, 500_000, 5), // Stone
            P(3, 1_000_000, 2), P(4, 1_000_000, 2), P(5, 1_000_000, 2),
            P(6, 1_000_000, 2), P(7, 1_000_000, 2), P(8, 1_000_000, 2),
            P(9, 150_000, 100), // Gold
            P(10, 100_000, 300), // Silver
            P(11, 60_000, 1_000), // Copper
            P(12, 100_000, 100), // Tin
            P(13, 80_000, 100), // Iron
            P(14, 120_000, 1_000), // Coal
            P(15, 1_000, 10_000), // PetroleumGas
            P(16, 2_000, 10_000), // Aluminum
            P(17, 120_000, 100), // Phosphate
            P(18, 500, 100_000), // Lithium
            P(19, 5_000, 3_000), // Nickel
            P(20, 100, 1_000_000) // Uranium
        });

    /// <summary>Full opt-in ledger references, with one shared crop pool.</summary>
    public static IReadOnlyList<FoundationProductiveReference> ProductiveReferences() =>
        ProductiveReferences(For(new CommodityId(3U)).ReferenceCapitalMoneyMicro);

    /// <summary>Explicit genesis reference for the shared agricultural pool.
    /// Other commodity references and primitive efficiencies remain unchanged.</summary>
    public static IReadOnlyList<FoundationProductiveReference> ProductiveReferences(ulong agricultureReferenceMoneyMicro) =>
        Array.AsReadOnly(new[]
        {
            new FoundationProductiveReference(FoundationProductiveActivity.Agriculture, agricultureReferenceMoneyMicro),
            new FoundationProductiveReference(FoundationProductiveActivity.Forestry, For(new CommodityId(1U)).ReferenceCapitalMoneyMicro),
            new FoundationProductiveReference(FoundationProductiveActivity.Mining, For(new CommodityId(2U)).ReferenceCapitalMoneyMicro)
        }.Concat(FoundationMineralCommodityCatalog.Minerals.Select(m =>
            new FoundationProductiveReference(FoundationProductiveActivity.Mining,
                For(FoundationMineralCommodityCatalog.CommodityFor(m)).ReferenceCapitalMoneyMicro, m))).ToArray());

    public static FoundationTechnicalProductionProfile For(CommodityId commodity)
    {
        if (!commodity.IsValid || commodity.Value > (uint)Profiles.Count)
            throw new ArgumentOutOfRangeException(nameof(commodity));
        return Profiles[checked((int)commodity.Value - 1)];
    }
}
