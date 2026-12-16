using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefAirCombatTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type,ulong tile)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=type==3U?SuefIndustrialFamily.Aeronautics:SuefIndustrialFamily.Infantry,
            TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,AirBase=type==3U?Tile(9):null};
    private static SuefMilitaryUnitDefinition Type(uint id,SuefIndustrialFamily family,SuefMilitaryDomain domain,SuefMilitaryDomain mask)
        =>new(id,family,1UL,1UL,new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
            new SuefMilitaryTacticalProfile(domain,mask,20U,10U,1U,2U));
    private static SuefMilitaryUnitPolicy Policy()
        =>new(new[]{
            Type(1U,SuefIndustrialFamily.Infantry,SuefMilitaryDomain.Land,SuefMilitaryDomain.Land),
            Type(2U,SuefIndustrialFamily.Infantry,SuefMilitaryDomain.Land,SuefMilitaryDomain.Land|SuefMilitaryDomain.Air),
            Type(3U,SuefIndustrialFamily.Aeronautics,SuefMilitaryDomain.Air,SuefMilitaryDomain.Land|SuefMilitaryDomain.Air)},
            groundEffortUnitsPerTurn:2U,combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,airEnabled:true);
    private static BaselineDiplomacyRuntimeState Enemies=>BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);

    [Fact]
    public void AirBandAllowsEnemyOverflightButBlocksSameBandHostileCrossing()
    {
        var ground=Unit(1,A,1,1);var plane=Unit(2,B,3,2);
        var colocated=plane.WithVerifiedPosition(Tile(1),plane.StrategicCellId);
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(new[]{ground,colocated},1));
        Assert.Equal(plane.AirBase,colocated.AirBase);
        Assert.True(WarfareRuntimeState.CanAdmitTacticalSlot(new[]{plane},A,SuefIndustrialFamily.Infantry,1));
        var orders=new[]{new SuefMilitaryMoveOrder(A,ground.Id,Tile(1),Tile(2)),new SuefMilitaryMoveOrder(B,plane.Id,Tile(2),Tile(1))};
        var accepted=SuefSimultaneousGroundMovement.Resolve(new[]{ground,plane},orders,1,Enemies);
        Assert.Equal(new[]{ground.Id,plane.Id},accepted.Accepted.ToArray());Assert.Empty(accepted.Contacts);
        var fighter=Unit(3,A,3,1);
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(new[]{fighter,colocated},3));
        var blocked=SuefSimultaneousGroundMovement.Resolve(new[]{fighter,plane},new[]{
            new SuefMilitaryMoveOrder(A,fighter.Id,Tile(1),Tile(2)),orders[1]},3,Enemies);
        Assert.Empty(blocked.Accepted);Assert.Single(blocked.Contacts);
    }

    [Fact]
    public void AirToLandAndAntiAirUseTheSameDirectionalCombatBudget()
    {
        var plane=Unit(1,A,3,1);var infantry=Unit(2,B,1,1);var antiAir=Unit(3,B,2,2);
        var policy=Policy();
        Assert.True(policy.CanEngage(plane,infantry));Assert.False(policy.CanEngage(infantry,plane));
        Assert.True(policy.CanEngage(antiAir,plane));Assert.True(policy.CanEngage(plane,antiAir));
        bool Range(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)=>a.IsAir || b.IsAir;
        var attack=new SuefMilitaryEngagementOrder(A,plane.Id,infantry.Id);
        var units=new[]{plane,infantry};
        policy.Combat!.Validate(units,new[]{attack},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,Enemies,policy,Range);
        Assert.Throws<InvalidOperationException>(()=>policy.Combat!.Validate(units,
            new[]{new SuefMilitaryEngagementOrder(B,infantry.Id,plane.Id)},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,Enemies,policy,Range));
        var result=SuefSimultaneousCombat.Resolve(units,units,new[]{attack},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.Same(plane,result[0]);Assert.Equal(666_667UL,result[1].IntegrityMicro);
        var exchange=new[]{plane,antiAir};
        var resolved=SuefSimultaneousCombat.Resolve(exchange,exchange,
            new[]{new SuefMilitaryEngagementOrder(A,plane.Id,antiAir.Id)},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),policy,new[]{new SuefMilitaryEngagementOrder(B,antiAir.Id,plane.Id)});
        Assert.All(resolved,u=>Assert.Equal(666_667UL,u.IntegrityMicro));
        Assert.Equal(plane.AirBase,resolved[0].AirBase);
        var opposingPlane=Unit(4,B,3,2);Assert.True(policy.CanEngage(plane,opposingPlane));
    }
}
