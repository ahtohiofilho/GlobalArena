using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefSubmarineCombatTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type,ulong tile)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=SuefIndustrialFamily.Naval,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,
            Embarkation=new SuefMilitaryEmbarkation(Tile(9),1000UL,type==3U)};
    private static SuefMilitaryUnitDefinition Type(uint id,SuefMilitaryDomain domain,SuefMilitaryDomain mask)
        =>new(id,SuefIndustrialFamily.Naval,1UL,1UL,new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
            new SuefMilitaryTacticalProfile(domain,mask,20U,10U,1U,2U));
    private static SuefMilitaryUnitPolicy Policy()
        =>new(new[]{
            Type(1U,SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.SurfaceNaval),
            Type(2U,SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.SurfaceNaval|SuefMilitaryDomain.Submarine),
            Type(3U,SuefMilitaryDomain.Submarine,SuefMilitaryDomain.SurfaceNaval|SuefMilitaryDomain.Submarine)},
            groundEffortUnitsPerTurn:2U,combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,
            coastalTransport:new SuefMilitaryCoastalTransportPolicy(1UL,250_000U),persistentEmbarkation:true,
            surfaceNavalEnabled:true,submarineEnabled:true);
    private static BaselineDiplomacyRuntimeState Enemies=>BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);

    [Fact]
    public void SurfaceAndSubmergedBandsDoNotBlockEachOther()
    {
        var surface=Unit(1,A,1,1);var sub=Unit(2,B,3,2);var units=new[]{surface,sub};
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(new[]{surface,sub.WithVerifiedPosition(Tile(1),sub.StrategicCellId,sub.Embarkation)},1));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(new[]{sub,Unit(3,B,3,2)},3));
        var orders=new[]{new SuefMilitaryMoveOrder(A,surface.Id,Tile(1),Tile(2)),new SuefMilitaryMoveOrder(B,sub.Id,Tile(2),Tile(1))};
        var result=SuefSimultaneousGroundMovement.Resolve(units,orders,1,Enemies);
        Assert.Equal(new[]{surface.Id,sub.Id},result.Accepted.ToArray());Assert.Empty(result.Contacts);
        var other=Unit(3,A,3,1);
        var blocked=SuefSimultaneousGroundMovement.Resolve(new[]{other,sub},
            new[]{new SuefMilitaryMoveOrder(A,other.Id,Tile(1),Tile(2)),orders[1]},3,Enemies);
        Assert.Empty(blocked.Accepted);Assert.Single(blocked.Contacts);
    }

    [Fact]
    public void SubmarineAttacksSurfaceButOnlyCapableShipsCanReturnFire()
    {
        var sub=Unit(1,A,3,1);var ship=Unit(2,B,1,1);var escort=Unit(3,B,2,2);
        var policy=Policy();
        Assert.True(policy.CanEngage(sub,ship));Assert.False(policy.CanEngage(ship,sub));
        Assert.True(policy.CanEngage(escort,sub));Assert.True(policy.CanEngage(sub,escort));
        bool Range(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)=>a.IsAtSea && b.IsAtSea;
        var attack=new SuefMilitaryEngagementOrder(A,sub.Id,ship.Id);
        var units=new[]{sub,ship};
        policy.Combat!.Validate(units,new[]{attack},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,Enemies,policy,Range);
        Assert.Throws<InvalidOperationException>(()=>policy.Combat!.Validate(units,
            new[]{new SuefMilitaryEngagementOrder(B,ship.Id,sub.Id)},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,Enemies,policy,Range));
        var result=SuefSimultaneousCombat.Resolve(units,units,new[]{attack},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.Same(sub,result[0]);Assert.Equal(666_667UL,result[1].IntegrityMicro);
        var versusEscort=new[]{sub,escort};
        var exchanged=SuefSimultaneousCombat.Resolve(versusEscort,versusEscort,
            new[]{new SuefMilitaryEngagementOrder(A,sub.Id,escort.Id)},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,new[]{new SuefMilitaryEngagementOrder(B,escort.Id,sub.Id)});
        Assert.All(exchanged,u=>Assert.Equal(666_667UL,u.IntegrityMicro));
        Assert.True(exchanged[0].IsSubmerged);Assert.Equal(sub.Embarkation,exchanged[0].Embarkation);
    }
}
