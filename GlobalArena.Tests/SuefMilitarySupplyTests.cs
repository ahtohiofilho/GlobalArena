using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitarySupplyTests
{
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));

    [Fact]
    public void DeliveryUsesShortestUnblockedRouteAndBoundedReach()
    {
        var graph=new Dictionary<PhysicalTacticalTileId,PhysicalTacticalTileId[]>
        {
            [Tile(1)]=new[]{Tile(2),Tile(3)},[Tile(2)]=new[]{Tile(4)},
            [Tile(3)]=new[]{Tile(5)},[Tile(5)]=new[]{Tile(4)}
        };
        var blocked=new HashSet<PhysicalTacticalTileId>();
        IEnumerable<PhysicalTacticalTileId> Neighbors(PhysicalTacticalTileId t)
            =>graph.GetValueOrDefault(t,Array.Empty<PhysicalTacticalTileId>()).Where(n=>!blocked.Contains(n));
        var direct=SuefMilitarySupplyPolicy.Distances(Tile(1),3U,Neighbors);
        Assert.Equal(2U,direct[Tile(4)]);
        blocked.Add(Tile(2));
        var detour=SuefMilitarySupplyPolicy.Distances(Tile(1),3U,Neighbors);
        Assert.Equal(3U,detour[Tile(4)]);
        Assert.False(SuefMilitarySupplyPolicy.Distances(Tile(1),2U,Neighbors).ContainsKey(Tile(4)));
        blocked.Add(Tile(3));
        Assert.False(SuefMilitarySupplyPolicy.Distances(Tile(1),3U,Neighbors).ContainsKey(Tile(4)));
        Assert.Equal(1_000_000U,SuefMilitarySupplyPolicy.DeliveryMicro(0U,100_000U));
        Assert.Equal(833_333U,SuefMilitarySupplyPolicy.DeliveryMicro(2U,100_000U));
        Assert.Equal(769_230U,SuefMilitarySupplyPolicy.DeliveryMicro(3U,100_000U));
        Assert.Equal(0U,SuefMilitarySupplyPolicy.DeliveryMicro(null,100_000U));
    }

    [Fact]
    public void LastLegReducesOnlyRemoteShareWithoutChangingNeedOrLocalReceipts()
    {
        var owner=new CivilizationId(1UL);var unit=new MilitaryUnitId(1UL);var item=new CommodityId(3U);
        var remote=new SuefRealizedMaintenance.Asset(owner,Tile(1),item,null,null,null,null,60UL,MilitaryUnit:unit);
        var local=remote with {Node=Tile(2),DemandMicro=40UL};
        // 30/60 at port, 40/40 at landing; half the port receipt reaches unit.
        var shares=new[]{new SuefRealizedMaintenance.Share(remote,1UL,30,30,100),
            new SuefRealizedMaintenance.Share(local,1UL,40,0,200)};
        var supply=new Dictionary<MilitaryUnitId,SuefMilitarySupplyPolicy.Delivery>{{unit,new(Tile(1),500_000U)}};
        var baseline=Assert.Single(SuefSustainabilityPressure.ReadMaterials(shares));
        var delivered=Assert.Single(SuefSustainabilityPressure.ReadMaterials(shares,supply));
        Assert.Equal(100, (int)delivered.DemandMicro);
        Assert.Equal(7,(int)baseline.FulfilledNumerator);Assert.Equal(10,(int)baseline.Denominator);
        Assert.Equal(11,(int)delivered.FulfilledNumerator);Assert.Equal(20,(int)delivered.Denominator);
        Assert.Equal(9,(int)delivered.UnmetNumerator);
        supply[unit]=new(Tile(1),0U);
        var isolated=Assert.Single(SuefSustainabilityPressure.ReadMaterials(shares,supply));
        Assert.Equal(2,(int)isolated.FulfilledNumerator);Assert.Equal(5,(int)isolated.Denominator);
        Assert.Equal(100,(int)shares[0].BurdenNumerator);
    }
}
