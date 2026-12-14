using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentDecisionEvidenceTests
{
    // Synthetic arithmetic fixture only: not a claim of a native profitable world.
    private static SuefAdjacentTrajectoryArm Arm(params long[] operating)
    {
        var maintenance=FoundationRealizedMaintenance.Evaluate(0UL,0UL,null);
        var turns=operating.Select(value=>
        {
            var row=new SuefTwoNodeCommodityEstimate(
                new(new CommodityId(3U),0UL,0UL,0UL,0UL),0UL,0UL,0UL,0UL,null,null,
                maintenance,maintenance,BigInteger.Max(value,0),BigInteger.Max(-value,0),0);
            return new SuefAdjacentTrajectoryTurn(new(new[]{row}),Array.Empty<SuefAdjacentTrajectoryWorker>(),0UL);
        }).ToArray();
        return new(turns);
    }

    [Fact]
    public void ConditionalGainMustSurviveBothModelsStressAndEveryCashClose()
    {
        var a=new[]{Arm(0,0),Arm(3,3),Arm(-4,20),Arm(4,4),Arm(3,3)};
        var b=new[]{Arm(0,0),Arm(2,3),Arm(-4,20),Arm(4,4),Arm(3,3)};
        BigInteger[] debit={0,0,5,2,7};
        var result=SuefAdjacentDecisionEvidence.ReadMatched(a,b,debit,10,2,1);
        Assert.Equal(SuefAdjacentDecisionStatus.ConditionalCandidate,result.Status);
        Assert.Equal(SuefAdjacentDecisionArm.Productive,result.Candidate);
        Assert.Equal(new BigInteger(5),result.ConservativeGainScaled);
        Assert.Equal(new BigInteger(2),result.OpeningDebitScaled);
        Assert.Equal(new BigInteger(8),result.WorstProjectedCashScaled);
        Assert.True(result.InvestmentImprovesBare);
        var noStress=SuefAdjacentDecisionEvidence.ReadMatched(a,b,debit,10,0,0);
        Assert.Equal(SuefAdjacentDecisionArm.Logistics,noStress.Candidate);
        Assert.Equal(BigInteger.One,noStress.WorstProjectedCashScaled);
        var refused=SuefAdjacentDecisionEvidence.ReadMatched(a,b,debit,10,2,6);
        Assert.Equal(SuefAdjacentDecisionStatus.NoRobustExpansion,refused.Status);
        Assert.Null(refused.Candidate);
    }

    [Fact]
    public void PositiveInOnlyOneModelCannotQualifyAndMissingEvidenceIsNotAStayRecommendation()
    {
        var a=new[]{Arm(0),Arm(1),Arm(2),Arm(2),Arm(3)};
        var b=new[]{Arm(0),Arm(-1),Arm(-2),Arm(-2),Arm(-3)};
        BigInteger[] debit={0,0,1,1,2};
        var disagreement=SuefAdjacentDecisionEvidence.ReadMatched(a,b,debit,10,0,0);
        Assert.Equal(SuefAdjacentDecisionStatus.NoRobustExpansion,disagreement.Status);
        Assert.Null(disagreement.Candidate);
        var missing=SuefAdjacentColonizationTrajectory.Missing(SuefAdjacentEstimateEvidence.UnsupportedScope);
        var unavailable=SuefAdjacentDecisionEvidence.Read(missing,missing,0,0);
        Assert.Equal(SuefAdjacentDecisionStatus.Unavailable,unavailable.Status);
        Assert.Null(unavailable.Candidate);
    }
}
