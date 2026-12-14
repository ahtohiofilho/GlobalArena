using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Pure candidate law. No runtime caller, coefficient defaults, population
// threshold, monetary territory penalty or change to logistics cost.
internal static class FoundationTerritorialProductionResponse
{
    internal const ulong Whole=1_000_000UL;

    // Exact pressure numerator in effort-micro * weight-micro. Keeping the
    // numerator avoids losing small fractional contributions on each worker.
    internal static BigInteger Pressure(IEnumerable<(ulong EffortMicro,uint WeightMicro)> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        BigInteger pressure=BigInteger.Zero;
        foreach(var (effort,weight) in uses)
        {
            if(weight>Whole)throw new ArgumentOutOfRangeException(nameof(uses));
            pressure+=(BigInteger)effort*weight;
        }
        return pressure;
    }

    // q = floor(G * sqrt((s² + I/(K*max(1,L))) *
    //                     C/(C + e*max(0,P-1)))).
    // L: actual productive effort using this asset, in worker-turns.
    // P: shared weighted productive effort, in worker-turns.
    // C: territorial reference >= one worker-turn; not a capacity ceiling.
    // e: target exposure in [0,1]. A zero-exposure activity is unaffected.
    // All physical terms are explicit; I is surviving commissioned capital.
    // G excludes primitive efficiency, labor duration and nutritional H.
    // Caller applies duration/H exactly once after obtaining this quote.
    internal static ulong Project(ulong referenceOutputMicro,ulong survivingCapitalMoneyMicro,
        ulong capitalReferenceMoneyMicro,uint primitiveEfficiencyMicro,ulong activityEffortMicro,
        BigInteger pressureNumerator,ulong territorialReferenceMicro,uint exposureMicro)
    {
        if(capitalReferenceMoneyMicro==0UL)throw new ArgumentOutOfRangeException(nameof(capitalReferenceMoneyMicro));
        if(primitiveEfficiencyMicro==0U || primitiveEfficiencyMicro>Whole)
            throw new ArgumentOutOfRangeException(nameof(primitiveEfficiencyMicro));
        if(territorialReferenceMicro<Whole)throw new ArgumentOutOfRangeException(nameof(territorialReferenceMicro));
        if(exposureMicro>Whole)throw new ArgumentOutOfRangeException(nameof(exposureMicro));
        if(pressureNumerator.Sign<0)throw new ArgumentOutOfRangeException(nameof(pressureNumerator));
        BigInteger u=Whole,u2=u*u;
        BigInteger k=capitalReferenceMoneyMicro;
        BigInteger l=Math.Max(Whole,activityEffortMicro);
        BigInteger capitalNumerator=k*l*primitiveEfficiencyMicro*primitiveEfficiencyMicro+
            (BigInteger)survivingCapitalMoneyMicro*u2*u;
        BigInteger capitalDenominator=k*l*u2;
        BigInteger territoryNumerator=(BigInteger)territorialReferenceMicro*u2;
        BigInteger territoryDenominator=territoryNumerator+
            BigInteger.Max(BigInteger.Zero,pressureNumerator-u2)*exposureMicro;
        BigInteger g=referenceOutputMicro;
        return checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            g*g*capitalNumerator*territoryNumerator/(capitalDenominator*territoryDenominator)));
    }
}
