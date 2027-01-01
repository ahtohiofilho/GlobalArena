using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Detached level-linear maintenance candidate. The monetary ladder is
// unchanged; recurring material exposure integrates over equivalent
// structural levels instead of money. Not selected by any runtime caller.
internal static class SuefLevelMaintenanceDemand
{
    internal sealed record Row(CommodityId Commodity,BigInteger Numerator);
    internal sealed record Reading(BigInteger Denominator,IReadOnlyList<Row> Rows);

    // Let F_j(I) be the existing exact integral of the material rate
    // with respect to surviving money. In rung [a,b], integrate the
    // same marginal composition with respect to structural exposure:
    //     delta D_j = (F_j(min(I,b))-F_j(a)) * I1/(b-a).
    // Every complete rung has exposure I1, including [0,I1].
    // Composition still changes at the original surviving-money
    // transition coordinates, but no rung gains exponential weight.
    // Zero surviving stock gives zero exposure; no L1 floor.
    // Return exact microgoods fractions, with no per-asset rounding.
    internal static Reading Read(FoundationInventoryDemandPolicy policy,
        FoundationCapitalInvestmentLadder ladder,FoundationInventoryDemandSource source,ulong surviving)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(ladder);
        if(!Enum.IsDefined(source)||surviving>ladder.Levels[^1])
            throw new ArgumentException("Require an explicit source and surviving stock inside the structural ladder.");
        BigInteger common=BigInteger.One;
        ulong lower=0;
        foreach(ulong upper in ladder.Levels)
        {
            BigInteger width=upper-lower;
            common=common/BigInteger.GreatestCommonDivisor(common,width)*width;
            lower=upper;
        }
        BigInteger denominator=1_000_000UL*policy.IntegrationDenominator*common;
        var totals=new Dictionary<CommodityId,BigInteger>();
        var prior=new Dictionary<CommodityId,BigInteger>();
        lower=0;
        foreach(ulong upper in ladder.Levels)
        {
            if(surviving<=lower)break;
            ulong stop=Math.Min(surviving,upper);
            var next=policy.Integrate(source,stop).ToDictionary(r=>r.Commodity,r=>r.Numerator);
            BigInteger weight=(common/(upper-lower))*ladder.Levels[0];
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
