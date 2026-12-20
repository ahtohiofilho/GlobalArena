using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefSurfaceNavalCombatTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type,ulong tile,bool atSea)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=type==1U?SuefIndustrialFamily.Infantry:SuefIndustrialFamily.Naval,
            TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,Embarkation=atSea?new SuefMilitaryEmbarkation(Tile(9),1000UL):null};
    private static SuefMilitaryUnitPolicy Policy()
        =>new(new[]{
            new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,2U)),
            new SuefMilitaryUnitDefinition(2U,SuefIndustrialFamily.Naval,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.SurfaceNaval,20U,10U,1U,2U))},
            groundEffortUnitsPerTurn:2U,combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,
            coastalTransport:new SuefMilitaryCoastalTransportPolicy(1UL,250_000U),persistentEmbarkation:true,surfaceNavalEnabled:true);

    [Fact]
    public void SurfaceShipInterceptionDoesNotGivePassengerGroundWeaponsAtSea()
    {
        var ship=Unit(1,A,2,1,true);var passenger=Unit(2,B,1,2,true);
        var ground=Unit(3,B,1,3,false);
        var policy=Policy();var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        Assert.True(policy.CanEngage(ship,passenger));
        Assert.False(policy.CanEngage(passenger,ship));
        Assert.False(policy.CanEngage(ship,ground));
        var units=new[]{ship,passenger,ground};
        var order=new SuefMilitaryEngagementOrder(A,ship.Id,passenger.Id);
        bool Range(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)=>a.IsAtSea && b.IsAtSea &&
            a.TacticalTile!=b.TacticalTile;
        policy.Combat!.Validate(units,new[]{order},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,diplomacy,policy,Range);
        Assert.Throws<InvalidOperationException>(()=>policy.Combat!.Validate(units,
            new[]{new SuefMilitaryEngagementOrder(B,passenger.Id,ship.Id)},Array.Empty<MilitaryUnitId>(),
            (_,_,_)=>false,diplomacy,policy,Range));
        var resolved=SuefSimultaneousCombat.Resolve(units,units,new[]{order},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.Same(ship,resolved[0]);Assert.Equal(666_667UL,resolved[1].IntegrityMicro);
        Assert.Equal(passenger.Embarkation,resolved[1].Embarkation);Assert.Same(ground,resolved[2]);
    }

    [Fact]
    public void RiverContactsShareNavalCombatBudgetWithoutOccupyingBanks()
    {
        SuefMilitaryPosition River(ulong id)=>SuefMilitaryPosition.AtRiver(
            new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),new StrategicEdgeId(id)));
        var a=Unit(1,A,2,1,true).WithVerifiedPhysicalPosition(River(1),new StrategicCellId(1UL),
            new SuefMilitaryEmbarkation(Tile(9),1000UL));
        var b=Unit(2,B,2,2,true).WithVerifiedPhysicalPosition(River(2),new StrategicCellId(1UL),
            new SuefMilitaryEmbarkation(Tile(9),1000UL));
        var ground=Unit(3,B,1,1,false);
        var policy=Policy();var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var units=new[]{a,b,ground};
        Assert.True(policy.CanParticipateInCombat(a));Assert.True(policy.CanParticipateInCombat(b));
        Assert.False(policy.CanEngage(a,ground));Assert.False(policy.CanEngage(ground,a));
        bool Range(MilitaryUnitRuntimeState x,MilitaryUnitRuntimeState y)=>x.IsAtSea&&y.IsAtSea&&x.Position!=y.Position;
        var order=new SuefMilitaryEngagementOrder(A,a.Id,b.Id);
        policy.Combat!.Validate(units,new[]{order},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,diplomacy,policy,Range);
        Assert.Throws<InvalidOperationException>(()=>policy.Combat!.Validate(units,new[]{order},
            Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,diplomacy,policy,(_,_)=>false));
        var counter=new SuefMilitaryEngagementOrder(B,b.Id,a.Id);
        var result=SuefSimultaneousCombat.Resolve(units,units,new[]{order},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,new[]{counter});
        Assert.Equal(666_667UL,result[0].IntegrityMicro);Assert.Equal(666_667UL,result[1].IntegrityMicro);
        Assert.Equal(a.Position,result[0].Position);Assert.Equal(b.Position,result[1].Position);
        Assert.Null(result[0].TacticalTile);Assert.Null(result[1].TacticalTile);Assert.Same(ground,result[2]);
        // Detached range fixture only; the native geography tests verify real joins.
        var passenger=Unit(4,B,1,2,true).WithVerifiedPhysicalPosition(River(2),new StrategicCellId(1UL),
            new SuefMilitaryEmbarkation(Tile(9),1000UL));
        Assert.True(policy.CanParticipateInCombat(passenger));Assert.True(policy.CanEngage(a,passenger));
        Assert.False(policy.CanEngage(passenger,a));
    }

    [Fact]
    public void HostileSeaContactBlocksMotionAndShipsExchangeDamageSimultaneously()
    {
        var a=Unit(1,A,2,1,true);var b=Unit(2,B,2,2,true);var units=new[]{a,b};
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var moves=new[]{new SuefMilitaryMoveOrder(A,a.Id,Tile(1),Tile(2)),new SuefMilitaryMoveOrder(B,b.Id,Tile(2),Tile(1))};
        var contact=SuefSimultaneousGroundMovement.Resolve(units,moves,1,diplomacy);
        Assert.Empty(contact.Accepted);Assert.Single(contact.Contacts);
        var result=SuefSimultaneousCombat.Resolve(units,units,Array.Empty<SuefMilitaryEngagementOrder>(),contact.Contacts,
            Array.Empty<MilitaryUnitId>(),Policy(),Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.All(result,u=>Assert.Equal(666_667UL,u.IntegrityMicro));
        var reverse=SuefSimultaneousGroundMovement.Resolve(units.Reverse().ToArray(),moves.Reverse().ToArray(),1,diplomacy);
        Assert.Equal(contact.Contacts.ToArray(),reverse.Contacts.ToArray());
        var transport=Unit(3,A,1,1,true);
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(new[]{a,transport},2));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(new[]{a,b},2));
    }
}
