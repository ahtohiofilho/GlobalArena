using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Derived, not player-supplied timing. As with workers, a crossing is
// attributed to its departure procurement node until actual arrival.
internal sealed record SuefMilitaryRemotePosition(SuefMilitaryPosition Position,bool Air)
{
    internal SuefMilitaryRemotePosition(PhysicalTacticalTileId tile,bool air):this(SuefMilitaryPosition.AtTile(tile),air){}
    internal PhysicalTacticalTileId Tile=>Position.Tile??throw new InvalidOperationException("River supply has no tile destination.");
}
internal sealed record SuefMilitaryTimedPosition(PhysicalTacticalTileId Node,StrategicCellId Province,SuefMilitaryRemotePosition? Remote=null);
internal sealed record SuefMilitaryTimedArrival(SuefMilitaryTimedPosition Position,ulong DurationMicro);
internal sealed record SuefMilitaryPresenceSlice(SuefMilitaryTimedPosition Position,ulong StartMicro,ulong DurationMicro);

internal static class SuefMilitaryPresenceCalendar
{
    internal const ulong Whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;

    internal static IReadOnlyList<SuefMilitaryPresenceSlice> Build(SuefMilitaryTimedPosition initial,
        IReadOnlyList<SuefMilitaryTimedArrival> arrivals)
    {
        var result=new List<SuefMilitaryPresenceSlice>();
        ulong cursor=0;
        var position=initial;
        foreach(var arrival in arrivals)
        {
            if(arrival.DurationMicro==0UL || arrival.DurationMicro>Whole-cursor)
                throw new InvalidOperationException("Completed military itinerary exceeds its temporal budget.");
            result.Add(new(position,cursor,arrival.DurationMicro));
            cursor+=arrival.DurationMicro;
            position=arrival.Position;
        }
        if(cursor<Whole)result.Add(new(position,cursor,Whole-cursor));
        return result.AsReadOnly();
    }

    // Differences of cumulative floors conserve every commodity exactly,
    // even for tiny baskets and repeated visits. Group by physical node
    // and administrative province, retaining first-visit order.
    internal static IReadOnlyList<SuefMilitaryUnitDemand> Attribute(SuefMilitaryUnitDemand demand,
        IReadOnlyList<SuefMilitaryPresenceSlice> timeline)
    {
        ulong cursor=0,allocated=0;
        var rows=new List<SuefMilitaryUnitDemand>();
        foreach(var slice in timeline)
        {
            if(slice.StartMicro!=cursor || slice.DurationMicro==0UL || slice.DurationMicro>Whole-cursor)
                throw new InvalidOperationException("Military presence must partition the turn.");
            cursor+=slice.DurationMicro;
            ulong next=checked((ulong)((UInt128)demand.DemandMicro*cursor/Whole));
            if(next>allocated)rows.Add(demand with {Node=slice.Position.Node,Province=slice.Position.Province,
                DemandMicro=next-allocated,Remote=slice.Position.Remote});
            allocated=next;
        }
        if(cursor!=Whole)throw new InvalidOperationException("Military presence must cover the full turn.");
        return Array.AsReadOnly(rows.GroupBy(r=>(r.Node,r.Province,r.Remote))
            .Select(g=>g.First() with {DemandMicro=g.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro))}).ToArray());
    }
}
