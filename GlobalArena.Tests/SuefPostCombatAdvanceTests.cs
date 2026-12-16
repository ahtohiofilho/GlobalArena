using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefPostCombatAdvanceTests
{
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,ulong owner,ulong tile)
        =>new(new MilitaryUnitId(id),new CivilizationId(owner),new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL};
    private static MilitaryUnitRuntimeState Move(MilitaryUnitRuntimeState u,ulong tile)
        =>u.WithVerifiedPosition(Tile(tile),u.StrategicCellId);
    private static MilitaryUnitRuntimeState Dead(MilitaryUnitRuntimeState u)=>u.WithVerifiedIntegrity(0UL,BigInteger.Zero);
    private static SuefMilitaryMovementContact Contact(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)=>new(a.Id,b.Id);

    [Fact]
    public void VictoryCompletesOriginalIntentWithoutRestoringIntegrity()
    {
        var a=Unit(1,1,1);var b=Unit(2,2,2);
        var hurt=a.WithVerifiedIntegrity(600_000UL,BigInteger.Zero);
        var moves=SuefPostCombatAdvance.Resolve(new[]{a,b},new[]{hurt,Dead(b)},new[]{Move(a,2)},new[]{Contact(a,b)},1);
        var moved=Assert.Single(moves);
        Assert.Equal(a.Id,moved.Id);Assert.Equal(Tile(2),moved.TacticalTile!.Value);
        Assert.Equal(600_000UL,moved.IntegrityMicro);
        Assert.Equal(a.AcquisitionMoneyMicro,moved.AcquisitionMoneyMicro);
        Assert.Empty(SuefPostCombatAdvance.Resolve(new[]{a,b},new[]{a,b},new[]{Move(a,2)},new[]{Contact(a,b)},1));
        Assert.Empty(SuefPostCombatAdvance.Resolve(new[]{a,b},new[]{Dead(a),Dead(b)},new[]{Move(a,2)},new[]{Contact(a,b)},1));
        Assert.Empty(SuefPostCombatAdvance.Resolve(new[]{a,Dead(b)},new[]{a,Dead(b)},new[]{Move(a,2)},new[]{Contact(a,b)},1));
        Assert.Empty(SuefPostCombatAdvance.Resolve(new[]{a,b},new[]{a,Dead(b)},new[]{Move(a,2)},Array.Empty<SuefMilitaryMovementContact>(),1));
    }

    [Fact]
    public void CapacityAndAllRemainingOpponentsAreCheckedWithoutPriority()
    {
        var a=Unit(1,1,1);var b=Unit(2,2,2);var c=Unit(3,1,3);var d=Unit(4,2,2);
        var before=new[]{a,b,c,d};var after=new[]{a,Dead(b),c,Dead(d)};
        var previews=new[]{Move(a,2),Move(c,2)};
        var contacts=new[]{Contact(a,b),Contact(a,d),Contact(c,b),Contact(c,d)};
        Assert.Empty(SuefPostCombatAdvance.Resolve(before,after,previews,contacts,1));
        var accepted=SuefPostCombatAdvance.Resolve(before,after,previews,contacts,2);
        Assert.Equal(new[]{a.Id,c.Id},accepted.Select(u=>u.Id).ToArray());
        Assert.Equal(accepted.Select(u=>u.Id).ToArray(),SuefPostCombatAdvance.Resolve(before.Reverse().ToArray(),
            after.Reverse().ToArray(),previews.Reverse().ToArray(),contacts.Reverse().ToArray(),2).Select(u=>u.Id).ToArray());
        Assert.Empty(SuefPostCombatAdvance.Resolve(before,new[]{a,Dead(b),c,d},previews,contacts,3));
        var neutral=Unit(5,3,2);
        Assert.Empty(SuefPostCombatAdvance.Resolve(before.Append(neutral).ToArray(),after.Append(neutral).ToArray(),previews,contacts,3));
    }
}
