using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Detached structural maintenance candidates. The monetary ladder is
// unchanged; recurring material exposure integrates over equivalent
// structural levels instead of money. Not selected by any runtime caller.
internal static class SuefLevelMaintenanceDemand
{
    internal enum ExposureLaw { Linear, SquareRoot }
    // Quantize root at nominal rungs only, with sub-microgoods precision.
    // Retain exact rational integration between rungs.
    internal const ulong RootScale=1_000_000_000_000UL;

    private static BigInteger ExposureAt(int level,ExposureLaw law)
        =>law==ExposureLaw.Linear?level:
            FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)level*RootScale*RootScale);

    internal sealed record Row(CommodityId Commodity,BigInteger Numerator);
    internal sealed record Reading(BigInteger Denominator,IReadOnlyList<Row> Rows);

    // Let F_j(I) be the existing exact integral of the material rate
    // with respect to surviving money. In rung [a,b], integrate the
    // same marginal composition with respect to structural exposure:
    //     delta D_j = (F_j(min(I,b))-F_j(a)) * I1/(b-a).
    // Linear control: every complete rung has exposure I1.
    // Root candidate: rung n has I1*(sqrt(n)-sqrt(n-1)) exposure.
    // Between nominal rungs interpolate exposure linearly in surviving
    // money, including [0,I1]; not sqrt of a fractional level. This
    // preserves continuous exact integration of existing composition.
    // Composition still changes at the original surviving-money
    // transition coordinates, but no rung gains exponential weight.
    // Zero surviving stock gives zero exposure; no L1 floor.
    // Return exact microgoods fractions, with no per-asset rounding.
    internal static Reading Read(FoundationInventoryDemandPolicy policy,
        FoundationCapitalInvestmentLadder ladder,FoundationInventoryDemandSource source,ulong surviving,
        ExposureLaw law=ExposureLaw.Linear)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(ladder);
        if(!Enum.IsDefined(source)||!Enum.IsDefined(law)||surviving>ladder.Levels[^1])
            throw new ArgumentException("Require an explicit source and surviving stock inside the structural ladder.");
        BigInteger common=BigInteger.One;
        ulong lower=0;
        foreach(ulong upper in ladder.Levels)
        {
            BigInteger width=upper-lower;
            common=common/BigInteger.GreatestCommonDivisor(common,width)*width;
            lower=upper;
        }
        BigInteger scale=law==ExposureLaw.Linear?BigInteger.One:RootScale;
        BigInteger denominator=1_000_000UL*policy.IntegrationDenominator*common*scale;
        var totals=new Dictionary<CommodityId,BigInteger>();
        var prior=new Dictionary<CommodityId,BigInteger>();
        lower=0;
        int level=0;
        foreach(ulong upper in ladder.Levels)
        {
            if(surviving<=lower)break;
            ulong stop=Math.Min(surviving,upper);
            var next=policy.Integrate(source,stop).ToDictionary(r=>r.Commodity,r=>r.Numerator);
            BigInteger incrementExposure=ExposureAt(level+1,law)-ExposureAt(level,law);
            BigInteger weight=(common/(upper-lower))*ladder.Levels[0]*incrementExposure;
            level++;
            foreach(var item in prior.Keys.Concat(next.Keys).Distinct())
            {
                BigInteger increment=next.GetValueOrDefault(item)-prior.GetValueOrDefault(item);
                if(increment.Sign<0)throw new InvalidOperationException("Negative marginal material exposure.");
                if(increment.Sign>0)
                    totals[item]=totals.GetValueOrDefault(item)+increment*weight;
            }
            prior=next;
            lower=upper;
        }
        return new(denominator,Array.AsReadOnly(totals.OrderBy(p=>p.Key.Value)
            .Select(p=>new Row(p.Key,p.Value)).ToArray()));
    }
}
