using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// AI behavior seam, not a kernel rule. Values belong to a caller/profile
// and may be replaced in a later context without changing physical rules.
// No production defaults or civilization archetypes are selected here.
internal sealed record FoundationAiPaybackPreference(
    ulong ExpansionMaximumMicro, ulong LogisticsMaximumMicro,
    ulong ProductiveMaximumMicro)
{
    internal ulong MaximumFor(FoundationEconomicOpportunityKind kind) =>
        kind switch
        {
            FoundationEconomicOpportunityKind.Expansion => ExpansionMaximumMicro,
            FoundationEconomicOpportunityKind.Logistics => LogisticsMaximumMicro,
            FoundationEconomicOpportunityKind.ProductiveCapital => ProductiveMaximumMicro,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    // Smallest micro-turn at which the incremental score is nonnegative.
    // No finite payback if post-completion incremental income is <= 0.
    // BigInteger preserves long payback without saturation or overflow.
    internal static BigInteger? BreakEvenMicro(FoundationEconomicOpportunityQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        _=FoundationEconomicOpportunityComparison.Evaluate(quote,quote.DelayMicro);
        var gain=quote.IncrementalNetIncomePerTurnScaled;
        if(gain.Sign<=0) return null;
        var burden=quote.UpfrontMoneyScaled*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn+
            quote.ForgoneNetIncomePerTurnScaled*quote.DelayMicro;
        return (BigInteger)quote.DelayMicro+(burden+gain-1)/gain;
    }

    // Inclusive payback threshold is a screening rule, not an execution
    // decision. Affordability, quote coverage and ranking remain separate.
    internal bool Accepts(FoundationEconomicOpportunityQuote quote)
    {
        var max=MaximumFor(quote.Kind);
        if(max==0UL) throw new ArgumentOutOfRangeException(nameof(max));
        var t=BreakEvenMicro(quote);
        return t.HasValue && t.Value<=max;
    }
}
