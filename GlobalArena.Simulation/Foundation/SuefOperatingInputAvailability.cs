using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Exact single-input capacity bound, not an inventory, stock carry or
// substitution/aggregation rule. A missing receipt is handled by the caller.
internal static class SuefOperatingInputAvailability
{
    internal static ulong Limit(ulong nominal,BigInteger fulfilled,BigInteger unmet,BigInteger denominator)
    {
        if(denominator.Sign<=0||fulfilled.Sign<0||unmet.Sign<0||fulfilled+unmet!=denominator)
            throw new InvalidOperationException("Require exact bounded operating input fulfillment.");
        return checked((ulong)((BigInteger)nominal*fulfilled/denominator));
    }
}
