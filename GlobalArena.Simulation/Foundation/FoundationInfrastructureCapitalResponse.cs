using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// Universal response M=sqrt(s^2+I/K), where s is positive primitive
/// efficiency, I activated capital and K a positive monetary reference.
/// Productive output multiplies by M; unit logistics cost divides by M.
/// The historical three-argument API is exactly the s=1 specialization.
/// No era, price, commodity or availability rule is embedded here.
/// </summary>
public static class FoundationInfrastructureCapitalResponse
{
    public const uint PrimitiveEfficiencyScale = 1_000_000U;

    public static ulong ProjectProductiveOutput(
        ulong naturalOutputMicro, ulong activatedCapitalMoneyMicro,
        ulong referenceConstructionMoneyMicro) =>
        ProjectProductiveOutput(naturalOutputMicro, activatedCapitalMoneyMicro,
            referenceConstructionMoneyMicro, PrimitiveEfficiencyScale);

    /// <summary>floor(G * sqrt(s^2+I/K)), with one final rounding.
    /// G is geographically conditioned reference output, not already
    /// penalized primitive output. Zero G remains zero at any capital.
    /// No artificial positive-output floor is introduced.</summary>
    public static ulong ProjectProductiveOutput(
        ulong referenceOutputMicro, ulong activatedCapitalMoneyMicro,
        ulong referenceConstructionMoneyMicro, uint primitiveEfficiencyMicro)
    {
        RequireParameters(referenceConstructionMoneyMicro, primitiveEfficiencyMicro);
        if (referenceOutputMicro == 0UL) return 0UL;
        if (activatedCapitalMoneyMicro == 0UL)
            return checked((ulong)((UInt128)referenceOutputMicro * primitiveEfficiencyMicro /
                PrimitiveEfficiencyScale));
        var (numerator, denominator) = ResponseSquared(activatedCapitalMoneyMicro,
            referenceConstructionMoneyMicro, primitiveEfficiencyMicro);
        BigInteger output = referenceOutputMicro;
        return checked((ulong)IntegerSquareRoot(output * output * numerator / denominator));
    }

    public static ulong ProjectUnitCost(
        ulong naturalCostMicro, ulong activatedCapitalMoneyMicro,
        ulong referenceConstructionMoneyMicro) =>
        ProjectUnitCost(naturalCostMicro, activatedCapitalMoneyMicro,
            referenceConstructionMoneyMicro, PrimitiveEfficiencyScale);

    /// <summary>floor(Cref / sqrt(s^2+I/K)), retaining the historical
    /// one-micro positive freight floor. Cref is an unpenalized
    /// reference cost, not a cost already adjusted for primitive access.</summary>
    public static ulong ProjectUnitCost(
        ulong referenceCostMicro, ulong activatedCapitalMoneyMicro,
        ulong referenceConstructionMoneyMicro, uint primitiveEfficiencyMicro)
    {
        RequireParameters(referenceConstructionMoneyMicro, primitiveEfficiencyMicro);
        if (referenceCostMicro == 0UL)
            throw new ArgumentOutOfRangeException(nameof(referenceCostMicro));
        if (activatedCapitalMoneyMicro == 0UL && primitiveEfficiencyMicro == PrimitiveEfficiencyScale)
            return referenceCostMicro;
        var (numerator, denominator) = ResponseSquared(activatedCapitalMoneyMicro,
            referenceConstructionMoneyMicro, primitiveEfficiencyMicro);
        BigInteger cost = referenceCostMicro;
        return checked((ulong)BigInteger.Max(BigInteger.One,
            IntegerSquareRoot(cost * cost * denominator / numerator)));
    }

    // M^2=(K*s_micro^2 + I*scale^2)/(K*scale^2). Cancel the
    // common scale for s=1 to retain the legacy integer arithmetic.
    private static (BigInteger Numerator, BigInteger Denominator) ResponseSquared(
        ulong investment, ulong reference, uint efficiency)
    {
        BigInteger k = reference;
        BigInteger i = investment;
        if (efficiency == PrimitiveEfficiencyScale) return (k + i, k);
        BigInteger s = efficiency;
        BigInteger scale = PrimitiveEfficiencyScale;
        BigInteger scaleSquared = scale * scale;
        return (k * s * s + i * scaleSquared, k * scaleSquared);
    }

    private static void RequireParameters(ulong reference, uint efficiency)
    {
        if (reference == 0UL)
            throw new ArgumentOutOfRangeException(nameof(reference),
                "Infrastructure requires a positive construction reference.");
        if (efficiency == 0U || efficiency > PrimitiveEfficiencyScale)
            throw new ArgumentOutOfRangeException(nameof(efficiency),
                "Primitive efficiency must be a positive fraction of the technical reference.");
    }

    // floor(sqrt(value)); exact for nonnegative inputs, without floating
    // point, platform rounding modes or overflow in intermediate products.
    internal static BigInteger IntegerSquareRoot(BigInteger value)
    {
        if (value.Sign < 0)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (value.IsZero) return BigInteger.Zero;
        int bits = checked((int)value.GetBitLength());
        BigInteger x = BigInteger.One << ((bits + 1) / 2);
        while (true)
        {
            BigInteger next = (x + value / x) >> 1;
            if (next >= x) return x;
            x = next;
        }
    }
}
