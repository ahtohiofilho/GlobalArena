using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefContinuousTerritorialClaimAuditTests
{
    private const ulong U=1_000_000;
    private static readonly FoundationCapitalInvestmentLadder Ladder=SuefBasicStructuralCalibration.Ladder(4);
    private static readonly FoundationTerritorialProductionPolicy Intensity=FoundationTerritorialProductionPolicy.SurfaceCandidate();

    [Fact]
    public void MixedInstalledAssetsUseUnboundedPressureAndExactIndividualAttribution()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1));
        var owner=new CivilizationId(1);
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var wood=new FoundationProductiveTarget(node,FoundationProductiveActivity.Forestry);
        var stocks=new[]{new SuefTerritorialClaimAudit.Stock(owner,farm,2*U,2*U,2*U),
            new SuefTerritorialClaimAudit.Stock(owner,wood,U,U,2*U)};
        var a=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(1),owner,farm,
            PhysicalWorkerOccupation.Agriculture,new CommodityId(3),U,(BigInteger)U*U,U);
        var b=a with {Worker=new PhysicalWorkerId(2),Work=(BigInteger)U*U/2};
        var c=a with {Worker=new PhysicalWorkerId(3),Work=0};
        var logger=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(4),owner,wood,
            PhysicalWorkerOccupation.Forestry,new CommodityId(1),U,(BigInteger)U*U,U);
        SuefContinuousTerritorialClaimAudit.Tile Read(SuefTerritorialClaimAudit.Stock[] stock,
            SuefTerritorialClaimAudit.Use[] work, int dry=1000,FoundationTerritorialProductionPolicy? intensity=null)
            =>Assert.Single(SuefContinuousTerritorialClaimAudit.Evaluate(Ladder,1000,intensity??Intensity,
                stock,work,_=>dry));

        var mixed=Read(stocks,new[]{a,b,c,logger});
        Assert.Equal(5*mixed.Response.PressureDenominator,mixed.Response.TotalPressureNumerator);
        Assert.Equal(2,mixed.Groups.Count);
        Assert.Equal(4,mixed.Workers.Count);
        var farmGroup=mixed.Groups.Single(g=>g.Stock.Target==farm);
        var farmers=mixed.Workers.Where(w=>w.Item==a.Item).ToArray();
        var q=mixed.Response.Sites.Single(s=>s.Activity==farmGroup.Use.Asset.Activity).Output;
        Assert.True(q>0);
        Assert.Equal(q,farmers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Goods));
        Assert.Equal(new BigInteger(3*U),farmGroup.Use.Asset.Effort);
        Assert.Equal(BigInteger.Zero,farmers.Single(w=>w.Worker==c.Worker).Goods);
        Assert.True(BigInteger.Abs(farmers[0].Goods-2*farmers[1].Goods)<=1);
        var reverse=Read(stocks.Reverse().ToArray(),new[]{logger,c,b,a});
        Assert.Equal(mixed.Groups.ToArray(),reverse.Groups.ToArray());
        Assert.Equal(mixed.Response.Sites.ToArray(),reverse.Response.Sites.ToArray());
        Assert.Equal(mixed.Workers.ToArray(),reverse.Workers.ToArray());
        var split=Read(stocks,new[]{a with {Effort=U/2,Work=a.Work/2},
            a with {Effort=U/2,Work=a.Work/2},b,c,logger});
        Assert.Equal(mixed.Workers.ToArray(),split.Workers.ToArray());

        var idle=Read(stocks,new[]{a,b,c});
        Assert.Equal(9*idle.Response.PressureDenominator,2*idle.Response.TotalPressureNumerator);
        Assert.DoesNotContain(idle.Workers,w=>w.Item==logger.Item);
        var alone=Read(new[]{stocks[0]},new[]{a,b,c});
        Assert.True(alone.Response.Sites[0].Output>idle.Response.Sites.Single(s=>s.Activity==farmGroup.Use.Asset.Activity).Output);
        var tiny=Read(stocks,new[]{a,b,c,logger},1);
        Assert.Equal(4,tiny.Workers.Count);
        Assert.Equal(5000*tiny.Response.PressureDenominator,tiny.Response.TotalPressureNumerator);
        Assert.True(tiny.Workers.Aggregate(BigInteger.Zero,(sum,w)=>sum+w.Goods)>0);
        Assert.Throws<ArgumentOutOfRangeException>(()=>Read(stocks,new[]{a,b,c,logger},0));
        Assert.Throws<ArgumentException>(()=>Read(stocks,new[]{a,b with {Item=new CommodityId(4)}}));
        Assert.Throws<ArgumentException>(()=>Read(stocks,new[]{a with {Owner=new CivilizationId(2)}}));
        var inconsistent=new FoundationTerritorialProductionPolicy(Enumerable.Range(1,20).Select(i=>
            new FoundationTerritorialActivityProfile(new CommodityId((uint)i),i==4?500_000U:1_000_000U,1_000_000U)));
        Assert.Throws<ArgumentException>(()=>Read(stocks,new[]{logger},intensity:inconsistent));
        Console.WriteLine("GA_TERRITORIAL12_GROUP_PASS mixed=true pressure_unbounded=true idle=true attribution=true split=true");
    }

    [Fact]
    public void IdleAndActiveCropsShareOnePressureProfileRegardlessOfCommodity()
    {
        var node=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1));
        var owner=new CivilizationId(1);
        var farm=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var stocks=new[]{new SuefTerritorialClaimAudit.Stock(owner,farm,U,U,2*U)};
        var worker=new SuefTerritorialClaimAudit.Use(new PhysicalWorkerId(1),owner,farm,
            PhysicalWorkerOccupation.Agriculture,new CommodityId(3),U,(BigInteger)U*U,U);
        var first=Assert.Single(SuefContinuousTerritorialClaimAudit.Evaluate(Ladder,1000,Intensity,stocks,new[]{worker},_=>1000));
        var other=Assert.Single(SuefContinuousTerritorialClaimAudit.Evaluate(Ladder,1000,Intensity,stocks,
            new[]{worker with {Item=new CommodityId(8)}},_=>1000));
        var idle=Assert.Single(SuefContinuousTerritorialClaimAudit.Evaluate(Ladder,1000,Intensity,stocks,
            Array.Empty<SuefTerritorialClaimAudit.Use>(),_=>1000));
        Assert.Equal(first.Response.TotalPressureNumerator,other.Response.TotalPressureNumerator);
        Assert.Equal(first.Response.Sites.ToArray(),other.Response.Sites.ToArray());
        Assert.Equal(idle.Response.PressureDenominator,2*idle.Response.TotalPressureNumerator);
        Assert.Empty(idle.Workers);
        Assert.Null(Assert.Single(idle.Groups).Item);
    }
}
