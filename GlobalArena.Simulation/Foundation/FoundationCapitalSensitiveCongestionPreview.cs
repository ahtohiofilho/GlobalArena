using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>R246B1 detached capital-sensitive congestion profile. The
/// caller supplies explicit calibrated primitive sensitivity, free-flow
/// cost and effective reference cargo. This does not project investment,
/// authorize traffic, settle freight or publish historical congestion.</summary>
public static class FoundationCapitalSensitiveCongestionPreview
{
    public const uint SensitivityScale = 1_000_000U;

    // F=sqrt(1+I/B), represented by a deterministic fixed-point floor.
    // alpha=alpha0*F/(1+alpha0*(F-1)); retain the rational fraction for
    // the shared quartic calculation rather than rounding alpha separately.
    internal static (BigInteger Numerator, BigInteger Denominator) Sensitivity(
        uint primitiveSensitivityMicro, ulong activatedCapitalMoneyMicro,
        ulong? referenceConstructionMoneyMicro)
    {
        if (primitiveSensitivityMicro > SensitivityScale)
            throw new ArgumentOutOfRangeException(nameof(primitiveSensitivityMicro));
        if (referenceConstructionMoneyMicro == 0UL ||
            (activatedCapitalMoneyMicro != 0UL && referenceConstructionMoneyMicro is null))
            throw new ArgumentOutOfRangeException(nameof(referenceConstructionMoneyMicro));
        BigInteger a = primitiveSensitivityMicro;
        BigInteger s = SensitivityScale;
        if (activatedCapitalMoneyMicro == 0UL || a.IsZero || a == s)
            return (a, s);
        BigInteger b = referenceConstructionMoneyMicro!.Value;
        BigInteger i = activatedCapitalMoneyMicro;
        BigInteger f = FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            s * s * (b + i) / b);
        return (a * f, s * s + a * (f - s));
    }

    public static ulong CalculateTargetRate(ulong freePhysicalCostMicro,
        ulong cargoLoadMicro, ulong effectiveReferenceCargoMicro,
        uint primitiveSensitivityMicro, ulong activatedCapitalMoneyMicro = 0UL,
        ulong? referenceConstructionMoneyMicro = null)
    {
        var (numerator, denominator) = Sensitivity(primitiveSensitivityMicro,
            activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        return FoundationPhysicalEndogenousCongestionFeedback.CalculateCongestedRate(
            freePhysicalCostMicro, cargoLoadMicro, effectiveReferenceCargoMicro,
            numerator, denominator);
    }

    internal static FoundationWideMoney CalculateFiniteTargetRate(ulong free,ulong load,
        FoundationFractionalCargo capacity,uint sensitivity)
    {
        var (n,d)=Sensitivity(sensitivity,0UL,null);
        return FoundationPhysicalEndogenousCongestionFeedback.CalculateFiniteWideRate(free,load,capacity,n,d);
    }

    internal static FoundationWideMoney NextFiniteSurcharge(ulong free,FoundationWideMoney previous,
        ulong load,FoundationFractionalCargo capacity,uint sensitivity,uint relaxation)
        =>FoundationWideMoney.Relax(previous,
            CalculateFiniteTargetRate(free,load,capacity,sensitivity)-new FoundationWideMoney(free),relaxation);

    /// <summary>Same historical relaxation on the surcharge alone. The
    /// output is only a candidate next-turn quote, not settled provenance.
    /// Unbounded capacity never inherits stale congestion.</summary>
    public static ulong NextSurcharge(ulong freePhysicalCostMicro,
        ulong previousSurcharge, ulong observedCargoMicro,
        ulong effectiveReferenceCargoMicro, uint primitiveSensitivityMicro,
        uint smoothingDenominator, ulong activatedCapitalMoneyMicro = 0UL,
        ulong? referenceConstructionMoneyMicro = null)
    {
        if (smoothingDenominator == 0U)
            throw new ArgumentOutOfRangeException(nameof(smoothingDenominator));
        ulong target = CalculateTargetRate(freePhysicalCostMicro, observedCargoMicro,
            effectiveReferenceCargoMicro, primitiveSensitivityMicro,
            activatedCapitalMoneyMicro, referenceConstructionMoneyMicro);
        if (effectiveReferenceCargoMicro ==
            FoundationPhysicalEndogenousCongestionFeedback.UnboundedNaturalCargoCapacity)
            return 0UL;
        ulong next = FoundationPhysicalEndogenousCongestionFeedback.RelaxCostTowards(
            previousSurcharge, checked(target - freePhysicalCostMicro), smoothingDenominator);
        _ = checked(freePhysicalCostMicro + next);
        return next;
    }
}
