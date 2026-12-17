using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProductiveConquestTests
{
    [Fact]
    public void CaptureMovesEntirePoolIncludingLossAndPreservesEachHistoricalInvestor()
    {
        var a=new CivilizationId(1UL);var b=new CivilizationId(2UL);var c=new CivilizationId(3UL);
        var node=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var productive=FoundationProductiveInfrastructureRuntimeState.CreateEmpty(
            Enum.GetValues<FoundationProductiveActivity>().Select(activity=>new FoundationProductiveReference(activity,1000UL)))
            .Reserve(target,a,1000UL,100UL).RecordWork(1UL,100UL).Activate(1UL)
            .Reserve(target,a,500UL,100UL).RecordWork(2UL,40UL);
        var key=new SuefCapitalAssetKey(a,target,null,null);
        var gross=new Dictionary<SuefCapitalAssetKey,ulong>{{key,1000UL}};
        var capital=SuefSurvivingCapitalLedger.Create(new BigInteger(100UL))
            .Advance(1UL,gross,gross,new[]{new SuefSurvivingCapitalLedger.Loss(key,400UL,new BigInteger(17UL))});
        var transfers=new Dictionary<FoundationProductiveTarget,CivilizationId>{{target,b}};
        var captured=productive.AfterConquest(transfers);
        var migrated=capital.AfterProductiveConquest(transfers);
        Assert.Equal(b,captured.Read(target).ReservedOwner!.Value);
        Assert.Equal(1000UL,captured.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(500UL,captured.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(40UL,captured.Projects[1].CompletedWorkMicro);
        Assert.All(captured.Projects,p=>Assert.Equal(a,p.HistoricalInvestor));
        Assert.Equal(capital.Read(key,1000UL) with {Asset=key with {Owner=b}},migrated.Read(key with {Owner=b},1000UL));
        Assert.DoesNotContain(migrated.Entries,e=>e.Asset==key);
        Assert.Equal(productive.Projects.ToArray(),captured.AfterConquest(
            new Dictionary<FoundationProductiveTarget,CivilizationId>{{target,a}}).Projects.ToArray());
        var expanded=captured.RecordWork(2UL,60UL).Activate(2UL).Reserve(target,b,200UL,10UL);
        var again=expanded.AfterConquest(new Dictionary<FoundationProductiveTarget,CivilizationId>{{target,c}});
        Assert.All(again.Projects,p=>Assert.Equal(c,p.Investor));
        Assert.Equal(new[]{a,a,b},again.Projects.Select(p=>p.HistoricalInvestor).ToArray());
        Assert.Equal(1500UL,again.Read(target).ActivatedCapitalMoneyMicro);
    }
}
