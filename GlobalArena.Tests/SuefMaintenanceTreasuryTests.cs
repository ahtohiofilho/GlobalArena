using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Tests;

public sealed class SuefMaintenanceTreasuryTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static Dictionary<CivilizationId,BigInteger> Amounts(BigInteger a,BigInteger b)=>new(){{A,a},{B,b}};
    private static CivilizationTreasuryRuntimeState First()=>CivilizationTreasuryRuntimeState.CreateOpening(
        new[]{(A,0UL),(B,0UL)}).CloseVerifiedSuefFirstCycle("test",Amounts(
            GlobalArenaMoneyScale.FromMoneyMicro(10),GlobalArenaMoneyScale.FromMoneyMicro(3)));

    [Fact]
    public void VerifiedMaintenanceIsLimitedToCashAfterGrowthAndNeverBecomesDebt()
    {
        var first=First();
        var reserved=first.DebitVerifiedSuefGrowth(new Dictionary<CivilizationId,BigInteger>{{A,2}});
        var scale=GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var settled=reserved.DebitVerifiedSuefMaintenance(1,Amounts(9*scale,scale+1));
        Assert.Equal(BigInteger.Zero,settled.Get(A).CashScaled);
        Assert.Equal(8*scale,settled.Get(A).TotalSuefMaintenanceDebitsScaled);
        Assert.Equal(2*scale-1,settled.Get(B).CashScaled);
        Assert.Equal(scale+1,settled.Get(B).TotalSuefMaintenanceDebitsScaled);
        Assert.Equal(2*scale,settled.Get(A).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(1UL,settled.LastSuefMaintenanceSettlementCycleOrdinal);
        Assert.Throws<InvalidOperationException>(()=>settled.DebitVerifiedSuefMaintenance(1,Amounts(0,0)));
        var next=settled.CloseVerifiedSuefNextCycle(2,"test",Amounts(7,0));
        var done=next.DebitVerifiedSuefMaintenance(2,Amounts(0,0));
        Assert.Equal(new BigInteger(7),done.Get(A).CashScaled);
        Assert.Equal(8*scale,done.Get(A).TotalSuefMaintenanceDebitsScaled);
        Assert.Throws<InvalidOperationException>(()=>next.CloseVerifiedSuefNextCycle(3,"test",Amounts(0,0)));
        Assert.Equal(2UL,done.LastSuefMaintenanceSettlementCycleOrdinal);
    }

    [Fact]
    public void MissingNegativeOrLateActivationEvidenceIsRejected()
    {
        var first=First();
        Assert.Throws<InvalidOperationException>(()=>first.DebitVerifiedSuefMaintenance(1,Amounts(-1,0)));
        Assert.Throws<InvalidOperationException>(()=>first.DebitVerifiedSuefMaintenance(1,new Dictionary<CivilizationId,BigInteger>{{A,0}}));
        Assert.Throws<InvalidOperationException>(()=>first.DebitVerifiedSuefMaintenance(2,Amounts(0,0)));
        var late=first.CloseVerifiedSuefNextCycle(2,"test",Amounts(0,0));
        Assert.Throws<InvalidOperationException>(()=>late.DebitVerifiedSuefMaintenance(2,Amounts(0,0)));
        var empty=first.DebitVerifiedSuefMaintenance(1,Amounts(0,0));
        Assert.Equal(first.Accounts.ToArray(),empty.Accounts.ToArray());
        Assert.Equal(1UL,empty.LastSuefMaintenanceSettlementCycleOrdinal);
    }
}
