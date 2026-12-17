using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefNativeMilitarySupplyTests
{
    private static PhysicalTacticalTileId Tile(ulong n)=>new(new GoldbergParameters(3,0),new StrategicCellId(n));

    [Fact]
    public void NativeAccessDoesNotDiscountDistanceOrImposeHopLimit()
    {
        var policy=SuefMilitarySupplyPolicy.Native();
        Assert.True(policy.NativeProcurement);
        var origin=Tile(1);
        var distances=SuefMilitarySupplyPolicy.Distances(origin,policy.MaximumSeaHops,t=>
            t.FineStrategicCellId.Value<30UL?new[]{Tile(t.FineStrategicCellId.Value+1UL)}:Array.Empty<PhysicalTacticalTileId>());
        Assert.Equal(29U,distances[Tile(30)]);
        Assert.Equal(SuefMilitarySupplyPolicy.Scale,SuefMilitarySupplyPolicy.DeliveryMicro(29U,policy.SeaCostPerHopMicro));
        Assert.Equal(SuefMilitarySupplyPolicy.Scale,SuefMilitarySupplyPolicy.DeliveryMicro(29U,policy.AirCostPerHopMicro));
        Assert.Equal(0U,SuefMilitarySupplyPolicy.DeliveryMicro(null,policy.SeaCostPerHopMicro));
    }

    [Fact]
    public void LastLegWorkUsesAdmittedCargoDistanceWithoutAnExtraDebit()
    {
        var owner=new CivilizationId(1UL);var unit=new MilitaryUnitId(1UL);
        var anchor=Tile(1);var landing=Tile(2);var province=new StrategicCellId(1UL);
        var need=new SuefMilitaryUnitDemand(unit,owner,anchor,province,new CommodityId(3U),ulong.MaxValue);
        var electricity=need with {Item=FoundationElectricityCommodity.Item,DemandMicro=1UL};
        var local=need with {Node=landing,DemandMicro=1UL};
        var access=new Dictionary<MilitaryUnitId,SuefMilitarySupplyPolicy.Delivery>
            {{unit,new(anchor,SuefMilitarySupplyPolicy.Scale,3U,true)}};
        var work=Assert.Single(SuefMilitarySupplyPolicy.RequestedLastLeg(new[]{electricity,local,need},access));
        Assert.Equal(need,work.Need);Assert.True(work.Air);Assert.Equal(3U,work.Hops);
        Assert.Equal((UInt128)ulong.MaxValue*3U,work.CargoHopMicro);
        access[unit]=new(anchor,0U);
        Assert.Throws<InvalidOperationException>(()=>SuefMilitarySupplyPolicy.RequestedLastLeg(new[]{need},access));
        Assert.Empty(SuefMilitarySupplyPolicy.RequestedLastLeg(Array.Empty<SuefMilitaryUnitDemand>(),access));
        Assert.False(SuefMilitarySupplyPolicy.Native().LastLegWork);
        Assert.Throws<ArgumentException>(()=>new SuefMilitarySupplyPolicy(1U,1U,1U,1U,lastLegWork:true));
    }

    [Fact]
    public void InaccessibleAnchorClaimsAreRetainedAsNeedsButNotProcured()
    {
        var owner=new CivilizationId(1UL);
        var province=new StrategicCellId(1UL);
        var item=new CommodityId(3U);
        var remote=new MilitaryUnitId(1UL);
        var accessible=new MilitaryUnitId(2UL);
        var anchor=Tile(1);var landing=Tile(2);
        var blocked=new SuefMilitaryUnitDemand(remote,owner,anchor,province,item,300_000UL);
        var local=blocked with {Node=landing,DemandMicro=200_000UL};
        var supplied=blocked with {Unit=accessible,DemandMicro=500_000UL};
        var needs=new[]{blocked,local,supplied};
        var access=new Dictionary<MilitaryUnitId,SuefMilitarySupplyPolicy.Delivery>
        {
            {remote,new(anchor,0U)},
            {accessible,new(anchor,SuefMilitarySupplyPolicy.Scale)}
        };
        var unreachable=SuefMilitarySupplyPolicy.UnreachableClaims(needs,access);
        Assert.Equal(blocked,Assert.Single(unreachable));
        Assert.Equal(new[]{local,supplied},SuefMilitarySupplyPolicy.AdmittedClaims(needs,unreachable).ToArray());
        Assert.Equal(1_000_000UL,needs.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        access[remote]=new(anchor,500_000U);
        Assert.Throws<InvalidOperationException>(()=>SuefMilitarySupplyPolicy.UnreachableClaims(needs,access));
    }
}
