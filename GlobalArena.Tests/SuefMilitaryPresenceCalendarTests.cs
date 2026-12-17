using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryPresenceCalendarTests
{
    private static SuefMilitaryTimedPosition At(ulong id,ulong province=1UL)
        =>new(new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(id)),new StrategicCellId(province));
    private static SuefMilitaryUnitDemand Need(ulong quantity)
        =>new(new MilitaryUnitId(1UL),new CivilizationId(1UL),At(1).Node,At(1).Province,new CommodityId(3U),quantity);

    [Fact]
    public void UnequalCrossingsAndRemainingTimeConserveTurnAndBasket()
    {
        var timeline=SuefMilitaryPresenceCalendar.Build(At(1),new[]{
            new SuefMilitaryTimedArrival(At(2),250_000UL),
            new SuefMilitaryTimedArrival(At(3),400_000UL),
            new SuefMilitaryTimedArrival(At(4),200_000UL)});
        Assert.Equal(new[]{0UL,250_000UL,650_000UL,850_000UL},timeline.Select(s=>s.StartMicro));
        Assert.Equal(new[]{250_000UL,400_000UL,200_000UL,150_000UL},timeline.Select(s=>s.DurationMicro));
        var claims=SuefMilitaryPresenceCalendar.Attribute(Need(100UL),timeline);
        Assert.Equal(new[]{25UL,40UL,20UL,15UL},claims.Select(d=>d.DemandMicro));
        Assert.Equal(7UL,SuefMilitaryPresenceCalendar.Attribute(Need(7UL),timeline)
            .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryPresenceCalendar.Build(At(1),new[]{
            new SuefMilitaryTimedArrival(At(2),900_000UL),new SuefMilitaryTimedArrival(At(3),100_001UL)}));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryPresenceCalendar.Build(At(1),new[]{
            new SuefMilitaryTimedArrival(At(2),0UL)}));
    }

    [Fact]
    public void LocalAndRemotePresenceAtSameAnchorPreserveDistinctClaims()
    {
        var port=At(1);
        var sea=port with {Remote=new SuefMilitaryRemotePosition(At(2).Node,false)};
        var farther=port with {Remote=new SuefMilitaryRemotePosition(At(3).Node,false)};
        var timeline=SuefMilitaryPresenceCalendar.Build(port,new[]{
            new SuefMilitaryTimedArrival(sea,250_000UL),
            new SuefMilitaryTimedArrival(farther,250_000UL),
            new SuefMilitaryTimedArrival(port,250_000UL)});
        var rows=SuefMilitaryPresenceCalendar.Attribute(Need(100UL),timeline);
        Assert.Equal(3,rows.Count);
        Assert.Equal(50UL,Assert.Single(rows,r=>r.Remote is null).DemandMicro);
        Assert.Equal(25UL,Assert.Single(rows,r=>r.Remote==sea.Remote).DemandMicro);
        Assert.Equal(25UL,Assert.Single(rows,r=>r.Remote==farther.Remote).DemandMicro);
        Assert.Equal(100UL,Assert.Single(SuefRealizedMaintenance.PhysicalMilitaryClaims(rows)).DemandMicro);
        var unreachable=rows.Where(r=>r.Remote==farther.Remote).ToArray();
        var admitted=SuefMilitarySupplyPolicy.AdmittedClaims(rows,unreachable);
        Assert.Equal(75UL,Assert.Single(SuefRealizedMaintenance.PhysicalMilitaryClaims(admitted)).DemandMicro);
    }

    [Fact]
    public void RevisitsAndSharedProvincialBoundariesDoNotDuplicatePhysicalMaintenance()
    {
        var timeline=SuefMilitaryPresenceCalendar.Build(At(1),new[]{
            new SuefMilitaryTimedArrival(At(2),250_000UL),
            new SuefMilitaryTimedArrival(At(1,2),250_000UL)});
        var claims=SuefMilitaryPresenceCalendar.Attribute(Need(100UL),timeline);
        Assert.Equal(3,claims.Count);
        var physical=SuefRealizedMaintenance.PhysicalMilitaryClaims(claims).ToArray();
        Assert.Equal(2,physical.Length);
        Assert.Equal(75UL,physical.Single(d=>d.Node==At(1).Node).DemandMicro);
        Assert.Equal(25UL,physical.Single(d=>d.Node==At(2).Node).DemandMicro);
        var sameProvince=SuefMilitaryPresenceCalendar.Build(At(1),new[]{
            new SuefMilitaryTimedArrival(At(2),250_000UL),
            new SuefMilitaryTimedArrival(At(1),250_000UL)});
        var combined=SuefMilitaryPresenceCalendar.Attribute(Need(100UL),sameProvince);
        Assert.Equal(new[]{75UL,25UL},combined.Select(d=>d.DemandMicro));
    }
}
