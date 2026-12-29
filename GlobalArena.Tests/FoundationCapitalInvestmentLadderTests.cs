using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationCapitalInvestmentLadderTests
{
    private const ulong U=1_000_000UL;
    [Fact]
    public void ExplicitCandidateLevelsQuoteOnlyTheDifferenceAndDoNotAssumeASequence()
    {
        foreach(var levels in new[]{
            new[]{U,2*U,4*U,8*U},
            new[]{U,10*U,100*U},
            new[]{U,2*U,3*U,5*U,8*U}})
        {
            var ladder=new FoundationCapitalInvestmentLadder(levels);
            ulong prior=0UL;
            for(int i=0;i<levels.Length;i++)
            {
                var quote=ladder.QuoteNext(prior)!;
                Assert.Equal(i,quote.CurrentLevel);
                Assert.Equal(i+1,quote.NextLevel);
                Assert.Equal(prior,quote.CurrentNominalMicro);
                Assert.Equal(levels[i],quote.NextNominalMicro);
                Assert.Equal(levels[i]-prior,quote.AdditionalMoneyMicro);
                Assert.Null(ladder.QuoteNext(prior,quote.AdditionalMoneyMicro));
                prior=levels[i];
            }
            Assert.Null(ladder.QuoteNext(prior));
        }
    }

    [Fact]
    public void RejectsOffLadderPendingAndMalformedProfilesWithoutRounding()
    {
        foreach(var levels in new[]{Array.Empty<ulong>(),new[]{0UL},new[]{U,U},new[]{2*U,U}})
            Assert.Throws<ArgumentException>(()=>new FoundationCapitalInvestmentLadder(levels));
        var ladder=new FoundationCapitalInvestmentLadder(new[]{U,2*U,4*U});
        Assert.Throws<ArgumentException>(()=>ladder.QuoteNext(U/2));
        Assert.Throws<ArgumentException>(()=>ladder.QuoteNext(U,U-1));
        Assert.Throws<ArgumentException>(()=>ladder.QuoteNext(U,U+1));
        Assert.Throws<ArgumentException>(()=>ladder.QuoteNext(4*U,1));
        var source=new[]{U,ulong.MaxValue};
        var wide=new FoundationCapitalInvestmentLadder(source);
        source[0]=2*U;
        Assert.Equal(U,wide.Levels[0]);
        Assert.Equal(ulong.MaxValue-U,wide.QuoteNext(U)!.AdditionalMoneyMicro);
        Assert.Null(wide.QuoteNext(ulong.MaxValue));
    }

    [Fact]
    public void ExistingProductiveLedgerPreservesWorkActivationAndContinuousLossSeparately()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var owner=new CivilizationId(1UL);
        var ladder=new FoundationCapitalInvestmentLadder(new[]{U,2*U,4*U});
        var state=FoundationProductiveInfrastructureRuntimeState.CreateEmpty(
            FoundationTechnicalProductionCatalog.ProductiveReferences());
        var first=ladder.QuoteNext(0)!;
        ulong work=FoundationConstructionWorkPolicy.RequiredWorkMicro(first.AdditionalMoneyMicro,2*U);
        state=state.Reserve(target,owner,first.AdditionalMoneyMicro,work);
        var pending=state.Read(target);
        Assert.Equal(0UL,pending.ActivatedCapitalMoneyMicro);
        Assert.Equal(U,pending.PendingCapitalMoneyMicro);
        Assert.Null(ladder.QuoteNext(pending.ActivatedCapitalMoneyMicro,pending.PendingCapitalMoneyMicro));
        var partial=state.RecordWork(1,work/2);
        Assert.Throws<InvalidOperationException>(()=>partial.Activate(1));
        Assert.Equal(0UL,partial.Read(target).ActivatedCapitalMoneyMicro);
        var commissioned=partial.RecordWork(1,work-work/2).Activate(1);
        var capital=commissioned.Read(target);
        Assert.Equal(U,capital.ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,capital.PendingCapitalMoneyMicro);
        Assert.Equal(U,ladder.QuoteNext(capital.ActivatedCapitalMoneyMicro)!.AdditionalMoneyMicro);

        // Real loss ledger: nominal tier is not rounded down when surviving
        // stock declines. Productivity continues to read the actual stock.
        var key=new SuefCapitalAssetKey(owner,target,null,null);
        var empty=new Dictionary<SuefCapitalAssetKey,ulong>();
        var gross=new Dictionary<SuefCapitalAssetKey,ulong>{{key,U}};
        var initial=SuefSurvivingCapitalLedger.Create(100).Advance(1,empty,gross,
            Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        var degraded=initial.Advance(2,gross,gross,new[]{new SuefSurvivingCapitalLedger.Loss(key,U/4,0)});
        ulong surviving=degraded.Read(key,U).SurvivingMoneyMicro;
        Assert.Equal(3*U/4,surviving);
        Assert.Equal(U,capital.ActivatedCapitalMoneyMicro);
        Assert.Equal(U,ladder.QuoteNext(capital.ActivatedCapitalMoneyMicro)!.AdditionalMoneyMicro);
        BigInteger Output(ulong stock)=>FoundationTileProductivityLaw.TotalOutputMicro(U,2*U,stock,capital.ReferenceMoneyMicro);
        Assert.True(Output(0)<Output(surviving)&&Output(surviving)<Output(U));
        Assert.Equal(0UL,state.Read(target).ActivatedCapitalMoneyMicro);
    }
}
