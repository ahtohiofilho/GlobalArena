using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached ground-only candidate for removal of the virgin
/// resistance component by cumulative actual use. No persisted history,
/// capital creation, capacity change, route permission or active pricing.</summary>
public static class FoundationGroundUseConsolidationPreview
{
    public const uint ShareScale = 1_000_000U;

    // C(U) = Cvirgin * (1 - v * U/(K+U)).
    // v is the removable share of virgin free-flow cost; K is the existing
    // natural cargo reference, reused provisionally as the exposure scale.
    // Apply to a ground crossing only after signed eligibility is established.
    // Exact rational evaluation, one upward rounding to a monetary quantum.
    public static ulong Quote(ulong virginFreeCostMicro, ulong naturalReferenceCargoMicro,
        BigInteger accumulatedCargoMicro, uint removableShareMicro)
    {
        if (virginFreeCostMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(virginFreeCostMicro));
        if (naturalReferenceCargoMicro == 0UL || naturalReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(naturalReferenceCargoMicro));
        if (accumulatedCargoMicro.Sign < 0)
            throw new ArgumentOutOfRangeException(nameof(accumulatedCargoMicro));
        if (removableShareMicro >= ShareScale)
            throw new ArgumentOutOfRangeException(nameof(removableShareMicro));
        if (accumulatedCargoMicro.IsZero || removableShareMicro == 0U)
            return virginFreeCostMicro;

        BigInteger k = naturalReferenceCargoMicro;
        BigInteger u = accumulatedCargoMicro;
        BigInteger denominator = ShareScale * (k + u);
        BigInteger numerator = virginFreeCostMicro *
            (denominator - removableShareMicro * u);
        return checked((ulong)((numerator + denominator - BigInteger.One) / denominator));
    }
}
