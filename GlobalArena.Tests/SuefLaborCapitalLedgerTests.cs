using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLaborCapitalLedgerTests
{
    [Fact]
    public void FirstCultivationNeedsRealWorkButNoMonetaryFundingAndUsesExistingStockLedger()
    {
        const ulong u=1_000_000UL;
        var owner=new CivilizationId(1UL);
        var node=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var target=new FoundationProductiveTarget(node,FoundationProductiveActivity.Agriculture);
        var empty=FoundationProductiveInfrastructureRuntimeState.CreateEmpty(FoundationTechnicalProductionCatalog.ProductiveReferences());
        // Illustrative RB and first structural scale only, not adopted
        // genesis time or a monetary grant.
        var rb=SuefBasicRevenueReference.FromNaturalCropField(new[]{true},new[]{u},u);
        var ladder=rb.CreateLadder(2,4,1,2);
        ulong nominal=ladder.Levels[0];
        const ulong required=500_000UL;
        var pending=empty.ReserveLaborOnlyAgriculture(target,owner,nominal,required);
        var project=Assert.Single(pending.Projects);
        Assert.Equal(0UL,project.FundedMoneyMicro);
        Assert.Equal(nominal,project.LaborCapitalMoneyMicro);
        Assert.Equal(nominal,pending.Read(target).PendingCapitalMoneyMicro);
        Assert.Equal(0UL,pending.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Empty(SuefSurvivingCapitalLedger.Commissioned(FoundationConstructionRuntimeState.Uninitialized,pending));
        Assert.Throws<InvalidOperationException>(()=>pending.Activate(project.Id));
        Assert.Throws<InvalidOperationException>(()=>pending.ReserveLaborOnlyAgriculture(target,owner,nominal,required));
        Assert.Throws<InvalidOperationException>(()=>pending.Reserve(target,owner,nominal,required));

        // Reuse the actual neutral simultaneous construction allocator:
        // nominal value is only the progress quote, no treasury action.
        var worker=new PhysicalWorkerId(1UL);
        var cursor=new Dictionary<PhysicalWorkerId,uint>{{worker,750_000U}};
        var partialWork=SuefTerrestrialConstructionCalendar.Allocate(new[]{worker},cursor,
            new FoundationConstructionProgress(project.StructuralCapitalMoneyMicro,project.RequiredWorkMicro,project.CompletedWorkMicro));
        Assert.Equal(250_000UL,partialWork.Total);
        var partial=pending.RecordWork(project.Id,partialWork.Total);
        Assert.Throws<InvalidOperationException>(()=>partial.Activate(project.Id));
        var second=partial.Projects.Single();
        var completion=SuefTerrestrialConstructionCalendar.Allocate(new[]{worker},new Dictionary<PhysicalWorkerId,uint>{{worker,0U}},
            new FoundationConstructionProgress(second.StructuralCapitalMoneyMicro,second.RequiredWorkMicro,second.CompletedWorkMicro));
        Assert.Equal(250_000UL,completion.Total);
        var built=partial.RecordWork(project.Id,completion.Total).Activate(project.Id);
        var key=new SuefCapitalAssetKey(owner,target,null,null);
        var gross=SuefSurvivingCapitalLedger.Commissioned(FoundationConstructionRuntimeState.Uninitialized,built);
        Assert.Equal(nominal,gross[key]);
        Assert.Equal(nominal,built.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,built.Projects.Single().FundedMoneyMicro);
        Assert.Throws<InvalidOperationException>(()=>built.ReserveLaborOnlyAgriculture(target,owner,nominal,required));
        Assert.Throws<InvalidOperationException>(()=>empty.ReserveLaborOnlyAgriculture(target with {Activity=FoundationProductiveActivity.Forestry},owner,nominal,required));
        var loss=SuefSurvivingCapitalLedger.Create(100).Advance(1,new Dictionary<SuefCapitalAssetKey,ulong>(),gross,
            Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        var degraded=loss.Advance(2,gross,gross,new[]{new SuefSurvivingCapitalLedger.Loss(key,nominal/4,0)});
        Assert.Equal(nominal-nominal/4,degraded.Read(key,nominal).SurvivingMoneyMicro);
        var upgrade=ladder.QuoteNext(built.Read(target).ActivatedCapitalMoneyMicro)!;
        Assert.Equal(nominal,upgrade.AdditionalMoneyMicro);
        var paid=built.Reserve(target,owner,upgrade.AdditionalMoneyMicro,required);
        var upgraded=paid.RecordWork(2,required).Activate(2);
        Assert.Equal(2*nominal,upgraded.Read(target).ActivatedCapitalMoneyMicro);
        Assert.Equal(nominal,upgraded.Projects.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)));
        Assert.Empty(empty.Projects);
        Console.WriteLine($"GA_ECON_GENESIS01A nominal_micro={nominal} paid_initial=0 work_micro={required} paid_upgrade={upgrade.AdditionalMoneyMicro} commissioned={2*nominal}");
    }
}
