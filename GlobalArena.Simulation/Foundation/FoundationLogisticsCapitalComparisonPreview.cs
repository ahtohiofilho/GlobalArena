namespace GlobalArena.Simulation.Foundation;

public sealed record FoundationLogisticsCapitalComparison(
    ulong ActivatedCapitalMoneyMicro, ulong FreePhysicalCostMicro,
    ulong LegacyReferenceCargoMicro, ulong UniversalReferenceCargoMicro,
    ulong LegacyTargetRateMicro, ulong UniversalTargetRateMicro);

/// <summary>R246B2 detached comparison. No selection of production
/// coefficients, asset creation, routing or settled provenance.</summary>
public static class FoundationLogisticsCapitalComparisonPreview
{
    // Reuse the universal production response; no new coefficients.
    public static ulong ProjectUniversalFiniteReferenceCargo(
        ulong naturalReferenceCargoMicro, ulong activatedCapitalMoneyMicro,
        ulong referenceConstructionMoneyMicro)
    {
        if (naturalReferenceCargoMicro == 0UL || naturalReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(naturalReferenceCargoMicro));
        ulong capacity = FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            naturalReferenceCargoMicro, activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        if (capacity == ulong.MaxValue)
            throw new OverflowException("Finite capacity cannot become the unbounded sea sentinel.");
        return capacity;
    }

    public static FoundationLogisticsCapitalComparison Compare(
        ulong naturalFreeCostMicro, ulong naturalReferenceCargoMicro,
        ulong referenceConstructionMoneyMicro, ulong activatedCapitalMoneyMicro,
        ulong observedCargoMicro, uint primitiveSensitivityMicro)
    {
        ulong legacy = FoundationPhysicalAuthoritativeTransportProjector.ProjectLegacyFiniteReferenceCargo(
            naturalReferenceCargoMicro, activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        ulong universal = ProjectUniversalFiniteReferenceCargo(
            naturalReferenceCargoMicro, activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        ulong cost = FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            naturalFreeCostMicro, activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        ulong Target(ulong capacity) => FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            cost, observedCargoMicro, capacity, primitiveSensitivityMicro,
            activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        return new(activatedCapitalMoneyMicro, cost, legacy, universal, Target(legacy), Target(universal));
    }
}
