using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefIndustrialCapitalTests
{
    [Fact]
    public void CommissionedIndustrialCapitalUsesNativeTreasuryAndFixedMaintenanceWithoutNewGoods()
    {
        var owner=new CivilizationId(1UL);
        var treasury=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(owner,0UL)})
            .CloseVerifiedSuefFirstCycle("test",new Dictionary<CivilizationId,BigInteger>{
                {owner,GlobalArenaMoneyScale.FromMoneyMicro(10_000_000UL)}});
        var node=new PhysicalTacticalTileId(new GoldbergParameters(2,0),new StrategicCellId(1UL));
        var pending=new SuefIndustrialCapitalProject(owner,1UL,node,SuefIndustrialFamily.Metallurgy,
            1_000_000UL,1_000_000UL,0UL,false);
        var second=pending with {Id=2UL,Family=SuefIndustrialFamily.Mechanical};
        var rows=Enum.GetValues<SuefIndustrialFamily>().Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(13U),123_456UL))
            .Append(new(SuefIndustrialFamily.Metallurgy,FoundationElectricityCommodity.Item,250_000UL)).ToArray();
        var policy=new SuefIndustrialMaintenancePolicy(rows);
        Assert.Empty(policy.Project(treasury).Cargo);
        var funded=treasury.ApplyVerifiedSuefIndustrialProjects(new[]{second,pending});
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(8_000_000UL),funded.Get(owner).CashScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2_000_000UL),funded.Get(owner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(policy.Project(funded).Cargo);
        Assert.Empty(policy.Project(funded).Electricity);
        var firstReady=pending with {CompletedWorkMicro=1_000_000UL,Activated=true};
        var secondReady=second with {CompletedWorkMicro=1_000_000UL,Activated=true};
        var active=funded.ApplyVerifiedSuefIndustrialProjects(new[]{firstReady,secondReady});
        Assert.Equal(funded.Accounts.ToArray(),active.Accounts.ToArray());
        Assert.Equal(246_912UL,Assert.Single(policy.Project(active).Cargo).DemandMicro);
        Assert.Equal(250_000UL,Assert.Single(policy.Project(active).Electricity).RequestedMicro);
        Assert.Equal(3,policy.Project(active).Contributions.Count);
        Assert.Same(active,active.ApplyVerifiedSuefIndustrialProjects(new[]{secondReady,firstReady}));
        Assert.Throws<InvalidOperationException>(()=>active.ApplyVerifiedSuefIndustrialProjects(new[]{pending,secondReady}));
        Assert.Throws<InvalidOperationException>(()=>active.ApplyVerifiedSuefIndustrialProjects(new[]{firstReady}));
        Assert.Throws<InvalidOperationException>(()=>active.ApplyVerifiedSuefIndustrialProjects(new[]{firstReady,secondReady with {Family=SuefIndustrialFamily.Chemical}}));
        Assert.Throws<InvalidOperationException>(()=>active.ApplyVerifiedSuefIndustrialProjects(new[]{firstReady,secondReady,secondReady with {Id=3UL,FundedMoneyMicro=8_000_001UL}}));
        var closed=active.CloseVerifiedSuefNextCycle(2UL,"test",new Dictionary<CivilizationId,BigInteger>{{owner,BigInteger.Zero}});
        Assert.Equal(active.SuefIndustrialProjects.ToArray(),closed.SuefIndustrialProjects.ToArray());
        Assert.Equal(policy.Project(active).Cargo.ToArray(),policy.Project(closed).Cargo.ToArray());
        Assert.Throws<ArgumentException>(()=>new SuefIndustrialMaintenancePolicy(rows.Append(rows[0])));
        Assert.Throws<ArgumentException>(()=>new SuefIndustrialMaintenancePolicy(rows.Select(r=>r with {Item=new CommodityId(22U)})));
    }

    [Fact]
    public void MaintenanceAggregatesFractionalCapitalBeforeRounding()
    {
        var owner=new CivilizationId(1UL);
        var node=new PhysicalTacticalTileId(new GoldbergParameters(2,0),new StrategicCellId(1UL));
        var treasury=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(owner,0UL)})
            .CloseVerifiedSuefFirstCycle("test",new Dictionary<CivilizationId,BigInteger>{{owner,GlobalArenaMoneyScale.FromMoneyMicro(10UL)}});
        var first=new SuefIndustrialCapitalProject(owner,1UL,node,SuefIndustrialFamily.Metallurgy,1UL,1UL,1UL,true);
        var second=first with {Id=2UL,Family=SuefIndustrialFamily.Mechanical};
        var policy=new SuefIndustrialMaintenancePolicy(Enum.GetValues<SuefIndustrialFamily>()
            .Select(f=>new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(13U),500_000UL)));
        Assert.Empty(policy.Project(treasury.ApplyVerifiedSuefIndustrialProjects(new[]{first})).Cargo);
        var combined=policy.Project(treasury.ApplyVerifiedSuefIndustrialProjects(new[]{first,second}));
        Assert.Equal(1UL,Assert.Single(combined.Cargo).DemandMicro);
        Assert.Equal(1UL,combined.Contributions.Single(r=>r.Family==SuefIndustrialFamily.Metallurgy).DemandMicro);
        Assert.Equal(0UL,combined.Contributions.Single(r=>r.Family==SuefIndustrialFamily.Mechanical).DemandMicro);
        Assert.Throws<ArgumentException>(()=>new SuefIndustrialMaintenancePolicy(Enum.GetValues<SuefIndustrialFamily>()
            .Select(f=>new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(3U),500_000UL))));
    }
}
