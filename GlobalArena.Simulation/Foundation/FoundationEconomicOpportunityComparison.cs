using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// A planning quote, never a canonical economic event. All monetary inputs
// use the same exact treasury scale; all durations use physical micro-turns.
// A missing estimate must remain absent rather than be represented as zero.
internal enum FoundationEconomicOpportunityKind
{
    Expansion = 1,
    Logistics = 2,
    ProductiveCapital = 3,
    DemographicGrowth = 4
}

internal sealed record FoundationEconomicOpportunityQuote(
    FoundationEconomicOpportunityKind Kind, ulong CandidateId,
    ulong DelayMicro, BigInteger UpfrontMoneyScaled,
    BigInteger ForgoneNetIncomePerTurnScaled,
    BigInteger IncrementalNetIncomePerTurnScaled);

internal sealed record FoundationEconomicOpportunityScore(
    FoundationEconomicOpportunityQuote Quote, BigInteger IncrementalMoneyNumerator);

internal static class FoundationEconomicOpportunityComparison
{
    internal const ulong MicroTurnsPerTurn = 1_000_000UL;

    // The numerator has units of exact treasury money times micro-turns.
    // Keeping the common denominator avoids truncation and artificial ties.
    // Baseline = continue automatic production; its incremental return is zero.
    // The caller supplies a planning horizon, not a simulation rule.
    internal static FoundationEconomicOpportunityScore Evaluate(
        FoundationEconomicOpportunityQuote quote, ulong horizonMicro)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (horizonMicro == 0UL || !Enum.IsDefined(quote.Kind) ||
            quote.CandidateId == 0UL || quote.DelayMicro == 0UL ||
            quote.UpfrontMoneyScaled.Sign < 0 ||
            quote.ForgoneNetIncomePerTurnScaled.Sign < 0)
            throw new ArgumentException("Invalid economic planning quote.");

        ulong lostTime = Math.Min(quote.DelayMicro, horizonMicro);
        ulong earningTime = horizonMicro - lostTime;
        var numerator =
            quote.IncrementalNetIncomePerTurnScaled * earningTime -
            quote.ForgoneNetIncomePerTurnScaled * lostTime -
            quote.UpfrontMoneyScaled * MicroTurnsPerTurn;
        return new(quote, numerator);
    }

    // Compare only complete, authorized, affordable estimates supplied by
    // the caller. No candidate category receives an economic preference.
    // Equal positive estimates use a stable key, never turn parity or RNG.
    internal static FoundationEconomicOpportunityScore? Choose(
        IEnumerable<FoundationEconomicOpportunityQuote> quotes,
        ulong horizonMicro, BigInteger availableCashScaled)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        if (horizonMicro == 0UL || availableCashScaled.Sign < 0)
            throw new ArgumentException("Invalid planning horizon or cash.");
        var scores = quotes.Select(q => Evaluate(q, horizonMicro)).ToArray();
        if (scores.Select(s => (s.Quote.Kind, s.Quote.CandidateId)).Distinct().Count() != scores.Length)
            throw new ArgumentException("Ambiguous opportunity identity.");
        return scores.Where(s => s.Quote.UpfrontMoneyScaled <= availableCashScaled &&
                s.IncrementalMoneyNumerator.Sign > 0)
            .OrderByDescending(s => s.IncrementalMoneyNumerator)
            .ThenBy(s => s.Quote.Kind).ThenBy(s => s.Quote.CandidateId)
            .FirstOrDefault();
    }
}
