using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Local potential output for the actually available effort, with a
/// price from a previously committed local observation or an explicit initial
/// reference. Null means no observation; zero is a valid observed price.</summary>
public sealed record FoundationLocalBaseCandidate(
    PhysicalWorkerOccupation Occupation, byte? Crop, ulong PotentialGoodsMicro,
    ulong? LastLocalPriceMicro, ulong ReferencePriceMicro)
{
    public FoundationMineralId? Mineral { get; init; }
    public ulong EffectivePriceMicro => LastLocalPriceMicro ?? ReferencePriceMicro;
    public BigInteger EstimatedRevenue => new BigInteger(PotentialGoodsMicro) * EffectivePriceMicro;
}

/// <summary>Pure local allocation heuristic. The caller supplies candidates
/// and reservations for ONE node/civilization only. No market clearing,
/// routes, mutable world state, or settlement. Reservations affect ranking,
/// not physical production or realized prices.</summary>
public static class FoundationLocalBaseRevenueRanker
{
    public static FoundationLocalBaseCandidate? Select(
        IEnumerable<FoundationLocalBaseCandidate> candidates,
        IReadOnlyDictionary<(PhysicalWorkerOccupation Occupation, byte? Crop), uint> assigned)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(assigned);
        return SelectCore(candidates, assigned.ToDictionary(p => (p.Key.Occupation, p.Key.Crop, (FoundationMineralId?)null), p => p.Value), false);
    }

    internal static FoundationLocalBaseCandidate? SelectWithMinerals(
        IEnumerable<FoundationLocalBaseCandidate> candidates,
        IReadOnlyDictionary<(PhysicalWorkerOccupation Occupation, byte? Crop, FoundationMineralId? Mineral), uint> assigned) =>
        SelectCore(candidates, assigned, true);

    internal static FoundationLocalBaseCandidate? SelectForCalendar(
        IEnumerable<FoundationLocalBaseCandidate> candidates,
        IReadOnlyDictionary<(PhysicalWorkerOccupation Occupation, byte? Crop, FoundationMineralId? Mineral), uint> assigned,
        bool mineralEnabled) => SelectCore(candidates, assigned, mineralEnabled);

    // One-worker, local-only estimate for an unobserved market.
    // This is not a price floor or actual market-clearing price.
    internal static ulong EstimateUnobservedPrice(ulong demandIntensityMicro, uint workerDemandMultiplierMicro,
        ulong wholeTurnOutputMicro)
    {
        if (wholeTurnOutputMicro == 0UL) return 0UL;
        return checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            (BigInteger)demandIntensityMicro * workerDemandMultiplierMicro * 1_000_000UL / wholeTurnOutputMicro));
    }

    private static FoundationLocalBaseCandidate? SelectCore(
        IEnumerable<FoundationLocalBaseCandidate> candidates,
        IReadOnlyDictionary<(PhysicalWorkerOccupation Occupation, byte? Crop, FoundationMineralId? Mineral), uint> assigned,
        bool mineralEnabled)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(assigned);
        var ordered = candidates.OrderBy(x => x.Occupation).ThenBy(x => x.Crop).ThenBy(x => x.Mineral).ToArray();
        if (ordered.Select(x => (x.Occupation, x.Crop, x.Mineral)).Distinct().Count() != ordered.Length)
            throw new ArgumentException("Duplicate local activity.", nameof(candidates));
        FoundationLocalBaseCandidate? best = null;
        BigInteger bestRevenue = BigInteger.Zero;
        BigInteger bestDivisor = BigInteger.One;
        foreach (var candidate in ordered)
        {
            if (candidate.Occupation is not (PhysicalWorkerOccupation.Agriculture or
                PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining))
                throw new ArgumentException("Only productive local activities are eligible.", nameof(candidates));
            if (candidate.Mineral is { } mineral && (!mineralEnabled || candidate.Crop.HasValue ||
                candidate.Occupation != PhysicalWorkerOccupation.Mining || !Enum.IsDefined(mineral)))
                throw new ArgumentException("Invalid mineral candidate.", nameof(candidates));
            if (!mineralEnabled && candidate.ReferencePriceMicro == 0UL)
                throw new ArgumentException("A positive initial reference price is required.", nameof(candidates));
            var revenue = candidate.EstimatedRevenue;
            if (revenue <= BigInteger.Zero) continue;
            var divisor = BigInteger.One + assigned.GetValueOrDefault((candidate.Occupation, candidate.Crop, candidate.Mineral));
            // Compare the rational scores exactly; canonical order wins ties.
            if (best is null || revenue * bestDivisor > bestRevenue * divisor)
            {
                best = candidate;
                bestRevenue = revenue;
                bestDivisor = divisor;
            }
        }
        return best;
    }
}
