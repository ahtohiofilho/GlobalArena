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

/// <summary>R238E.1D candidate only; not yet selected by the game host.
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
            P(1, 600_000, 2), // Wood
            P(2, 500_000, 2), // Stone
            P(3, 1_000_000, 2), P(4, 1_000_000, 2), P(5, 1_000_000, 2),
            P(6, 1_000_000, 2), P(7, 1_000_000, 2), P(8, 1_000_000, 2),
            P(9, 250_000, 4), // Gold
            P(10, 200_000, 4), // Silver
            P(11, 150_000, 4), // Copper
            P(12, 180_000, 4), // Tin
            P(13, 120_000, 4), // Iron
            P(14, 250_000, 4), // Coal
            P(15, 20_000, 12), // PetroleumGas
            P(16, 40_000, 8), // Aluminum
            P(17, 200_000, 4), // Phosphate
            P(18, 30_000, 8), // Lithium
            P(19, 60_000, 8), // Nickel
            P(20, 10_000, 12) // Uranium
        });

    public static FoundationTechnicalProductionProfile For(CommodityId commodity)
    {
        if (!commodity.IsValid || commodity.Value > (uint)Profiles.Count)
            throw new ArgumentOutOfRangeException(nameof(commodity));
        return Profiles[checked((int)commodity.Value - 1)];
    }
}
