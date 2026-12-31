using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Reversible human condition only. Not physical capital loss, a fuel
// inventory, an operational input allowance or a new source of food.
// Targets come from the existing actual-receipt root nutrition law.
internal static class FoundationHumanConditionResponse
{
    internal sealed record Inertia
    {
        internal ulong Numerator {get;}
        internal ulong Denominator {get;}
        internal Inertia(ulong numerator,ulong denominator)
        {
            if(numerator==0||denominator==0||numerator>denominator)
                throw new ArgumentOutOfRangeException(nameof(numerator));
            Numerator=numerator;Denominator=denominator;
        }
    }

    // Exact fixed-point fraction of the signed distance to equilibrium.
    // Round the magnitude toward the target by at most one micro-H unit
    // to avoid a permanent positive quantization floor at zero intake,
    // or a frozen deficit near a positive target. No additional state.
    internal static BigInteger Advance(BigInteger current,BigInteger target,Inertia inertia)
    {
        ArgumentNullException.ThrowIfNull(inertia);
        if(current.Sign<0||target.Sign<0)throw new ArgumentOutOfRangeException(nameof(current));
        var difference=target-current;
        if(difference.IsZero)return current;
        var step=BigInteger.DivRem(BigInteger.Abs(difference)*inertia.Numerator,inertia.Denominator,out var remainder);
        if(!remainder.IsZero)step++;
        return current+difference.Sign*step;
    }
}
