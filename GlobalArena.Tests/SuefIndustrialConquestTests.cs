using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefIndustrialConquestTests
{
    [Fact]
    public void OwnershipChangesPreserveCapitalProgressLossAndOriginalInvestor()
    {
        var a=new CivilizationId(1UL);var b=new CivilizationId(2UL);var c=new CivilizationId(3UL);
        var node=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var original=new SuefIndustrialCapitalProject(a,1UL,node,SuefIndustrialFamily.Infantry,
            1000UL,100UL,100UL,true){LostMoneyMicro=400UL,LossResidual=new BigInteger(17)};
        var captured=original.WithConquestOwner(b);
        Assert.True(captured.IsValid);
        Assert.Equal(b,captured.Owner);Assert.Equal(a,captured.Investor);
        Assert.Equal(600UL,captured.SurvivingMoneyMicro);
        Assert.Equal(original,captured.WithConquestOwner(a));
        Assert.Same(captured,captured.WithConquestOwner(b));
        var recaptured=captured.WithConquestOwner(c);
        Assert.Equal(a,recaptured.Investor);Assert.Equal(c,recaptured.Owner);
        Assert.Equal(original,recaptured.WithConquestOwner(a));
        Assert.False(CivilizationTreasuryRuntimeState.MatchesIndustrialLoss(original,captured));
        var unfinished=new SuefIndustrialCapitalProject(a,2UL,node,SuefIndustrialFamily.Infantry,
            1000UL,100UL,40UL,false);
        var transferred=unfinished.WithConquestOwner(b);
        Assert.Equal(40UL,transferred.CompletedWorkMicro);Assert.False(transferred.Activated);
        Assert.Equal(unfinished,transferred.WithConquestOwner(a));
    }
}
