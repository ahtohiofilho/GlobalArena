using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit candidate conversion: micro S per whole U_j.
/// No default conversion or physiological claim.</summary>
internal sealed record FoundationRootNutritionInput(
    CommodityId Commodity, ulong ReceivedMicro, ulong SubsistenceMicroPerWholeGood);

/// <summary>Exact rational quality and integer-floor H in micro-efficiency.
/// Does not persist state, authorize productivity or settle any payment.</summary>
internal sealed record FoundationRootNutritionFixedReading(
    BigInteger QualityNumerator, BigInteger QualityDenominator, BigInteger EfficiencyMicro);

internal static class FoundationRootNutritionFixedPoint
{
    internal const ulong Micro = 1_000_000UL;

    internal static FoundationRootNutritionFixedReading Evaluate(
        ulong workerTimeMicro, IEnumerable<FoundationRootNutritionInput> foods,
        ulong betaNumerator, ulong betaDenominator)
    {
        ArgumentNullException.ThrowIfNull(foods);
        if (workerTimeMicro == 0UL || betaDenominator == 0UL)
            throw new ArgumentOutOfRangeException(nameof(workerTimeMicro));
        var rows = foods.ToArray();
        if (rows.Length != 6 || rows.Any(r => r is null || r.SubsistenceMicroPerWholeGood == 0UL) ||
            !rows.Select(r => r.Commodity.Value).OrderBy(v => v)
                .SequenceEqual(Enumerable.Range(3, 6).Select(v => (uint)v)))
            throw new ArgumentException("Require six actual crop identities and positive explicit conversions.");
        var z = rows.Select(r => (BigInteger)r.ReceivedMicro * r.SubsistenceMicroPerWholeGood).ToArray();
        BigInteger total = z.Aggregate(BigInteger.Zero, (s, v) => s + v);
        if (total.IsZero) return new(BigInteger.Zero, BigInteger.One, BigInteger.Zero);
        BigInteger squared = total * total;
        BigInteger composition = squared - z.Aggregate(BigInteger.Zero, (s, v) => s + v * v);
        // f=total/(Micro*time); delta=6/5*(total^2-sum(z_j^2))/total^2.
        // Q=f*(1+beta*delta); keep exact fraction until the final root.
        BigInteger num = 5 * (BigInteger)betaDenominator * squared +
            6 * (BigInteger)betaNumerator * composition;
        BigInteger den = 5 * (BigInteger)betaDenominator * total * Micro * workerTimeMicro;
        BigInteger divisor = BigInteger.GreatestCommonDivisor(num, den);
        num /= divisor;
        den /= divisor;
        BigInteger h = FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(num * Micro * Micro / den);
        return new(num, den, h);
    }

    // A work numerator is in micro-turns times micro-efficiency. Accumulate
    // across productive slices before any division, so splitting a time
    // interval does not destroy work. Presence is never scaled.
    internal static BigInteger WorkNumerator(ulong timeMicro, BigInteger efficiencyMicro)
    {
        if (efficiencyMicro.Sign < 0) throw new ArgumentOutOfRangeException(nameof(efficiencyMicro));
        return timeMicro * efficiencyMicro;
    }

    // No implicit bootstrap or newborn policy. When a prior reading exists,
    // only the immediately preceding close is eligible. No same-cycle loop.
    internal static BigInteger WorkFromPriorClose(ulong sourceCycle, ulong workCycle,
        ulong timeMicro, FoundationRootNutritionFixedReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (sourceCycle == 0UL || workCycle <= sourceCycle || workCycle - sourceCycle != 1UL)
            throw new InvalidOperationException("Effective work requires the preceding closed cycle.");
        return WorkNumerator(timeMicro, reading.EfficiencyMicro);
    }

    // Single rounding at the commodity production boundary. The geographic
    // and capital quote is for one full standard worker-turn. H scales work,
    // not the physical duration or the technical quote itself.
    internal static BigInteger ProjectGoods(ulong wholeTurnOutputMicro,
        ulong productiveTimeMicro, BigInteger efficiencyMicro)
    {
        if (productiveTimeMicro > Micro)
            throw new ArgumentOutOfRangeException(nameof(productiveTimeMicro));
        return wholeTurnOutputMicro * WorkNumerator(productiveTimeMicro, efficiencyMicro) /
            ((BigInteger)Micro * Micro);
    }
}
