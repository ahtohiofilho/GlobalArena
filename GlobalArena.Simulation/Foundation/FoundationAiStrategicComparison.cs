using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Prospective behavior inputs. No defaults, live archetypes or game rules.
// Payback screening and common comparison horizon are deliberately distinct.
// Partial item coverage is not equivalent to forecast confidence: even a
// fully covered estimate remains conditional on prior market evidence.
internal sealed record FoundationAiStrategicPreference(
    FoundationAiPaybackPreference Payback, ulong ComparisonHorizonMicro,
    bool AllowPartialItemCoverage);

internal sealed record FoundationAiStrategicCandidate
{
    internal FoundationEconomicOpportunityKind Kind { get; }
    internal ulong Id { get; }
    internal (FoundationEconomicOpportunityKind Kind, ulong Id) Key => (Kind,Id);
    internal FoundationEconomicOpportunityQuote? Quote { get; }
    internal bool PartialItemCoverage { get; }
    // Preserve the exact typed target and worker/source, even for a missing
    // quote. No command authority is implied by this read-only record.
    internal FoundationAiExpansionEstimate? Expansion { get; }
    internal FoundationAiLogisticsEstimate? Logistics { get; }
    internal FoundationAiProductiveEstimate? Productive { get; }

    private FoundationAiStrategicCandidate(FoundationEconomicOpportunityKind kind, ulong id,
        FoundationEconomicOpportunityQuote? quote, bool partial,
        FoundationAiExpansionEstimate? expansion,FoundationAiLogisticsEstimate? logistics,
        FoundationAiProductiveEstimate? productive)
    {
        if(id==0UL || (quote is not null && (quote.Kind!=kind || quote.CandidateId!=id)))
            throw new ArgumentException("Strategic candidate identity mismatch.");
        Kind=kind; Id=id; Quote=quote; PartialItemCoverage=partial;
        Expansion=expansion; Logistics=logistics; Productive=productive;
    }

    internal static IReadOnlyList<FoundationAiStrategicCandidate> Combine(
        IEnumerable<FoundationAiExpansionEstimate> expansion,
        IEnumerable<FoundationAiLogisticsEstimate> logistics,
        IEnumerable<FoundationAiProductiveEstimate> productive)
    {
        ArgumentNullException.ThrowIfNull(expansion);
        ArgumentNullException.ThrowIfNull(logistics);
        ArgumentNullException.ThrowIfNull(productive);
        var rows=expansion.Select(e=>new FoundationAiStrategicCandidate(
                FoundationEconomicOpportunityKind.Expansion,e.CandidateId,e.Quote,
                e.SourceUnknownItems>0 || e.DestinationUnknownItems>0,e,null,null))
            // Logistics is a fixed-own-flow direct saving estimate, not a
            // complete valuation of the road. No item coverage flag exists.
            .Concat(logistics.Select(e=>new FoundationAiStrategicCandidate(
                FoundationEconomicOpportunityKind.Logistics,e.CandidateId,e.Quote,false,null,e,null)))
            .Concat(productive.Select(e=>new FoundationAiStrategicCandidate(
                FoundationEconomicOpportunityKind.ProductiveCapital,e.CandidateId,e.Quote,
                e.UnknownItems>0,null,null,e)))
            .OrderBy(e=>e.Kind).ThenBy(e=>e.Id).ToArray();
        return Array.AsReadOnly(rows);
    }
}

internal enum FoundationAiStrategicStatus
{
    MissingQuote, PartialEvidence, Unaffordable, OutsidePayback,
    NonpositiveReturn, Eligible, Selected
}

internal sealed record FoundationAiStrategicReading(
    FoundationAiStrategicCandidate Candidate,FoundationAiStrategicStatus Status,
    BigInteger? ScoreNumerator,BigInteger? BreakEvenMicro);

internal sealed record FoundationAiStrategicReport(
    IReadOnlyList<FoundationAiStrategicReading> Rows,FoundationAiStrategicReading? Selected);

internal static class FoundationAiStrategicComparison
{
    // Read-only shadow decision. No turn parity, category bonus, command,
    // market re-solve or state mutation. Production has incremental score 0.
    internal static FoundationAiStrategicReport Decide(
        IReadOnlyList<FoundationAiStrategicCandidate> inventory,
        FoundationAiStrategicPreference preference,BigInteger cashScaled)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(preference);
        ArgumentNullException.ThrowIfNull(preference.Payback);
        if(preference.ComparisonHorizonMicro==0UL || cashScaled.Sign<0 ||
            // This historical comparator only combines these three kinds.
            // The later SUEF demographic opportunity has its own comparator
            // and does not acquire an invented legacy payback parameter.
            preference.Payback.ExpansionMaximumMicro==0UL ||
            preference.Payback.LogisticsMaximumMicro==0UL ||
            preference.Payback.ProductiveMaximumMicro==0UL)
            throw new ArgumentException("Invalid strategic preference or cash.");
        if(inventory.Select(c=>c.Key).Distinct().Count()!=inventory.Count)
            throw new ArgumentException("Ambiguous strategic candidate identity.");

        FoundationAiStrategicReading Read(FoundationAiStrategicCandidate candidate)
        {
            if(candidate.Quote is not { } q)
                return new(candidate,FoundationAiStrategicStatus.MissingQuote,null,null);
            var score=FoundationEconomicOpportunityComparison.Evaluate(q,preference.ComparisonHorizonMicro).IncrementalMoneyNumerator;
            var payback=FoundationAiPaybackPreference.BreakEvenMicro(q);
            var status=!preference.AllowPartialItemCoverage && candidate.PartialItemCoverage
                ? FoundationAiStrategicStatus.PartialEvidence
                : q.UpfrontMoneyScaled>cashScaled ? FoundationAiStrategicStatus.Unaffordable
                : !preference.Payback.Accepts(q) ? FoundationAiStrategicStatus.OutsidePayback
                : score.Sign<=0 ? FoundationAiStrategicStatus.NonpositiveReturn
                : FoundationAiStrategicStatus.Eligible;
            return new(candidate,status,score,payback);
        }
        var rows=inventory.OrderBy(c=>c.Kind).ThenBy(c=>c.Id).Select(Read).ToArray();
        var best=FoundationEconomicOpportunityComparison.Choose(
            rows.Where(r=>r.Status==FoundationAiStrategicStatus.Eligible)
                .Select(r=>r.Candidate.Quote!),preference.ComparisonHorizonMicro,cashScaled);
        FoundationAiStrategicReading? selected=null;
        if(best is not null)
        {
            int i=Array.FindIndex(rows,r=>r.Candidate.Key==(best.Quote.Kind,best.Quote.CandidateId));
            rows[i]=rows[i] with {Status=FoundationAiStrategicStatus.Selected};
            selected=rows[i];
        }
        return new(Array.AsReadOnly(rows),selected);
    }
}
