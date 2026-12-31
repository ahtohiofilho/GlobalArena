using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class FoundationMatchedTerritorialTrialTests
{
    private const ulong U=1_000_000;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);
    private static FoundationMatchedTerritorialTrial.Site Site(ulong tile,int area,int level,int workers,
        ulong natural=U)
    {
        ulong capital=Ladder.Levels[level-1];
        BigInteger effort=(BigInteger)workers*U;
        return new(tile,area,new CommodityId(3),new(tile,capital,capital,2*U,natural,effort,effort*U));
    }

    [Fact]
    public void EqualInvestmentAndWorkDoNotPredetermineTheWinningLayout()
    {
        var roomy=FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,
            new[]{Site(1,1000,4,8)},Enumerable.Range(1,8).Select(i=>Site((ulong)i,1000,1,1)));
        Assert.Equal(roomy.Concentrated.Budget,roomy.Dispersed.Budget);
        Assert.Equal(new BigInteger(8*U),roomy.Concentrated.Budget.Commissioned);
        Assert.Equal(new BigInteger(8*U),roomy.Concentrated.Budget.Effort);
        Assert.True(roomy.Concentrated.Output!.Value>roomy.Dispersed.Output!.Value);
        var tight=FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,
            new[]{Site(1,400,4,8)},Enumerable.Range(1,8).Select(i=>Site((ulong)i,400,1,1)));
        Assert.True(tight.Concentrated.Output!.Value<tight.Dispersed.Output!.Value);
        Assert.Equal(1,tight.Concentrated.OperationalShortages);
        Assert.Equal(0,tight.Dispersed.OperationalShortages);
        Assert.Equal(roomy.Dispersed.Output,tight.Dispersed.Output);
        var conflict=FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,
            new[]{Site(1,249,4,8)},Enumerable.Range(1,8).Select(i=>Site((ulong)i,249,1,1)));
        Assert.Equal(1,conflict.Concentrated.FootprintConflicts);
        Assert.Null(conflict.Concentrated.Output);
        Assert.NotNull(conflict.Dispersed.Output);
    }

    [Fact]
    public void ComparisonRejectsUnmatchedResourcesAndDuplicateTiles()
    {
        var a=new[]{Site(1,1000,2,2)};
        var b=new[]{Site(1,1000,1,1),Site(2,1000,1,1)};
        var r=FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,b);
        Assert.Equal(r,FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,b.Reverse()));
        Assert.Throws<ArgumentException>(()=>FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],b[0]}));
        Assert.Throws<ArgumentException>(()=>FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],Site(2,1000,1,2)}));
        Assert.Throws<ArgumentException>(()=>FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],Site(2,1000,2,1)}));
        Assert.Throws<ArgumentException>(()=>FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],b[1] with {Item=new CommodityId(4)}}));
        Assert.Throws<ArgumentException>(()=>FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],b[1] with {Asset=b[1].Asset with {Work=0}}}));
        var geographic=FoundationMatchedTerritorialTrial.Compare(Ladder,100,500_000,a,
            new[]{b[0],Site(2,1000,1,1,2*U)});
        Assert.True(geographic.Concentrated.Output!.Value<geographic.Dispersed.Output!.Value);
    }
}
