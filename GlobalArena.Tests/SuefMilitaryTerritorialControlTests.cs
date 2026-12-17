using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryTerritorialControlTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL),C=new(3UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,ulong tile,ulong integrity=1_000_000UL,
        SuefIndustrialFamily family=SuefIndustrialFamily.Infantry)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=1U,Family=family,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,IntegrityMicro=integrity};

    [Fact]
    public void OnlyActualGroundPresenceControlsPhysicalTileAndHostileInterests()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2,0UL);var naval=Unit(3,B,3,family:SuefIndustrialFamily.Naval);
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy)
            .WithRelation(A,C,BaselineDiplomacyRelationKind.Ally);
        var rows=SuefMilitaryTerritorialControl.Project(new[]{a,b,naval},diplomacy,
            _=>new[]{C,B,B,A},_=>new[]{B,C});
        var row=Assert.Single(rows);
        Assert.Equal(Tile(1),row.Tile);Assert.Equal(A,row.Controller);
        Assert.Equal(new[]{A,B,C},row.ResidentOwners.ToArray());
        Assert.Equal(new[]{B,C},row.AssetOwners.ToArray());
        Assert.Equal(new[]{B},row.OccupiedEconomicOwners.ToArray());
        Assert.True(row.IsHostileOccupation);
        var neutral=Assert.Single(SuefMilitaryTerritorialControl.Project(new[]{a},
            BaselineDiplomacyRuntimeState.Empty,_=>new[]{B},_=>new[]{B}));
        Assert.False(neutral.IsHostileOccupation);
        var moved=a.WithVerifiedPosition(Tile(4),a.StrategicCellId);
        var movedRow=Assert.Single(SuefMilitaryTerritorialControl.Project(new[]{moved},diplomacy,
            n=>n==Tile(1)?new[]{B}:Array.Empty<CivilizationId>(),_=>Array.Empty<CivilizationId>()));
        Assert.Equal(Tile(4),movedRow.Tile);Assert.False(movedRow.IsHostileOccupation);
        Assert.Empty(SuefMilitaryTerritorialControl.Project(new[]{a.WithVerifiedIntegrity(0UL,System.Numerics.BigInteger.Zero)},
            diplomacy,_=>new[]{B},_=>new[]{B}));
    }

    [Fact]
    public void FormationCapacityAndControlAreBoundedAndIgnoreInactiveUnits()
    {
        var a=Unit(1,A,1);var b=Unit(2,A,1,family:SuefIndustrialFamily.HeavyLand);
        var c=Unit(3,A,1);var lost=Unit(4,B,1,0UL);
        var units=new[]{c,lost,b,a};
        Assert.True(WarfareRuntimeState.ValidTacticalSlot(units,3));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(units,2));
        Assert.False(WarfareRuntimeState.CanAdmitTacticalSlot(units,A,SuefIndustrialFamily.Infantry,3));
        Assert.True(WarfareRuntimeState.CanAdmitTacticalSlot(new[]{a,lost},A,SuefIndustrialFamily.HeavyLand,3));
        Assert.False(WarfareRuntimeState.CanAdmitTacticalSlot(new[]{a},A,SuefIndustrialFamily.Naval,3));
        Assert.False(WarfareRuntimeState.CanAdmitTacticalSlot(new[]{a},B,SuefIndustrialFamily.Infantry,3));
        Assert.False(WarfareRuntimeState.CanAdmitTacticalSlot(new[]{a},A,SuefIndustrialFamily.Infantry,1));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(new[]{a,Unit(5,B,1)},3));
        Assert.False(WarfareRuntimeState.ValidTacticalSlot(new[]{a,b,c,Unit(5,A,1)},3));
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var row=Assert.Single(SuefMilitaryTerritorialControl.Project(units,diplomacy,_=>new[]{B},_=>new[]{B}));
        Assert.Equal(new[]{a.Id,b.Id,c.Id},row.GarrisonIds.ToArray());
        Assert.Equal(a.Id,row.Garrison);
        Assert.True(row.IsHostileOccupation);
        var after=Assert.Single(SuefMilitaryTerritorialControl.Project(new[]{lost,b,c},diplomacy,_=>new[]{B},_=>new[]{B}));
        Assert.Equal(b.Id,after.Garrison);Assert.Equal(A,after.Controller);
        var expanded=units.Concat(Enumerable.Range(5,5).Select(i=>Unit((ulong)i,A,1))).ToArray();
        var large=Assert.Single(SuefMilitaryTerritorialControl.Project(expanded,diplomacy,_=>new[]{B},_=>new[]{B}));
        Assert.Equal(8,large.GarrisonIds.Count);
        Assert.Equal(a.Id,large.Garrison);Assert.Equal(A,large.Controller);Assert.True(large.IsHostileOccupation);
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryTerritorialControl.Project(expanded.Append(Unit(10,B,1)),
            diplomacy,_=>new[]{B},_=>new[]{B}));
    }

    [Fact]
    public void OwnerScopeDoesNotExposeRemoteGarrisonsOrExpandSight()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2);
        var rows=SuefMilitaryTerritorialControl.Project(new[]{b,a},BaselineDiplomacyRuntimeState.Empty,
            _=>Array.Empty<CivilizationId>(),_=>Array.Empty<CivilizationId>());
        Assert.Equal(new[]{Tile(1),Tile(2)},rows.Select(r=>r.Tile).ToArray());
        Assert.Equal(A,Assert.Single(SuefMilitaryTerritorialControl.ForOwner(rows,A,Array.Empty<PhysicalTacticalTileId>())).Controller);
        Assert.Equal(2,SuefMilitaryTerritorialControl.ForOwner(rows,A,new[]{Tile(2)}).Count);
        Assert.Empty(SuefMilitaryTerritorialControl.ForOwner(rows,C,new[]{Tile(3)}));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryTerritorialControl.Project(new[]{a,Unit(3,B,1)},
            BaselineDiplomacyRuntimeState.Empty,_=>Array.Empty<CivilizationId>(),_=>Array.Empty<CivilizationId>()));
    }
}
