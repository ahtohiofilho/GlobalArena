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
        Assert.Empty(result.ContestedArrivals); // Interrupted in flight, not at arrival.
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
        Assert.Equal(new[]{first.Order,second.Order},result.ContestedArrivals.ToArray());
        var faster=first with {DurationMicro=100_000UL};
        var staggered=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{second,faster},3,Enemies);
        Assert.Equal(faster,Assert.Single(Assert.Single(staggered.Arrivals).Legs));
        Assert.Single(staggered.Contacts);
        Assert.Equal(second.Order,Assert.Single(staggered.ContestedArrivals));
        // A completes both crossings before B arrives; no contact at tile 2.
        var onward=Leg(a,2,4,100_000UL);
        var clear=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{faster,second,onward},3,Enemies);
        Assert.Equal(new[]{100_000UL,200_000UL,300_000UL},clear.Arrivals.Select(x=>x.AtMicro));
        Assert.Empty(clear.Contacts);
    }

    [Fact]
    public void FixedDomainsShareTheClockWithoutCrossBandReverseContacts()
    {
        MilitaryUnitRuntimeState Sea(ulong id,CivilizationId owner,ulong tile,bool submerged)
            =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
            {UnitType=2U,Family=SuefIndustrialFamily.Naval,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,
                Embarkation=new SuefMilitaryEmbarkation(Tile(9),1000UL,submerged)};
        var ship=Sea(1,A,1,false);
        var sub=Sea(2,B,2,true);
        var plane=new MilitaryUnitRuntimeState(new MilitaryUnitId(3UL),B,new StrategicCellId(1UL))
        {UnitType=3U,Family=SuefIndustrialFamily.Aeronautics,TacticalTile=Tile(2),AcquisitionMoneyMicro=1UL,AirBase=Tile(8)};
        var ground=Unit(4,A,3);
        var outShip=Leg(ship,1,2,500_000UL);var backShip=Leg(ship,2,1,500_000UL);
        var dive=Leg(sub,2,1,300_000UL);var fly=Leg(plane,2,1,100_000UL);
        var move=Leg(ground,3,4,200_000UL);
        var legs=new[]{outShip,dive,fly,move,backShip};
        var units=new[]{ship,sub,plane,ground};
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.Resolve(units,legs,3,Enemies));
        var result=SuefTemporalGroundMovement.Resolve(units,legs,3,Enemies,fixedDomains:true);
        Assert.Empty(result.Contacts);
        Assert.Equal(new[]{100_000UL,200_000UL,300_000UL,500_000UL,1_000_000UL},result.Arrivals.Select(b=>b.AtMicro));
        Assert.Equal(new[]{fly,move,dive,outShip,backShip},result.Arrivals.SelectMany(b=>b.Legs));
        var other=Sea(5,B,2,false);
        var opposite=Leg(other,2,1,250_000UL);
        var encounter=SuefTemporalGroundMovement.Resolve(new[]{ship,other,sub},new[]{outShip,opposite,dive},3,Enemies,fixedDomains:true);
        Assert.Equal(dive,Assert.Single(Assert.Single(encounter.Arrivals).Legs));
        Assert.Equal(new SuefMilitaryMovementContact(ship.Id,other.Id),Assert.Single(encounter.Contacts));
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

    [Fact]
    public void LongFinalLegCarriesOnlyElapsedTravelAndKeepsOriginalDuration()
    {
        var a=Unit(1,A,1);
        var first=Leg(a,1,2,200_000UL);var longLeg=Leg(a,2,3,2_100_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a},new[]{first,longLeg},3,Enemies,carryGround:true);
        Assert.Equal(first,Assert.Single(Assert.Single(result.Arrivals).Legs));
        var pending=result.Pending[a.Id];
        Assert.Equal(new SuefMilitaryPendingGroundTravel(Tile(3),2_100_000UL,1_300_000UL),pending);
        var carried=a.WithVerifiedPosition(Tile(2),a.StrategicCellId).WithVerifiedPendingGroundTravel(pending);
        var next=Leg(carried,2,3,pending.RemainingMicro);
        var second=SuefTemporalGroundMovement.Resolve(new[]{carried},new[]{next},3,Enemies,carryGround:true);
        Assert.Empty(second.Arrivals);
        Assert.Equal(pending with {RemainingMicro=300_000UL},second.Pending[a.Id]);
        carried=carried.WithVerifiedPendingGroundTravel(second.Pending[a.Id]);
        var third=SuefTemporalGroundMovement.Resolve(new[]{carried},new[]{Leg(carried,2,3,300_000UL)},3,Enemies,carryGround:true);
        Assert.Equal(300_000UL,Assert.Single(third.Arrivals).AtMicro);
        Assert.Empty(third.Pending);
        Assert.Null(carried.WithVerifiedPosition(Tile(3),a.StrategicCellId).PendingGroundTravel);
        Assert.Null(carried.WithVerifiedIntegrity(0UL,System.Numerics.BigInteger.Zero).PendingGroundTravel);
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.Resolve(new[]{a},new[]{first,longLeg},3,Enemies));
    }

    [Fact]
    public void CoastalCarrySharesClockWithGroundAndDoesNotCreateAmphibiousVictory()
    {
        var passenger=Unit(1,A,1);
        var worker=Unit(2,A,4);
        var shore=passenger.WithVerifiedPosition(Tile(2),passenger.StrategicCellId,new SuefMilitaryEmbarkation(Tile(1),1000UL));
        var launch=Leg(passenger,1,2,1_300_000UL) with {CoastalArrival=shore};
        var move=Leg(worker,4,5,200_000UL);
        var first=SuefTemporalGroundMovement.Resolve(new[]{passenger,worker},new[]{launch,move},3,Enemies,
            fixedDomains:true,carryGround:true);
        Assert.Equal(move,Assert.Single(Assert.Single(first.Arrivals).Legs));
        var pending=first.Pending[passenger.Id];
        Assert.Equal(new SuefMilitaryPendingGroundTravel(Tile(2),1_300_000UL,300_000UL),pending);
        var carried=passenger.WithVerifiedPendingGroundTravel(pending);
        var second=SuefTemporalGroundMovement.Resolve(new[]{carried,worker},
            new[]{launch with {DurationMicro=pending.RemainingMicro}},3,Enemies,fixedDomains:true,carryGround:true);
        Assert.Equal(300_000UL,Assert.Single(second.Arrivals).AtMicro);
        Assert.Empty(second.Pending);
        var land=Leg(shore,2,3,1_200_000UL) with {CoastalArrival=shore.WithVerifiedPosition(Tile(3),shore.StrategicCellId)};
        var landing=SuefTemporalGroundMovement.Resolve(new[]{shore},new[]{land},3,Enemies,fixedDomains:true,carryGround:true);
        var atSea=shore.WithVerifiedPendingGroundTravel(landing.Pending[shore.Id]);
        Assert.True(atSea.IsEmbarked);
        Assert.Equal(Tile(2),atSea.TacticalTile!.Value);
        var blocker=Unit(3,B,3);
        var opposed=SuefTemporalGroundMovement.Resolve(new[]{atSea,blocker},
            new[]{land with {DurationMicro=200_000UL}},3,Enemies,fixedDomains:true,carryGround:true);
        Assert.Empty(opposed.Arrivals);
        Assert.Empty(opposed.Contacts);
        Assert.Empty(opposed.ContestedArrivals);
        Assert.Empty(opposed.Pending);
    }

    [Fact]
    public void OperatingClockSharesOneBudgetAcrossLegsAndResumesExactRemainder()
    {
        var a=Unit(1,A,1);
        var first=Leg(a,1,2,200_000UL);
        var second=Leg(a,2,3,600_000UL);
        var limit=new Dictionary<MilitaryUnitId,ulong>{{a.Id,500_000UL}};
        var result=SuefTemporalGroundMovement.Resolve(new[]{a},new[]{first,second},3,Enemies,
            carryGround:true,operatingTimeLimits:limit);
        Assert.Equal(first,Assert.Single(Assert.Single(result.Arrivals).Legs));
        var pending=result.Pending[a.Id];
        Assert.Equal(new SuefMilitaryPendingGroundTravel(Tile(3),600_000UL,300_000UL),pending);
        var carried=a.WithVerifiedPosition(Tile(2),a.StrategicCellId).WithVerifiedPendingGroundTravel(pending);
        var resumed=Leg(carried,2,3,pending.RemainingMicro);
        limit[a.Id]=0;
        var stalled=SuefTemporalGroundMovement.Resolve(new[]{carried},new[]{resumed},3,Enemies,
            carryGround:true,operatingTimeLimits:limit);
        Assert.Empty(stalled.Arrivals);Assert.Equal(pending,stalled.Pending[a.Id]);
        var neverStarted=SuefTemporalGroundMovement.Resolve(new[]{a},new[]{first},3,Enemies,
            carryGround:true,operatingTimeLimits:limit);
        Assert.Empty(neverStarted.Arrivals);Assert.Empty(neverStarted.Pending);
        limit[a.Id]=300_000UL;
        var recovered=SuefTemporalGroundMovement.Resolve(new[]{carried},new[]{resumed},3,Enemies,
            carryGround:true,operatingTimeLimits:limit);
        Assert.Equal(300_000UL,Assert.Single(recovered.Arrivals).AtMicro);
        Assert.Empty(recovered.Pending);
    }

    [Fact]
    public void ExhaustedFlightLeavesContactEdgesAndCannotClaimLaterArrival()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,3);
        var outbound=Leg(a,1,2,700_000UL);
        var approach=Leg(b,3,2,500_000UL);
        var reverse=Leg(b,2,1,200_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{outbound,approach,reverse},3,Enemies,
            carryGround:true,operatingTimeLimits:new Dictionary<MilitaryUnitId,ulong>{{a.Id,200_000UL}});
        Assert.Equal(approach,Assert.Single(Assert.Single(result.Arrivals).Legs));
        Assert.Equal(new SuefMilitaryMovementContact(a.Id,b.Id),Assert.Single(result.Contacts));
        Assert.Equal(reverse.Order,Assert.Single(result.ContestedArrivals));
        Assert.Empty(result.Pending); // contact at the origin cancels the paused journey
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.Resolve(new[]{a},new[]{outbound},3,Enemies,
            carryGround:true,operatingTimeLimits:new Dictionary<MilitaryUnitId,ulong>{{a.Id,1_000_001UL}}));
    }

    private static SuefMilitaryPosition River(ulong id)=>SuefMilitaryPosition.AtRiver(
        new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),new StrategicEdgeId(id)));
    private static SuefPositionedMilitaryUnit Ship(ulong id,CivilizationId owner,SuefMilitaryPosition position)
        =>new(new MilitaryUnitRuntimeState(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=2U,Family=SuefIndustrialFamily.Naval,AcquisitionMoneyMicro=1UL,
            Embarkation=new SuefMilitaryEmbarkation(Tile(9),1000UL)},position);
    private static SuefTimedPositionLeg PositionedLeg(SuefPositionedMilitaryUnit unit,SuefMilitaryPosition from,
        SuefMilitaryPosition to,ulong duration)=>new(new(unit.Unit.Owner,unit.Unit.Id,from,to),duration);

    [Fact]
    public void RiverAndLandShareClockAndRiverArrivalReleasesOnlyItsOwnPosition()
    {
        var a=Ship(1,A,River(1));
        var b=Ship(2,A,River(2));
        var land=new SuefPositionedMilitaryUnit(Unit(3,B,2),SuefMilitaryPosition.AtTile(Tile(2)));
        var landLeg=PositionedLeg(land,land.Position,SuefMilitaryPosition.AtTile(Tile(3)),100_000UL);
        var first=PositionedLeg(a,a.Position,b.Position,200_000UL);
        var departure=PositionedLeg(b,b.Position,River(3),200_000UL);
        var onward=PositionedLeg(a,b.Position,River(4),1_500_000UL);
        var result=SuefTemporalGroundMovement.ResolvePositions(new[]{a,b,land},
            new[]{first,departure,landLeg,onward},1,Enemies,fixedDomains:true,carryNautical:true);
        Assert.Equal(new[]{100_000UL,200_000UL},result.Arrivals.Select(x=>x.AtMicro));
        Assert.Equal(new[]{landLeg,first,departure},result.Arrivals.SelectMany(x=>x.Legs));
        Assert.Empty(result.Contacts);
        Assert.Equal(new SuefPendingPositionTravel(River(4),1_500_000UL,700_000UL),result.Pending[a.Unit.Id]);
        var reverse= SuefTemporalGroundMovement.ResolvePositions(new[]{land,b,a},
            new[]{landLeg,departure,first,onward},1,Enemies,fixedDomains:true,carryNautical:true);
        Assert.Equal(result.Arrivals.SelectMany(x=>x.Legs),reverse.Arrivals.SelectMany(x=>x.Legs));
        Assert.Equal(result.Pending[a.Unit.Id],reverse.Pending[a.Unit.Id]);
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.ResolvePositions(new[]{land},
            new[]{PositionedLeg(land,land.Position,River(1),100_000UL)},1,Enemies,fixedDomains:true,carryNautical:true));
    }

    [Fact]
    public void OpposedNauticalReverseTravelCancelsCarryWithoutArrival()
    {
        var a=Ship(1,A,River(1));
        var b=Ship(2,B,SuefMilitaryPosition.AtTile(Tile(2)));
        var first=PositionedLeg(a,a.Position,b.Position,2_300_000UL);
        var result=SuefTemporalGroundMovement.ResolvePositions(new[]{a,b},new[]{first},1,Enemies,
            fixedDomains:true,carryNautical:true);
        Assert.Equal(1_300_000UL,result.Pending[a.Unit.Id].RemainingMicro);
        var resumed=first with {DurationMicro=1_300_000UL};
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.ResolvePositions(new[]{a,b},
            new[]{resumed with {DurationMicro=100_000UL}},1,Enemies,fixedDomains:true,carryNautical:true,carried:result.Pending));
        var canceled=SuefTemporalGroundMovement.ResolvePositions(new[]{a,b},Array.Empty<SuefTimedPositionLeg>(),1,Enemies,
            fixedDomains:true,carryNautical:true,carried:result.Pending);
        Assert.Empty(canceled.Pending);
        Assert.Empty(canceled.Arrivals);
        var reverse=PositionedLeg(b,b.Position,a.Position,500_000UL);
        var blocked=SuefTemporalGroundMovement.ResolvePositions(new[]{a,b},new[]{resumed,reverse},1,Enemies,
            fixedDomains:true,carryNautical:true,carried:result.Pending);
        Assert.Empty(blocked.Arrivals);
        Assert.Empty(blocked.Pending);
        Assert.Empty(blocked.ContestedArrivals);
        Assert.Equal(new SuefMilitaryMovementContact(a.Unit.Id,b.Unit.Id),Assert.Single(blocked.Contacts));
    }

    [Fact]
    public void LongFlightInterruptedByReverseContactDoesNotCarryOrClaimArrival()
    {
        var a=Unit(1,A,1);var b=Unit(2,B,2);
        var longLeg=Leg(a,1,2,2_100_000UL);
        var reverse=Leg(b,2,1,500_000UL);
        var result=SuefTemporalGroundMovement.Resolve(new[]{a,b},new[]{longLeg,reverse},3,Enemies,carryGround:true);
        Assert.Empty(result.Arrivals);Assert.Empty(result.Pending);Assert.Empty(result.ContestedArrivals);
        Assert.Equal(new SuefMilitaryMovementContact(a.Id,b.Id),Assert.Single(result.Contacts));
    }
}
