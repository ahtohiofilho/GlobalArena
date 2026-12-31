using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialClaimAuditTests
{
    private const ulong U=1_000_000UL;
    [Fact]
    public void SharedAssetGroupsPreserveIdleStockAndFractionalEffectiveWork()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1));
        var owner=new CivilizationId(1);
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var wood=new FoundationProductiveTarget(node,FoundationProductiveActivity.Forestry);
        var stock=new[]{new SuefTerritorialClaimAudit.Stock(owner,farm,3*U,2*U,U),
            new SuefTerritorialClaimAudit.Stock(owner,wood,U,U,U)};
        var a=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(1),owner,farm,
            PhysicalWorkerOccupation.Agriculture,new CommodityId(3),U/2,(BigInteger)U*U/2,U);
        var b=a with {Worker=new PhysicalWorkerId(2),Effort=U,Work=(BigInteger)U*U/2};
        var c=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(3),owner,wood,
            PhysicalWorkerOccupation.Forestry,new CommodityId(1),U,(BigInteger)U*U,U);
        var profile=SuefTerritorialTrialCalibration.PlanAForAudit(1600);
        SuefTerritorialClaimAudit.Tile Read(SuefTerritorialClaimAudit.Stock[] assets,
            SuefTerritorialClaimAudit.Use[] rows,int dry=1600)
            =>Assert.Single(SuefTerritorialClaimAudit.Evaluate(profile,assets,rows,_=>dry));
        var idle=Read(stock,new[]{a,b});
        Assert.Equal(2,idle.Groups.Count);
        var agriculture=idle.Groups.Single(g=>g.Asset.Target==farm).Claim;
        var forestry=idle.Groups.Single(g=>g.Asset.Target==wood).Claim;
        Assert.Equal(new BigInteger(150),agriculture.InstalledArea);
        Assert.Equal(new BigInteger(1_500_000),agriculture.EffortMicro);
        Assert.Equal((BigInteger)U*U,agriculture.WorkNumerator);
        Assert.Equal(2*U,agriculture.SurvivingCapitalMoneyMicro);
        Assert.True(forestry.InstalledArea>0);
        Assert.Equal(BigInteger.Zero,forestry.EffortMicro);
        Assert.Equal(BigInteger.Zero,idle.Gradual!.Sites.Single(s=>s.Activity==forestry.Activity).OutputMicro);
        var alone=Read(new[]{stock[0]},new[]{a,b});
        Assert.True(idle.Gradual.Sites.Single(s=>s.Activity==agriculture.Activity).OutputMicro<Assert.Single(alone.Gradual!.Sites).OutputMicro);
        var mixed=Read(stock,new[]{a,b,c});
        Assert.All(mixed.Gradual!.Sites,s=>Assert.True(s.OutputMicro>0));
        var reversed=Read(stock.Reverse().ToArray(),new[]{c,b,a});
        Assert.Equal(mixed.Groups.ToArray(),reversed.Groups.ToArray());
        Assert.Equal(mixed.Gradual.Sites.ToArray(),reversed.Gradual!.Sites.ToArray());
        var split=Read(stock,new[]{a with {Effort=U/4,Work=a.Work/2},a with {Effort=U/4,Work=a.Work/2},b,c});
        Assert.Equal(mixed.Groups.ToArray(),split.Groups.ToArray());
        Assert.Equal(mixed.Gradual.Sites.ToArray(),split.Gradual!.Sites.ToArray());
        var conflict=Read(stock,new[]{a,b,c},1);
        Assert.Null(conflict.Gradual);
        Assert.Null(conflict.Scarcity);
        Assert.Equal(mixed.Groups.ToArray(),conflict.Groups.ToArray());
        Assert.Throws<ArgumentException>(()=>Read(stock,new[]{a,b with {Item=new CommodityId(4)}}));
        Assert.Throws<ArgumentException>(()=>Read(stock,new[]{a with {Owner=new CivilizationId(2)}}));
        Assert.Throws<ArgumentException>(()=>Read(stock,new[]{a,b,c,c}));
        Assert.Throws<ArgumentException>(()=>Read(new[]{stock[0],stock[0]},new[]{a}));
        Console.WriteLine("GA_TERRITORIAL05_GROUP_PASS mixed=true idle=true fractional=true split=true title=true conflict_report=true");
    }
}
