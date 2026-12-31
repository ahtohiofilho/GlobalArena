using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLevelTerritorialClaimAuditTests
{
    private const ulong U=1_000_000;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);

    [Fact]
    public void RevisedOutputUsesCanonicalAssetGroupsAndConservesWorkerShares()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1));
        var owner=new CivilizationId(1);
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var wood=new FoundationProductiveTarget(node,FoundationProductiveActivity.Forestry);
        var stock=new[]{new SuefTerritorialClaimAudit.Stock(owner,farm,4*U,3*U,2*U),
            new SuefTerritorialClaimAudit.Stock(owner,wood,U,U,2*U)};
        var a=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(1),owner,farm,
            PhysicalWorkerOccupation.Agriculture,new CommodityId(3),U/2,(BigInteger)U*U/2,U);
        var b=a with {Worker=new PhysicalWorkerId(2),Effort=U,Work=(BigInteger)U*U/4};
        var c=a with {Worker=new PhysicalWorkerId(3),Effort=U,Work=0};
        var logger=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(4),owner,wood,
            PhysicalWorkerOccupation.Forestry,new CommodityId(1),U,(BigInteger)U*U,U);
        SuefLevelTerritorialClaimAudit.Tile Read(SuefTerritorialClaimAudit.Stock[] assets,
            SuefTerritorialClaimAudit.Use[] rows,int dry=800)
            =>Assert.Single(SuefLevelTerritorialClaimAudit.Evaluate(Ladder,100,500_000,assets,rows,_=>dry));
        var mixed=Read(stock,new[]{a,b,c,logger});
        var group=mixed.Groups.Single(g=>g.Stock.Target==farm);
        Assert.Equal(new BigInteger(200),group.Claim.InstalledArea);
        Assert.Equal(new BigInteger(250),group.Claim.InstalledArea+group.Claim.AdditionalOperatingArea);
        Assert.Equal(new BigInteger(2_500_000),group.Asset.Effort);
        var response=mixed.Response!.Sites.Single(s=>s.Activity==group.Asset.Activity);
        var farmers=mixed.Workers.Where(w=>w.Item==a.Item).ToArray();
        Assert.Equal(3,farmers.Length);
        Assert.Equal(response.Output,farmers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Goods));
        Assert.Equal(group.Asset.Work,farmers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Work));
        Assert.Equal(BigInteger.Zero,farmers.Single(w=>w.Worker==c.Worker).Goods);
        var q1=farmers.Single(w=>w.Worker==a.Worker).Goods;
        var q2=farmers.Single(w=>w.Worker==b.Worker).Goods;
        Assert.True(BigInteger.Abs(q1-2*q2)<=1);
        var reversed=Read(stock.Reverse().ToArray(),new[]{logger,c,b,a});
        Assert.Equal(mixed.Groups.ToArray(),reversed.Groups.ToArray());
        Assert.Equal(mixed.Workers.ToArray(),reversed.Workers.ToArray());
        var split=Read(stock,new[]{a with {Effort=U/4,Work=a.Work/2},a with {Effort=U/4,Work=a.Work/2},b,c,logger});
        Assert.Equal(mixed.Workers.ToArray(),split.Workers.ToArray());
        var idle=Read(stock,new[]{a,b,c});
        Assert.Equal(2,idle.Groups.Count);
        Assert.DoesNotContain(idle.Workers,w=>w.Item==logger.Item);
        Assert.Equal(BigInteger.Zero,idle.Response!.Sites.Single(s=>s.Activity==idle.Groups.Single(g=>g.Stock.Target==wood).Asset.Activity).Output);
        var conflict=Read(stock,new[]{a,b,c,logger},299);
        Assert.Null(conflict.Response);
        Assert.Empty(conflict.Workers);
        Assert.Equal(mixed.Groups.ToArray(),conflict.Groups.ToArray());
        Assert.Throws<ArgumentException>(()=>Read(stock,new[]{a,b with {Item=new CommodityId(4)}}));
        Assert.Throws<ArgumentException>(()=>Read(stock,new[]{a with {Owner=new CivilizationId(2)}}));
        Console.WriteLine("GA_TERRITORIAL09_ATTRIBUTION mixed=true split=true idle=true zero_h=true conflict=true conserved=true");
    }

    [Fact]
    public void RevisedTrialRetainsLevelOptimumAndOwnScarcityWithNoCompetingActivity()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1));
        var owner=new CivilizationId(1);
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var stock=new[]{new SuefTerritorialClaimAudit.Stock(owner,farm,8*U,8*U,2*U)};
        var workers=Enumerable.Range(1,8).Select(i=>new SuefTerritorialClaimAudit.Use(
            new PhysicalWorkerId((ulong)i),owner,farm,PhysicalWorkerOccupation.Agriculture,
            new CommodityId(3),U,(BigInteger)U*U,U)).ToArray();
        var roomy=Assert.Single(SuefLevelTerritorialClaimAudit.Evaluate(Ladder,100,500_000,stock,workers,_=>1000));
        var tight=Assert.Single(SuefLevelTerritorialClaimAudit.Evaluate(Ladder,100,500_000,stock,workers,_=>400));
        var a=Assert.Single(roomy.Response!.Sites);
        var b=Assert.Single(tight.Response!.Sites);
        Assert.Equal(4*a.TechnicalCapacity.Denominator,a.TechnicalCapacity.Numerator);
        Assert.Equal(a.UnconstrainedOutput,a.Output);
        Assert.True(b.Output<a.Output);
        Assert.Equal(8,tight.Workers.Count);
        Assert.Equal(b.Output,tight.Workers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Goods));
        Assert.Equal(8UL,SuefLevelTerritorialClaimAudit.TrialDensity);
        Assert.Equal(500_000U,SuefLevelTerritorialClaimAudit.TrialExtentMicro);
    }
}
