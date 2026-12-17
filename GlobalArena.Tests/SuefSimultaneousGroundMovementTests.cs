using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefSimultaneousGroundMovementTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly BaselineDiplomacyRuntimeState Enemy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,ulong tile)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL};
    private static SuefMilitaryMoveOrder Move(MilitaryUnitRuntimeState u,ulong target)
        =>new(u.Owner,u.Id,u.TacticalTile!.Value,Tile(target));

    [Fact]
    public void SameOwnerSwapsAndRotationsUseCommonClosingOccupancy()
    {
        var a=Unit(1,A,1);var b=Unit(2,A,2);var c=Unit(3,A,3);
        var swap=SuefSimultaneousGroundMovement.Resolve(new[]{a,b},new[]{Move(a,2),Move(b,1)},1,Enemy);
        Assert.Equal(new[]{a.Id,b.Id},swap.Accepted.ToArray());Assert.Empty(swap.Contacts);
        var orders=new[]{Move(a,2),Move(b,3),Move(c,1)};
        var rotation=SuefSimultaneousGroundMovement.Resolve(new[]{a,b,c},orders,1,Enemy);
        Assert.Equal(new[]{a.Id,b.Id,c.Id},rotation.Accepted.ToArray());
        Assert.Empty(rotation.Contacts);
        Assert.Equal(rotation.Accepted.ToArray(),SuefSimultaneousGroundMovement.Resolve(new[]{c,b,a},orders.Reverse().ToArray(),1,Enemy).Accepted.ToArray());
    }

    [Fact]
    public void HostileConvergenceReverseCrossingAndStationaryContactDoNotMove()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2);
        var expected=new SuefMilitaryMovementContact(a.Id,b.Id);
        foreach(var orders in new[]{new[]{Move(a,3),Move(b,3)},new[]{Move(a,2),Move(b,1)},new[]{Move(a,2)}})
        {
            var result=SuefSimultaneousGroundMovement.Resolve(new[]{a,b},orders,3,Enemy);
            Assert.Empty(result.Accepted);Assert.Equal(expected,Assert.Single(result.Contacts));
            var reverse=SuefSimultaneousGroundMovement.Resolve(new[]{b,a},orders.Reverse().ToArray(),3,Enemy);
            Assert.Empty(reverse.Accepted);Assert.Equal(result.Contacts.ToArray(),reverse.Contacts.ToArray());
            var neutral=SuefSimultaneousGroundMovement.Resolve(new[]{a,b},orders,3,BaselineDiplomacyRuntimeState.Empty);
            Assert.Empty(neutral.Accepted);Assert.Empty(neutral.Contacts);
        }
        var withdrawal=SuefSimultaneousGroundMovement.Resolve(new[]{a,b},new[]{Move(a,2),Move(b,3)},1,Enemy);
        Assert.Equal(new[]{a.Id,b.Id},withdrawal.Accepted.ToArray());Assert.Empty(withdrawal.Contacts);
    }

    [Fact]
    public void UnboundedFriendlyConcentrationRetainsExclusiveOwnershipPerBand()
    {
        int unlimited=WarfareRuntimeState.UnboundedFriendlyCapacity;
        var ground=Enumerable.Range(1,8).Select(i=>Unit((ulong)i,A,1)).ToArray();
        var moves=ground.Select(u=>Move(u,2)).ToArray();
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(ground,unlimited));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(ground,3));
        Assert.True(WarfareRuntimeState.CanAdmitTacticalSlot(ground,A,SuefIndustrialFamily.Infantry,unlimited));
        Assert.False(WarfareRuntimeState.CanAdmitTacticalSlot(ground,B,SuefIndustrialFamily.Infantry,unlimited));
        var result=SuefSimultaneousGroundMovement.Resolve(ground,moves,unlimited,Enemy);
        Assert.Equal(ground.Select(u=>u.Id),result.Accepted);Assert.Empty(result.Contacts);
        var hostile=Unit(9,B,2);
        var blocked=SuefSimultaneousGroundMovement.Resolve(ground.Append(hostile).ToArray(),moves,unlimited,Enemy);
        Assert.Empty(blocked.Accepted);Assert.Equal(ground.Length,blocked.Contacts.Count);
        var neutral=SuefSimultaneousGroundMovement.Resolve(ground.Append(hostile).ToArray(),moves,unlimited,BaselineDiplomacyRuntimeState.Empty);
        Assert.Empty(neutral.Accepted);Assert.Empty(neutral.Contacts);

        MilitaryUnitRuntimeState Remote(ulong id,CivilizationId owner,bool air,bool sub)
            =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
            {UnitType=2U,Family=air?SuefIndustrialFamily.Aeronautics:SuefIndustrialFamily.Naval,
                TacticalTile=Tile(1),AcquisitionMoneyMicro=1UL,AirBase=air?Tile(4):null,
                Embarkation=air?null:new SuefMilitaryEmbarkation(Tile(4),1000UL,sub)};
        var fleet=Enumerable.Range(10,4).Select(i=>Remote((ulong)i,A,false,false))
            .Concat(Enumerable.Range(20,4).Select(i=>Remote((ulong)i,B,false,true)))
            .Concat(Enumerable.Range(30,4).Select(i=>Remote((ulong)i,B,true,false))).ToArray();
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(fleet,unlimited));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(fleet.Append(Remote(40,A,true,false)),unlimited));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(fleet.Append(Remote(41,A,false,true)),unlimited));
        var sailing=SuefSimultaneousGroundMovement.Resolve(fleet,fleet.Select(u=>Move(u,2)).ToArray(),unlimited,Enemy);
        Assert.Equal(fleet.Select(u=>u.Id),sailing.Accepted);Assert.Empty(sailing.Contacts);
    }

    [Fact]
    public void SaturationCancelsAllArrivalsAndPropagatesBlockedDepartureWithoutPriority()
    {
        var a=Unit(1,A,1);var b=Unit(2,A,2);var c=Unit(3,A,3);var d=Unit(4,A,4);
        var orders=new[]{Move(a,2),Move(b,3),Move(d,2)};
        var result=SuefSimultaneousGroundMovement.Resolve(new[]{a,b,c,d},orders,1,Enemy);
        Assert.Empty(result.Accepted);Assert.Empty(result.Contacts);
        var reversed=SuefSimultaneousGroundMovement.Resolve(new[]{d,c,b,a},orders.Reverse().ToArray(),1,Enemy);
        Assert.Empty(reversed.Accepted);
        var formation=SuefSimultaneousGroundMovement.Resolve(new[]{a,b,c,d},new[]{Move(a,2),Move(d,2)},3,Enemy);
        Assert.Equal(new[]{a.Id,d.Id},formation.Accepted.ToArray());
    }
}
