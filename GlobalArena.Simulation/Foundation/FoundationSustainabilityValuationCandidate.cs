using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// R240B.3 candidate only. A missing quote is valued at the existing
/// universal normalization p(D)=1, not published as a market observation.
/// No settlement, history mutation, debt, or asset loss is authorized.
/// </summary>
internal sealed record FoundationSustainabilityValuationReading(
    BigInteger ObservedDemandMicro,
    BigInteger UnpricedDemandMicro,
    BigInteger ObservedBurdenScaled,
    BigInteger ReferenceBurdenScaled,
    BigInteger OperatingResultScaled,
    BigInteger ProjectedCashScaled,
    BigInteger UncoveredScaled)
{
    internal BigInteger TotalBurdenScaled => ObservedBurdenScaled + ReferenceBurdenScaled;
    internal bool IsCommitted => false;
}

internal static class FoundationSustainabilityValuationCandidate
{
    internal static FoundationSustainabilityValuationReading Evaluate(
        BigInteger availableCashScaled,
        BigInteger existingNetCreditScaled,
        IEnumerable<(ulong DemandMicro, ulong? ObservedPriceMicro)> demand)
    {
        ArgumentNullException.ThrowIfNull(demand);
        if (availableCashScaled.Sign < 0 || existingNetCreditScaled.Sign < 0)
            throw new ArgumentOutOfRangeException("Cash and settled credit must be nonnegative.");
        BigInteger known = BigInteger.Zero, unknown = BigInteger.Zero;
        BigInteger knownBurden = BigInteger.Zero, referenceBurden = BigInteger.Zero;
        foreach (var row in demand)
        {
            if (row.DemandMicro == 0UL) continue;
            if (row.ObservedPriceMicro is { } price)
            {
                known += row.DemandMicro;
                knownBurden += (BigInteger)row.DemandMicro * price *
                    FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            }
            else
            {
                unknown += row.DemandMicro;
                referenceBurden += (BigInteger)row.DemandMicro *
                    FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit *
                    FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            }
        }
        BigInteger result = existingNetCreditScaled - knownBurden - referenceBurden;
        BigInteger balance = availableCashScaled + result;
        return new FoundationSustainabilityValuationReading(known, unknown,
            knownBurden, referenceBurden, result, BigInteger.Max(BigInteger.Zero, balance),
            BigInteger.Max(BigInteger.Zero, -balance));
    }
}
