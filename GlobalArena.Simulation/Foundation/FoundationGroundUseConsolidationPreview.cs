namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached ground-only aggregate virgin resistance hypothesis.
/// Physical transformation, route knowledge and habit share one state.
/// Rewilding has twice the consolidation relaxation denominator. No persisted state,
/// capital creation, capacity change, route permission or active pricing.</summary>
public static class FoundationGroundUseConsolidationPreview
{
    public const uint ShareScale = 1_000_000U;
    public const uint RecoveryInertiaMultiplier = 2U;

    // p* = K/(K+V), p_next = p + (p* - p)/d.
    // At zero load the target is virgin; at large load it tends to zero.
    // Finite recurrent load maintains partial virgin resistance. The
    // same relaxation law governs both directions; recovery uses twice
    // the denominator, not a separate tunable coefficient. Select by
    // target direction, not by a binary traffic/abandonment gate.
    // Round inward by ceil step magnitude, without overshoot.
    public static uint NextResidualShare(uint previousResidualMicro,
        ulong observedCargoMicro, ulong naturalReferenceCargoMicro,
        uint relaxationDenominator)
    {
        if (previousResidualMicro > ShareScale)
            throw new ArgumentOutOfRangeException(nameof(previousResidualMicro));
        if (naturalReferenceCargoMicro == 0UL || naturalReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(naturalReferenceCargoMicro));
        if (relaxationDenominator == 0U ||
            relaxationDenominator > uint.MaxValue / RecoveryInertiaMultiplier)
            throw new ArgumentOutOfRangeException(nameof(relaxationDenominator));
        UInt128 denominator = (UInt128)naturalReferenceCargoMicro + observedCargoMicro;
        UInt128 numerator = (UInt128)naturalReferenceCargoMicro * ShareScale;
        uint target = checked((uint)((numerator + denominator / 2) / denominator));
        uint effectiveDenominator = target > previousResidualMicro
            ? checked(relaxationDenominator * RecoveryInertiaMultiplier)
            : relaxationDenominator;
        return checked((uint)FoundationPhysicalEndogenousCongestionFeedback.RelaxCostTowards(
            previousResidualMicro, target, effectiveDenominator));
    }

    // C = Cbase + Cbase * virginPenalty * p. Preserve the existing
    // capital-adjusted free-flow rate as the fully consolidated base.
    // Congestion is computed independently from the unchanged base and
    // capacity; add its monetary surcharge separately, not on this quote.
    // Both fractions are in millionths. Round the additional charge once
    // to the nearest monetary quantum; no new economic floor.
    public static ulong Quote(ulong baseFreeCostMicro, uint virginPenaltyMicro,
        uint residualShareMicro)
    {
        if (baseFreeCostMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(baseFreeCostMicro));
        if (residualShareMicro > ShareScale)
            throw new ArgumentOutOfRangeException(nameof(residualShareMicro));
        UInt128 divisor = (UInt128)ShareScale * ShareScale;
        UInt128 numerator = (UInt128)baseFreeCostMicro * virginPenaltyMicro * residualShareMicro;
        ulong addition = checked((ulong)((numerator + divisor / 2) / divisor));
        return checked(baseFreeCostMicro + addition);
    }
}
