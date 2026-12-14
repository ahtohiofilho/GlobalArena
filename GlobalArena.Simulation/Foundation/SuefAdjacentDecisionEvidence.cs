using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Detached financial recommendation evidence. No order construction,
// authorization, calibrated probability, or claim of complete world scope.
internal enum SuefAdjacentDecisionStatus
{
    Unavailable,NoRobustExpansion,ConditionalCandidate
}

internal enum SuefAdjacentDecisionArm
{
    Stay=0,Bare=1,Logistics=2,Productive=3,Combined=4
}

internal sealed record SuefAdjacentDecisionReading(SuefAdjacentDecisionStatus Status,
    SuefAdjacentDecisionArm? Candidate,BigInteger? ConservativeGainScaled,
    BigInteger? OpeningDebitScaled,BigInteger? WorstProjectedCashScaled,
    bool InvestmentImprovesBare);

// A policy-free, caller-specified stress margin. Agreement between models
// is sensitivity evidence, NOT an error bound or spending permission.
internal static class SuefAdjacentDecisionEvidence
{
    internal static SuefAdjacentDecisionReading Read(SuefAdjacentColonizationTrajectory first,
        SuefAdjacentColonizationTrajectory second,BigInteger reserveScaled,BigInteger stressMarginScaled)
    {
        if(reserveScaled.Sign<0 || stressMarginScaled.Sign<0)
            throw new ArgumentOutOfRangeException(nameof(reserveScaled));
        var unavailable=new SuefAdjacentDecisionReading(SuefAdjacentDecisionStatus.Unavailable,null,null,null,null,false);
        if(first.Evidence!=SuefAdjacentEstimateEvidence.CompleteConditional ||
            second.Evidence!=SuefAdjacentEstimateEvidence.CompleteConditional ||
            first.Stay is null || second.Stay is null ||
            first.Expand is null || second.Expand is null ||
            first.Logistics is null || second.Logistics is null ||
            first.Productive is null || second.Productive is null ||
            first.Combined is null || second.Combined is null) return unavailable;
        if(first.Identity is not { } identity || second.Identity is not { } other ||
            !ReferenceEquals(identity.Opening,other.Opening) || identity.Step!=other.Step ||
            identity.Builder!=other.Builder || identity.Target!=other.Target ||
            first.InvestmentScaled!=second.InvestmentScaled ||
            first.ProductiveInvestmentScaled!=second.ProductiveInvestmentScaled ||
            first.CrossingDurationMicro!=second.CrossingDurationMicro ||
            first.DirectRateHalfMicro!=second.DirectRateHalfMicro ||
            first.Stay.Turns.Count!=second.Stay.Turns.Count)
            throw new ArgumentException("Require matched horizon, crossing and funding evidence.");
        var a=new[]{first.Stay!,first.Expand!,first.Logistics!,first.Productive!,first.Combined!};
        var b=new[]{second.Stay!,second.Expand!,second.Logistics!,second.Productive!,second.Combined!};
        var debit=new[]{BigInteger.Zero,BigInteger.Zero,first.InvestmentScaled,
            first.ProductiveInvestmentScaled,first.InvestmentScaled+first.ProductiveInvestmentScaled};
        return ReadMatched(a,b,debit,identity.Opening.Treasury.Get(identity.Step.Owner).CashScaled,reserveScaled,stressMarginScaled);
    }

    // Pure arithmetic seam for tests; production evidence enters via Read.
    internal static SuefAdjacentDecisionReading ReadMatched(IReadOnlyList<SuefAdjacentTrajectoryArm> a,
        IReadOnlyList<SuefAdjacentTrajectoryArm> b,IReadOnlyList<BigInteger> debit,BigInteger openingCashScaled,
        BigInteger reserveScaled,BigInteger stressMarginScaled)
    {
        if(a.Count!=5 || b.Count!=5 || debit.Count!=5 || a[0].Turns.Count==0 ||
            a.Concat(b).Any(arm=>arm.Turns.Count!=a[0].Turns.Count) ||
            debit.Any(d=>d.Sign<0) || reserveScaled.Sign<0 || stressMarginScaled.Sign<0)
            throw new ArgumentException("Require matched five-arm financial evidence and nonnegative controls.");
        BigInteger WorstCash(SuefAdjacentTrajectoryArm arm,BigInteger funding)
        {
            BigInteger cash=openingCashScaled-funding,worst=cash;
            foreach(var turn in arm.Turns)
            {
                cash+=turn.Market.OperatingResultScaled;
                worst=BigInteger.Min(worst,cash);
            }
            return worst;
        }
        bool improves=false;
        SuefAdjacentDecisionReading? selected=null;
        for(int i=1;i<a.Count;i++)
        {
            var gain=BigInteger.Min(a[i].OperatingResultScaled-a[0].OperatingResultScaled,
                b[i].OperatingResultScaled-b[0].OperatingResultScaled)-debit[i]-stressMarginScaled;
            if(i>=2 && BigInteger.Min(a[i].OperatingResultScaled-a[1].OperatingResultScaled,
                b[i].OperatingResultScaled-b[1].OperatingResultScaled)-debit[i]>stressMarginScaled)
                improves=true;
            var worst=BigInteger.Min(WorstCash(a[i],debit[i]),WorstCash(b[i],debit[i]));
            if(gain.Sign<=0 || worst<reserveScaled)continue;
            if(selected is null || gain>selected.ConservativeGainScaled!.Value)
                selected=new(SuefAdjacentDecisionStatus.ConditionalCandidate,(SuefAdjacentDecisionArm)i,
                    gain,debit[i],worst,false);
        }
        return selected is null?new(SuefAdjacentDecisionStatus.NoRobustExpansion,null,null,null,null,improves):
            selected with {InvestmentImprovesBare=improves};
    }
}
