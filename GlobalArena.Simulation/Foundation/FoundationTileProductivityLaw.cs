using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Isolated candidate for one permanent productive commodity per
/// physical tile. No runtime activation or change to the existing territorial
/// profile. G is the natural primitive baseline for one full worker without
/// capital, including any applicable primitive efficiency exactly once.</summary>
internal static class FoundationTileProductivityLaw
{
    internal const ulong Whole=1_000_000UL;

    // N = effortMicro/Whole, K = survivingCapital/reference.
    // P = G sqrt(2 N (1+K)/(1+K+N^2)); Q = N P.
    // Preserve the exact rational square until the final integer root.
    // Capital reference is monetary and positive; no arbitrary worker limit.
    private static (BigInteger Numerator,BigInteger Denominator) AverageSquared(
        ulong naturalOutputMicro,BigInteger effortMicro,
        ulong survivingCapitalMoneyMicro,ulong capitalReferenceMoneyMicro)
    {
        if(capitalReferenceMoneyMicro==0UL)
            throw new ArgumentOutOfRangeException(nameof(capitalReferenceMoneyMicro));
        if(effortMicro.Sign<0)
            throw new ArgumentOutOfRangeException(nameof(effortMicro));
        BigInteger u=Whole,r=capitalReferenceMoneyMicro;
        BigInteger a=r+survivingCapitalMoneyMicro,g=naturalOutputMicro;
        return (g*g*2*effortMicro*u*a,a*u*u+r*effortMicro*effortMicro);
    }

    // A zero-effort tile has zero realized average and total. No minimum
    // quote is fabricated. Use a full reference worker for opportunity probes.
    internal static BigInteger AverageOutputMicro(ulong naturalOutputMicro,BigInteger effortMicro,
        ulong survivingCapitalMoneyMicro,ulong capitalReferenceMoneyMicro)
    {
        var (num,den)=AverageSquared(naturalOutputMicro,effortMicro,
            survivingCapitalMoneyMicro,capitalReferenceMoneyMicro);
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(num/den);
    }

    // W is the sum of productive microturns times prior H in micro-units.
    // N is physical occupation, not nutrition-weighted work. Compute
    // floor(P(N,K,G)*W/u²) directly, without an intermediate quote floor.
    internal static BigInteger EffectiveOutputMicro(ulong naturalOutputMicro,BigInteger effortMicro,
        ulong survivingCapitalMoneyMicro,ulong capitalReferenceMoneyMicro,BigInteger workNumerator)
    {
        if(workNumerator.Sign<0||(effortMicro.IsZero&&!workNumerator.IsZero))
            throw new ArgumentOutOfRangeException(nameof(workNumerator));
        var (num,den)=AverageSquared(naturalOutputMicro,effortMicro,
            survivingCapitalMoneyMicro,capitalReferenceMoneyMicro);
        BigInteger u2=(BigInteger)Whole*Whole;
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(num*workNumerator*workNumerator/(den*u2*u2));
    }

    // Neutral nutrition, homogeneous standard labor. Do not multiply the
    // already rounded average by N: aggregate output has its own final floor.
    // The result remains wide until an eventual runtime accounting boundary.
    internal static BigInteger TotalOutputMicro(ulong naturalOutputMicro,BigInteger effortMicro,
        ulong survivingCapitalMoneyMicro,ulong capitalReferenceMoneyMicro)
    {
        var (num,den)=AverageSquared(naturalOutputMicro,effortMicro,
            survivingCapitalMoneyMicro,capitalReferenceMoneyMicro);
        BigInteger u=Whole;
        return FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            num*effortMicro*effortMicro/(den*u*u));
    }
}
