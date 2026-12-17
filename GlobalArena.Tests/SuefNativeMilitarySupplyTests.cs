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
