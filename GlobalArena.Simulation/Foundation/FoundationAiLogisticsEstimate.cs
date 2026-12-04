using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Conditional physical savings on the investor's own previously sold cargo.
// No buyer-side saving, toll revenue, induced demand, movement-time benefit,
// rerouting, or price response is assumed. Zero seller cargo is known zero
// direct saving, not zero total potential value of the infrastructure.
internal sealed record FoundationAiLogisticsEstimate(
    ulong CandidateId,FoundationAiInvestmentOpportunity Candidate,
    ulong OwnSellerCargoMicro,ulong RequiredWorkMicro,
    FoundationEconomicOpportunityQuote? Quote)
{
    internal static FoundationAiLogisticsEstimate Create(ulong id,
        FoundationAiInvestmentOpportunity candidate,FoundationAiRealizedIncomeEvidence evidence,
        ulong ownSellerCargoMicro,ulong work,BigInteger fundingScaled)
    {
        if(id==0UL || candidate.Source!=evidence.Node || candidate.MoneyMicro==0UL ||
            work==0UL || fundingScaled.Sign<=0 || ownSellerCargoMicro>candidate.CargoMicro ||
            candidate.UnitCostAfterMicro>=candidate.UnitCostBeforeMicro)
            throw new ArgumentException("Invalid logistics opportunity evidence.");
        var saving=(BigInteger)ownSellerCargoMicro*
            (candidate.UnitCostBeforeMicro-candidate.UnitCostAfterMicro)*
            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        var builder=evidence.ObservedNetPerProductiveTurnScaled;
        const ulong whole=FoundationEconomicOpportunityComparison.MicroTurnsPerTurn;
        BigInteger rounded=((BigInteger)work+whole-1)/whole*whole;
        var quote=builder.HasValue && rounded<=ulong.MaxValue
            ? new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.Logistics,id,
                (ulong)rounded,fundingScaled,builder.Value,saving)
            : null;
        return new(id,candidate,ownSellerCargoMicro,work,quote);
    }
}
