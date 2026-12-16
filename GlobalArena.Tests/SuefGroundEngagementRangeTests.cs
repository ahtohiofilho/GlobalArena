using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefGroundEngagementRangeTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static SuefMilitaryUnitDefinition Type(uint id,uint range)
        =>new(id,SuefIndustrialFamily.Infantry,1UL,1UL,new[]{new SuefMilitaryUnitNeed(new CommodityId(1U),1UL)},
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,range,2U));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,uint type)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=type,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(id),AcquisitionMoneyMicro=1UL,IntegrityMicro=1_000_000UL};

    [Fact]
    public void RangeCountsKnownHopsAndRemoteSightDoesNotRevealUnknownCrossings()
    {
        var edges=new[]{(Tile(1),Tile(2)),(Tile(2),Tile(3)),(Tile(3),Tile(4)),(Tile(2),Tile(5)),(Tile(5),Tile(1))};
        var graph=new SuefGroundEngagementRange(edges,new[]{Tile(3),Tile(4),Tile(6)});
        Assert.False(graph.CanReach(Tile(1),Tile(1),3U));
        Assert.False(graph.CanReach(Tile(1),Tile(2),0U));
        Assert.True(graph.CanReach(Tile(1),Tile(2),1U));
        Assert.False(graph.CanReach(Tile(1),Tile(3),1U));
        Assert.True(graph.CanReach(Tile(1),Tile(3),2U));
        Assert.False(graph.CanReach(Tile(1),Tile(4),2U));
        Assert.True(graph.CanReach(Tile(1),Tile(4),3U));
        Assert.False(graph.CanReach(Tile(1),Tile(6),100U));
        Assert.False(new SuefGroundEngagementRange(edges,Array.Empty<PhysicalTacticalTileId>()).CanReach(Tile(1),Tile(3),3U));
    }

    [Fact]
    public void LongRangeOrderDoesNotGrantShortRangeRetaliation()
    {
        var a=Unit(1,A,1);var b=Unit(3,B,2);var units=new[]{a,b};
        var combat=new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true);
        var catalogue=new SuefMilitaryUnitPolicy(new[]{Type(1,2U),Type(2,1U)},groundEffortUnitsPerTurn:2U,
            combat:combat,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true);
        var graph=new SuefGroundEngagementRange(new[]{(Tile(1),Tile(2)),(Tile(2),Tile(3))},new[]{Tile(1),Tile(3)});
        bool InRange(MilitaryUnitRuntimeState source,MilitaryUnitRuntimeState target)
            =>graph.CanReach(source.TacticalTile!.Value,target.TacticalTile!.Value,catalogue.ProfileFor(source)!.Range);
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var order=new SuefMilitaryEngagementOrder(A,a.Id,b.Id);
        var reverse=new SuefMilitaryEngagementOrder(B,b.Id,a.Id);
        combat.Validate(units,new[]{order},Array.Empty<MilitaryUnitId>(),(_,_,_)=>false,diplomacy,catalogue,InRange);
        Assert.Throws<InvalidOperationException>(()=>combat.Validate(units,new[]{reverse},Array.Empty<MilitaryUnitId>(),
            (_,_,_)=>false,diplomacy,catalogue,InRange));
        Assert.False(InRange(b,a));
        var result=SuefSimultaneousCombat.Resolve(units,units,new[]{order},Array.Empty<SuefMilitaryMovementContact>(),
            Array.Empty<MilitaryUnitId>(),catalogue,Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.Same(a,result[0]);
        Assert.Equal(750_000UL,result[1].IntegrityMicro);
        var contact=SuefSimultaneousCombat.Resolve(units,units,Array.Empty<SuefMilitaryEngagementOrder>(),
            new[]{new SuefMilitaryMovementContact(a.Id,b.Id)},Array.Empty<MilitaryUnitId>(),catalogue,
            Array.Empty<SuefMilitaryEngagementOrder>());
        Assert.All(contact,u=>Assert.Equal(750_000UL,u.IntegrityMicro));
    }
}
