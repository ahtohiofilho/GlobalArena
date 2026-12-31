using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTimedGroundLeg(SuefMilitaryMoveOrder Order,ulong DurationMicro,
    MilitaryUnitRuntimeState? CoastalArrival=null);
internal sealed record SuefGroundArrivalBatch(ulong AtMicro,IReadOnlyList<SuefTimedGroundLeg> Legs);
internal sealed record SuefTemporalGroundResult(IReadOnlyList<SuefGroundArrivalBatch> Arrivals,
    IReadOnlyList<SuefMilitaryMovementContact> Contacts)
{
    internal IReadOnlyDictionary<MilitaryUnitId,SuefMilitaryPendingGroundTravel> Pending {get;init;}
        =new Dictionary<MilitaryUnitId,SuefMilitaryPendingGroundTravel>();
    internal IReadOnlyList<SuefMilitaryMoveOrder> ContestedArrivals {get;init;}=Array.Empty<SuefMilitaryMoveOrder>();
}

// Position-aware evidence; no persistent state or order admission here.
internal sealed record SuefTimedPositionLeg(SuefPositionedMilitaryMove Order,ulong DurationMicro,
    MilitaryUnitRuntimeState? CoastalArrival=null);
internal sealed record SuefPositionArrivalBatch(ulong AtMicro,IReadOnlyList<SuefTimedPositionLeg> Legs);
internal sealed record SuefTemporalPositionResult(IReadOnlyList<SuefPositionArrivalBatch> Arrivals,
    IReadOnlyList<SuefMilitaryMovementContact> Contacts,
    IReadOnlyDictionary<MilitaryUnitId,SuefPendingPositionTravel> Pending,
    IReadOnlyList<SuefPositionedMilitaryMove> ContestedArrivals);

// One clock, no combat loop. A unit holds its departure position until
// arrival. Qualified positions share the existing compatible occupancy
// resolver; opposed reverse flights stop before either completes.
internal static class SuefTemporalGroundMovement
{
    private sealed record Flight(SuefTimedPositionLeg Leg,ulong End);
    internal static SuefTemporalGroundResult Resolve(IReadOnlyList<MilitaryUnitRuntimeState> opening,
        IReadOnlyList<SuefTimedGroundLeg> legs,int capacity,BaselineDiplomacyRuntimeState diplomacy,bool fixedDomains=false,bool carryGround=false,IReadOnlyDictionary<MilitaryUnitId,ulong>? operatingTimeLimits=null)
    {
        var positioned=opening.Where(u=>u.IsActiveSuefUnit).Select(u=>
            new SuefPositionedMilitaryUnit(u,u.Position!.Value)).ToArray();
        var carried=positioned.Where(u=>u.Unit.PendingPositionTravel is not null)
            .ToDictionary(u=>u.Unit.Id,u=>u.Unit.PendingPositionTravel!);
        SuefMilitaryMoveOrder TileOrder(SuefPositionedMilitaryMove o)=>new(o.Owner,o.Unit,o.Origin.Tile!.Value,o.Target.Tile!.Value);
        var result=ResolvePositions(positioned,legs.Select(l=>new SuefTimedPositionLeg(
            new(l.Order.Owner,l.Order.Unit,SuefMilitaryPosition.AtTile(l.Order.Origin),SuefMilitaryPosition.AtTile(l.Order.Target)),
            l.DurationMicro,l.CoastalArrival)).ToArray(),capacity,diplomacy,fixedDomains,carryGround,carried:carried,operatingTimeLimits:operatingTimeLimits);
        return new(result.Arrivals.Select(b=>new SuefGroundArrivalBatch(b.AtMicro,Array.AsReadOnly(b.Legs.Select(l=>
            new SuefTimedGroundLeg(TileOrder(l.Order),l.DurationMicro,l.CoastalArrival)).ToArray()))).ToArray(),result.Contacts)
        {
            Pending=result.Pending.ToDictionary(p=>p.Key,p=>new SuefMilitaryPendingGroundTravel(
                p.Value.Target.Tile!.Value,p.Value.OriginalDurationMicro,p.Value.RemainingMicro)),
            ContestedArrivals=Array.AsReadOnly(result.ContestedArrivals.Select(TileOrder).ToArray())
        };
    }

    internal static SuefTemporalPositionResult ResolvePositions(IReadOnlyList<SuefPositionedMilitaryUnit> opening,
        IReadOnlyList<SuefTimedPositionLeg> legs,int capacity,BaselineDiplomacyRuntimeState diplomacy,
        bool fixedDomains=false,bool carryGround=false,bool carryNautical=false,
        IReadOnlyDictionary<MilitaryUnitId,SuefPendingPositionTravel>? carried=null,
        IReadOnlyDictionary<MilitaryUnitId,ulong>? operatingTimeLimits=null)
    {
        var units=opening.Where(u=>u.Unit.IsActiveSuefUnit).ToDictionary(u=>u.Unit.Id);
        if(units.Values.Any(u=>!u.Position.IsValid||u.Position.River.HasValue&&!u.Unit.IsAtSea))
            throw new InvalidOperationException("Invalid opening military position.");
        var routes=legs.GroupBy(l=>l.Order.Unit).ToDictionary(g=>g.Key,g=>new Queue<SuefTimedPositionLeg>(g));
        // First operating-clock scope: self-propelled terrestrial routes
        // with physical carry. Never budget a transported passenger.
        if(operatingTimeLimits is not null)
            foreach(var (id,limit) in operatingTimeLimits)
                if(limit>SuefMilitaryPresenceCalendar.Whole||!carryGround||!units.TryGetValue(id,out var mover)||
                    mover.Unit.IsAtSea||mover.Unit.IsAir||!WarfareRuntimeState.IsGroundFamily(mover.Unit.Family)||
                    !routes.TryGetValue(id,out var bounded)||bounded.Any(l=>l.CoastalArrival is not null||
                        !l.Order.Origin.Tile.HasValue||!l.Order.Target.Tile.HasValue))
                    throw new InvalidOperationException("Operating clock requires a carried terrestrial route.");
        ulong Deadline(MilitaryUnitId id)=>operatingTimeLimits is not null&&operatingTimeLimits.TryGetValue(id,out var limit)
            ?limit:SuefMilitaryPresenceCalendar.Whole;
        var cutoffs=new PriorityQueue<MilitaryUnitId,ulong>();
        if(operatingTimeLimits is not null)
            foreach(var (id,limit) in operatingTimeLimits.Where(p=>p.Value>0UL&&p.Value<SuefMilitaryPresenceCalendar.Whole))
                cutoffs.Enqueue(id,limit);
        var paused=new Dictionary<MilitaryUnitId,SuefPendingPositionTravel>();
        if(carried is not null)
            foreach(var (id,p) in carried)
                if(!units.TryGetValue(id,out var at)||!p.Target.IsValid||p.Target==at.Position||
                    p.Target.Parameters!=at.Position.Parameters||p.RemainingMicro==0UL||p.RemainingMicro>=p.OriginalDurationMicro)
                    throw new InvalidOperationException("Invalid carried position journey.");
        foreach(var (id,route) in routes)
        {
            if(!units.TryGetValue(id,out var positioned))
                throw new InvalidOperationException("Require opening mover.");
            var u=positioned.Unit;
            if(!(WarfareRuntimeState.IsGroundFamily(u.Family) && !u.IsAtSea && !u.IsAir) &&
                    !(fixedDomains && (u.IsPermanentNaval || u.IsEmbarked || u.IsAir)))
                throw new InvalidOperationException("Require opening mover in an enabled fixed domain.");
            var at=positioned.Position;
            // Resuming a nautical carry consumes its frozen remainder,
            // not a new quote. Omitting the route still permits the
            // admission layer to cancel an ineligible continuation.
            if(carried?.GetValueOrDefault(id) is { } prior &&
                (at.River.HasValue||prior.Target.River.HasValue)&&
                (route.Peek().Order.Target!=prior.Target||route.Peek().DurationMicro!=prior.RemainingMicro))
                throw new InvalidOperationException("Nautical continuation must preserve the carried target and remaining time.");
            ulong elapsed=0;
            foreach(var l in route)
            {
                bool river=l.Order.Origin.River.HasValue||l.Order.Target.River.HasValue;
                if(river&&(!fixedDomains||(l.CoastalArrival is null&&!u.IsAtSea)))
                    throw new InvalidOperationException("River legs require verified maritime continuity or bank transfer.");
                if(l.CoastalArrival is { } coastal &&
                    (!(river?carryNautical:carryGround)||route.Count!=1||!WarfareRuntimeState.IsGroundFamily(u.Family)||
                    !MilitaryUnitRuntimeState.MatchesVerifiedRelocation(u,coastal)||
                    coastal.Position!=l.Order.Target||coastal.IsAtSea==u.IsAtSea||
                    (river&&(l.Order.Origin.River.HasValue==l.Order.Target.River.HasValue||
                        u.IsAtSea!=l.Order.Origin.River.HasValue||
                        coastal.IsAtSea!=l.Order.Target.River.HasValue))))
                    throw new InvalidOperationException("Require one verified bank transition.");
                bool canCarry=river?carryNautical:
                    carryGround && (!u.IsAtSea||l.CoastalArrival is not null) && !u.IsAir && WarfareRuntimeState.IsGroundFamily(u.Family);
                if(l.Order.Owner!=u.Owner || l.Order.Origin!=at || l.Order.Target==at ||
                    !l.Order.Target.IsValid||l.Order.Target.Parameters!=at.Parameters||
                    l.DurationMicro==0UL || elapsed>=SuefMilitaryPresenceCalendar.Whole ||
                    (l.DurationMicro>SuefMilitaryPresenceCalendar.Whole-elapsed && !canCarry))
                    throw new InvalidOperationException("Invalid timed position route.");
                elapsed=checked(elapsed+l.DurationMicro);at=l.Order.Target;
            }
        }
        var queue=new PriorityQueue<Flight,ulong>();
        var active=new Dictionary<MilitaryUnitId,Flight>();
        int Band(MilitaryUnitId id)=>units[id].Unit.IsAir?2:units[id].Unit.IsSubmerged?1:0;
        var edges=new Dictionary<(int,SuefMilitaryPosition,SuefMilitaryPosition),HashSet<MilitaryUnitId>>();
        var contacts=new HashSet<SuefMilitaryMovementContact>();
        var stopped=new HashSet<MilitaryUnitId>();
        var batches=new List<SuefPositionArrivalBatch>();
        var contestedArrivals=new List<SuefPositionedMilitaryMove>();
        void Remove(MilitaryUnitId id)
        {
            if(!active.Remove(id,out var f))return;
            var edge=(Band(id),f.Leg.Order.Origin,f.Leg.Order.Target);
            var set=edges[edge];set.Remove(id);
            if(set.Count==0)edges.Remove(edge);
        }
        void Stop(MilitaryUnitId id){stopped.Add(id);Remove(id);paused.Remove(id);}
        SuefPendingPositionTravel Remaining(MilitaryUnitId id,Flight flight,ulong boundary)
        {
            var original=carried?.GetValueOrDefault(id);
            ulong duration=original is not null&&original.Target==flight.Leg.Order.Target&&
                original.RemainingMicro==flight.Leg.DurationMicro&&flight.End==flight.Leg.DurationMicro
                ?original.OriginalDurationMicro:flight.Leg.DurationMicro;
            return new(flight.Leg.Order.Target,duration,flight.End-boundary);
        }
        void Contact(MilitaryUnitId a,MilitaryUnitId b)
        {
            // Opposed coastal operations are not amphibious combat orders.
            if(active.TryGetValue(a,out var fa)&&fa.Leg.CoastalArrival is not null||
                active.TryGetValue(b,out var fb)&&fb.Leg.CoastalArrival is not null)return;
            if(diplomacy.GetRelation(units[a].Unit.Owner,units[b].Unit.Owner)!=BaselineDiplomacyRelationKind.Enemy)return;
            contacts.Add(a.Value<b.Value?new(a,b):new(b,a));
        }
        void Start(IEnumerable<MilitaryUnitId> ids,ulong now)
        {
            var started=new List<Flight>();
            foreach(var id in ids.OrderBy(i=>i.Value))
            {
                if(stopped.Contains(id)||!routes.TryGetValue(id,out var route)||route.Count==0)continue;
                if(now>=Deadline(id))
                {
                    // At zero supply an already-carried journey retains its
                    // exact remainder; an unstarted leg creates no progress.
                    if(now==0UL&&carried?.GetValueOrDefault(id) is { } prior)
                        paused[id]=prior;
                    continue;
                }
                var leg=route.Dequeue();
                var f=new Flight(leg,checked(now+leg.DurationMicro));
                active.Add(id,f);queue.Enqueue(f,f.End);started.Add(f);
                var edge=(Band(id),leg.Order.Origin,leg.Order.Target);
                if(!edges.TryGetValue(edge,out var set))edges.Add(edge,set=new());
                set.Add(id);
            }
            var conflicts=new HashSet<MilitaryUnitId>();
            foreach(var f in started)
            {
                var o=f.Leg.Order;
                if(!edges.TryGetValue((Band(o.Unit),o.Target,o.Origin),out var reverse))continue;
                foreach(var other in reverse.Where(id=>units[id].Unit.Owner!=o.Owner))
                {
                    conflicts.Add(o.Unit);conflicts.Add(other);Contact(o.Unit,other);
                }
            }
            foreach(var id in conflicts)Stop(id);
        }
        Start(routes.Keys,0UL);
        while(true)
        {
            bool arrival=queue.TryPeek(out _,out var now)&&now<=SuefMilitaryPresenceCalendar.Whole;
            if(cutoffs.TryPeek(out _,out var cutoff)&&(!arrival||cutoff<now))
            {
                // Equal-tick arrivals complete before the cutoff. Remove
                // an exhausted flight from contact edges immediately.
                while(cutoffs.TryPeek(out var id,out var at)&&at==cutoff)
                {
                    cutoffs.Dequeue();
                    if(active.TryGetValue(id,out var flight))
                    {
                        paused[id]=Remaining(id,flight,cutoff);
                        Remove(id);
                    }
                }
                continue;
            }
            if(!arrival)break;
            var due=new List<Flight>();
            while(queue.TryPeek(out _,out var time) && time==now)
            {
                var f=queue.Dequeue();
                if(active.TryGetValue(f.Leg.Order.Unit,out var current) && ReferenceEquals(current,f))due.Add(f);
            }
            if(due.Count==0)continue;
            foreach(var f in due)Remove(f.Leg.Order.Unit);
            var orders=due.Select(f=>f.Leg.Order).OrderBy(o=>o.Unit.Value).ToArray();
            var resolved=SuefSimultaneousGroundMovement.ResolvePositions(units.Values.ToArray(),orders,capacity,diplomacy);
            var accepted=resolved.Accepted.ToHashSet();
            var coastalDue=due.Where(f=>f.Leg.CoastalArrival is not null).Select(f=>f.Leg.Order.Unit).ToHashSet();
            var admittedContacts=resolved.Contacts.Where(c=>!coastalDue.Contains(c.First)&&!coastalDue.Contains(c.Second)).ToArray();
            var engaged=admittedContacts.SelectMany(c=>new[]{c.First,c.Second}).ToHashSet();
            contestedArrivals.AddRange(orders.Where(o=>!accepted.Contains(o.Unit) && engaged.Contains(o.Unit)));
            foreach(var o in orders.Where(o=>!accepted.Contains(o.Unit)))Stop(o.Unit);
            foreach(var c in admittedContacts)
            {
                contacts.Add(c);Stop(c.First);Stop(c.Second);
            }
            var arrived=due.Where(f=>accepted.Contains(f.Leg.Order.Unit)).Select(f=>f.Leg)
                .OrderBy(l=>l.Order.Unit.Value).ToArray();
            foreach(var l in arrived)
            {
                var u=units[l.Order.Unit];
                // Keep real runtime metadata, update only detached occupancy.
                // The existing coastal preview supplies changed domain metadata.
                units[l.Order.Unit]=new(l.CoastalArrival??u.Unit,l.Order.Target);
            }
            if(arrived.Length!=0)batches.Add(new(now,Array.AsReadOnly(arrived)));
            Start(arrived.Select(l=>l.Order.Unit),now);
        }
        var pending=active.ToDictionary(p=>p.Key,p=>Remaining(p.Key,p.Value,SuefMilitaryPresenceCalendar.Whole));
        foreach(var (id,travel) in paused)pending.Add(id,travel);
        return new(batches.AsReadOnly(),Array.AsReadOnly(contacts.OrderBy(c=>c.First.Value)
            .ThenBy(c=>c.Second.Value).ToArray()),pending,Array.AsReadOnly(contestedArrivals.OrderBy(o=>o.Unit.Value).ToArray()));
    }
}
