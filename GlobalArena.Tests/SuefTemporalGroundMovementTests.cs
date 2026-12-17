using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefTemporalGroundMovementTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,ulong tile)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL};
    private static SuefTimedGroundLeg Leg(MilitaryUnitRuntimeState u,ulong from,ulong to,ulong duration)
        =>new(new(u.Owner,u.Id,Tile(from),Tile(to)),duration);
    private static BaselineDiplomacyRuntimeState Enemies=>BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);

    [Fact]
    public void LaterDepartureMeetsEarlierReverseFlightWithoutCompletingEitherCrossing()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,3);
        var first=Leg(a,1,2,200_000UL);var reverse=Leg(a,2,3,400_000UL);
        var slow=Leg(b,3,2,500_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{first,slow,reverse},3,Enemies);
        var batch=Assert.Single(result.Arrivals);
        Assert.Equal(200_000UL,batch.AtMicro);Assert.Equal(first,Assert.Single(batch.Legs));
        Assert.Equal(new SuefMilitaryMovementContact(a.Id,b.Id),Assert.Single(result.Contacts));
        var reordered=SuefTemporalGroundMovement.Resolve(new[]{b,a},new[]{slow,first,reverse},3,Enemies);
        Assert.Equal(batch.AtMicro,Assert.Single(reordered.Arrivals).AtMicro);
        Assert.Equal(first,Assert.Single(reordered.Arrivals[0].Legs));
        Assert.Equal(result.Contacts.ToArray(),reordered.Contacts.ToArray());
        var neutral=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{first,reverse,slow},3,BaselineDiplomacyRuntimeState.Empty);
        Assert.Equal(first,Assert.Single(Assert.Single(neutral.Arrivals).Legs));Assert.Empty(neutral.Contacts);
    }

    [Fact]
    public void EqualArrivalConvergesWithoutProcessingOrderAdvantage()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,3);
        var first=Leg(a,1,2,300_000UL);var second=Leg(b,3,2,300_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{first,second},3,Enemies);
        Assert.Empty(result.Arrivals);
        Assert.Equal(new SuefMilitaryMovementContact(a.Id,b.Id),Assert.Single(result.Contacts));
        var faster=first with {DurationMicro=100_000UL};
        var staggered=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{second,faster},3,Enemies);
        Assert.Equal(faster,Assert.Single(Assert.Single(staggered.Arrivals).Legs));
        Assert.Single(staggered.Contacts);
        // A completes both crossings before B arrives; no contact at tile 2.
        var onward=Leg(a,2,4,100_000UL);
        var clear=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{faster,second,onward},3,Enemies);
        Assert.Equal(new[]{100_000UL,200_000UL,300_000UL},clear.Arrivals.Select(x=>x.AtMicro));
        Assert.Empty(clear.Contacts);
    }

    [Fact]
    public void ContactAtAnOriginStopsAUnitStillInTransit()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2);
        var incoming=Leg(a,1,2,100_000UL);var departure=Leg(b,2,3,400_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{incoming,departure},3,Enemies);
        Assert.Empty(result.Arrivals);
        Assert.Equal(new SuefMilitaryMovementContact(a.Id,b.Id),Assert.Single(result.Contacts));
        // Arrival at the exact completion tick releases the origin.
        var sameTime=incoming with {DurationMicro=400_000UL};
        var simultaneous=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{sameTime,departure},3,Enemies);
        Assert.Equal(2,Assert.Single(simultaneous.Arrivals).Legs.Count);
        Assert.Empty(simultaneous.Contacts);
    }
}
