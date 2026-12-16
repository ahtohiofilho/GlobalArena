using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefElectricalCapitalTests
{
    [Fact]
    public void FundingAndProgressAreConsecutiveAndCannotBeRewrittenOrDebitedTwice()
    {
        var owner=new CivilizationId(1UL);
        var treasury=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(owner,0UL)})
            .CloseVerifiedSuefFirstCycle("test",new Dictionary<CivilizationId,BigInteger>{{owner,GlobalArenaMoneyScale.FromMoneyMicro(20UL)}});
        var node=new PhysicalTacticalTileId(new GoldbergParameters(2,0),new StrategicCellId(1UL));
        var pending=new SuefElectricalCapitalProject(owner,1UL,node,null,4U,5UL,10UL,4UL,false);
        var funded=treasury.ApplyVerifiedSuefElectricalProjects(new[]{pending});
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(15UL),funded.Get(owner).CashScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(5UL),funded.Get(owner).TotalInfrastructureInvestmentScaled);
        var ready=pending with {CompletedWorkMicro=10UL,Activated=true};
        var completed=funded.ApplyVerifiedSuefElectricalProjects(new[]{ready});
        Assert.Equal(funded.Accounts.ToArray(),completed.Accounts.ToArray());
        Assert.Equal(ready,Assert.Single(completed.SuefElectricalProjects));
        Assert.Same(completed,completed.ApplyVerifiedSuefElectricalProjects(new[]{ready}));
        Assert.Throws<InvalidOperationException>(()=>completed.ApplyVerifiedSuefElectricalProjects(new[]{pending}));
        Assert.Throws<InvalidOperationException>(()=>completed.ApplyVerifiedSuefElectricalProjects(Array.Empty<SuefElectricalCapitalProject>()));
        Assert.Throws<InvalidOperationException>(()=>completed.ApplyVerifiedSuefElectricalProjects(new[]{ready with {FundedMoneyMicro=6UL}}));
        Assert.Throws<InvalidOperationException>(()=>completed.ApplyVerifiedSuefElectricalProjects(new[]{ready,ready}));
        Assert.Throws<InvalidOperationException>(()=>completed.ApplyVerifiedSuefElectricalProjects(new[]{ready,ready with {GeneratorId=2UL,FundedMoneyMicro=16UL}}));
        var closed=completed.CloseVerifiedSuefNextCycle(2UL,"test",new Dictionary<CivilizationId,BigInteger>{{owner,BigInteger.Zero}});
        Assert.Equal(ready,Assert.Single(closed.SuefElectricalProjects));
    }
}
