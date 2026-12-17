using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefWaitingTransportTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));

    [Fact]
    public void WaitingTransportSurvivesLandMovementButHostileSurfaceOccupationRemovesOnlyVessel()
    {
        var ground=new MilitaryUnitRuntimeState(new MilitaryUnitId(1UL),A,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(1),AcquisitionMoneyMicro=1UL,
            WaitingTransport=new SuefWaitingTransport(Tile(2),new SuefMilitaryEmbarkation(Tile(3),1000UL))};
        var moved=ground.WithVerifiedPosition(Tile(4),ground.StrategicCellId);
        Assert.Equal(ground.WaitingTransport,moved.WaitingTransport);
        var damaged=moved.WithVerifiedIntegrity(800_000UL,System.Numerics.BigInteger.Zero);
        Assert.Equal(ground.WaitingTransport,damaged.WaitingTransport);
        var ship=new MilitaryUnitRuntimeState(new MilitaryUnitId(2UL),B,new StrategicCellId(1UL))
        {UnitType=2U,Family=SuefIndustrialFamily.Naval,TacticalTile=Tile(2),AcquisitionMoneyMicro=1UL,
            Embarkation=new SuefMilitaryEmbarkation(Tile(5),1000UL)};
        var units=new[]{damaged,ship};
        var eligible=new HashSet<MilitaryUnitId>{ship.Id};
        var enemies=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        Assert.Same(damaged,SuefWaitingTransport.Intercept(units,eligible,BaselineDiplomacyRuntimeState.Empty)[0]);
        Assert.Same(damaged,SuefWaitingTransport.Intercept(units,new HashSet<MilitaryUnitId>(),enemies)[0]);
        var intercepted=SuefWaitingTransport.Intercept(units,eligible,enemies);
        Assert.Null(intercepted[0].WaitingTransport);
        Assert.Equal(damaged.IntegrityMicro,intercepted[0].IntegrityMicro);
        Assert.Equal(damaged.TacticalTile,intercepted[0].TacticalTile);
        Assert.Equal(damaged.AcquisitionMoneyMicro,intercepted[0].AcquisitionMoneyMicro);
        Assert.Same(ship,intercepted[1]);
        Assert.Null(SuefWaitingTransport.Intercept(units.Reverse().ToArray(),eligible,enemies)[1].WaitingTransport);
        var departed=ship.WithVerifiedPosition(Tile(6),ship.StrategicCellId,ship.Embarkation);
        Assert.Same(damaged,SuefWaitingTransport.Intercept(new[]{damaged,departed},eligible,enemies)[0]);
    }
}
