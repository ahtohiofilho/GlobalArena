using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Single indivisible unit payload, NOT cargo per turn. Reference load
// can travel on its own; additional load requires crossing capability.
// Existing dimensionless channel effort is the obstacle, and surviving
// edge capital increases additional capability without a fixed maximum.
internal static class SuefRiverCrossingLoad
{
    internal static BigInteger? Limit(ulong referenceLoad,ulong channelEffortMicro,
        ulong survivingCapital,ulong capitalReference)
    {
        if(referenceLoad==0UL||capitalReference==0UL)
            throw new ArgumentException("Positive load and capital reference required.");
        if(channelEffortMicro==0UL)return null;
        return (BigInteger)referenceLoad+
            (BigInteger)referenceLoad*1_000_000UL*((BigInteger)capitalReference+survivingCapital)/
                ((BigInteger)channelEffortMicro*capitalReference);
    }
}
