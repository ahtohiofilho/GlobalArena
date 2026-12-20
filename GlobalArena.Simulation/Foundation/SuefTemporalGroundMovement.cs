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

// One clock, no combat loop. A unit holds its departure tile until arrival;
// simultaneous arrivals use the existing compatible-occupancy resolver.
// Opposing flights on an edge stop on contact, before either completes.
internal static class SuefTemporalGroundMovement
{
    private sealed record Flight(SuefTimedGroundLeg Leg,ulong End);
    internal static SuefTemporalGroundResult Resolve(IReadOnlyList<MilitaryUnitRuntimeState> opening,
        IReadOnlyList<SuefTimedGroundLeg> legs,int capacity,BaselineDiplomacyRuntimeState diplomacy,bool fixedDomains=false,bool carryGround=false)
    {
        var units=opening.Where(u=>u.IsActiveSuefUnit).ToDictionary(u=>u.Id);
        var routes=legs.GroupBy(l=>l.Order.Unit).ToDictionary(g=>g.Key,g=>new Queue<SuefTimedGroundLeg>(g));
        foreach(var (id,route) in routes)
        {
            if(!units.TryGetValue(id,out var u) || (!(WarfareRuntimeState.IsGroundFamily(u.Family) && !u.IsAtSea && !u.IsAir) &&
                    !(fixedDomains && (u.IsPermanentNaval || u.IsEmbarked || u.IsAir))))
                throw new InvalidOperationException("Require opening mover in an enabled fixed domain.");
            var at=u.TacticalTile!.Value;
            ulong elapsed=0;
            foreach(var l in route)
            {
                if(l.CoastalArrival is { } coastal &&
                    (!carryGround||route.Count!=1||!WarfareRuntimeState.IsGroundFamily(u.Family)||
                    coastal.Id!=u.Id||coastal.TacticalTile!=l.Order.Target||coastal.IsAtSea==u.IsAtSea))
                    throw new InvalidOperationException("Require one verified coastal transition.");
                if(l.Order.Owner!=u.Owner || l.Order.Origin!=at || l.Order.Target==at ||
                    l.DurationMicro==0UL || elapsed>=SuefMilitaryPresenceCalendar.Whole ||
                    (l.DurationMicro>SuefMilitaryPresenceCalendar.Whole-elapsed &&
                        (!carryGround || (u.IsAtSea&&l.CoastalArrival is null) || u.IsAir || !WarfareRuntimeState.IsGroundFamily(u.Family))))
                    throw new InvalidOperationException("Invalid timed ground route.");
                elapsed=checked(elapsed+l.DurationMicro);at=l.Order.Target;
            }
        }
        var queue=new PriorityQueue<Flight,ulong>();
        var active=new Dictionary<MilitaryUnitId,Flight>();
        int Band(MilitaryUnitId id)=>units[id].IsAir?2:units[id].IsSubmerged?1:0;
        var edges=new Dictionary<(int,PhysicalTacticalTileId,PhysicalTacticalTileId),HashSet<MilitaryUnitId>>();
        var contacts=new HashSet<SuefMilitaryMovementContact>();
        var stopped=new HashSet<MilitaryUnitId>();
        var batches=new List<SuefGroundArrivalBatch>();
        var contestedArrivals=new List<SuefMilitaryMoveOrder>();
        void Remove(MilitaryUnitId id)
        {
            if(!active.Remove(id,out var f))return;
            var edge=(Band(id),f.Leg.Order.Origin,f.Leg.Order.Target);
            var set=edges[edge];set.Remove(id);
            if(set.Count==0)edges.Remove(edge);
        }
        void Stop(MilitaryUnitId id){stopped.Add(id);Remove(id);}
        void Contact(MilitaryUnitId a,MilitaryUnitId b)
        {
            // Opposed coastal operations are not amphibious combat orders.
            if(active.TryGetValue(a,out var fa)&&fa.Leg.CoastalArrival is not null||
                active.TryGetValue(b,out var fb)&&fb.Leg.CoastalArrival is not null)return;
            if(diplomacy.GetRelation(units[a].Owner,units[b].Owner)!=BaselineDiplomacyRelationKind.Enemy)return;
            contacts.Add(a.Value<b.Value?new(a,b):new(b,a));
        }
        void Start(IEnumerable<MilitaryUnitId> ids,ulong now)
        {
            var started=new List<Flight>();
            foreach(var id in ids.OrderBy(i=>i.Value))
            {
                if(now==SuefMilitaryPresenceCalendar.Whole || stopped.Contains(id) || !routes.TryGetValue(id,out var route) || route.Count==0)continue;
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
                foreach(var other in reverse.Where(id=>units[id].Owner!=o.Owner))
                {
                    conflicts.Add(o.Unit);conflicts.Add(other);Contact(o.Unit,other);
                }
            }
            foreach(var id in conflicts)Stop(id);
        }
        Start(routes.Keys,0UL);
        while(queue.TryPeek(out _,out var now) && now<=SuefMilitaryPresenceCalendar.Whole)
        {
            var due=new List<Flight>();
            while(queue.TryPeek(out _,out var time) && time==now)
            {
                var f=queue.Dequeue();
                if(active.TryGetValue(f.Leg.Order.Unit,out var current) && ReferenceEquals(current,f))due.Add(f);
            }
            if(due.Count==0)continue;
            foreach(var f in due)Remove(f.Leg.Order.Unit);
            var orders=due.Select(f=>f.Leg.Order).OrderBy(o=>o.Unit.Value).ToArray();
            var resolved=SuefSimultaneousGroundMovement.Resolve(units.Values.ToArray(),orders,capacity,diplomacy);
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
                // The detached model needs only occupancy. Runtime verifies
                // the real administrative province on every accepted leg.
                units[u.Id]=l.CoastalArrival??u.WithVerifiedPosition(l.Order.Target,u.StrategicCellId,u.Embarkation);
            }
            if(arrived.Length!=0)batches.Add(new(now,Array.AsReadOnly(arrived)));
            Start(arrived.Select(l=>l.Order.Unit),now);
        }
        var pending=active.ToDictionary(p=>p.Key,p=>
        {
            var flight=p.Value;
            var original=opening.Single(u=>u.Id==p.Key).PendingGroundTravel;
            ulong duration=original is not null && original.Target==flight.Leg.Order.Target &&
                original.RemainingMicro==flight.Leg.DurationMicro && flight.End==flight.Leg.DurationMicro
                ?original.OriginalDurationMicro:flight.Leg.DurationMicro;
            return new SuefMilitaryPendingGroundTravel(flight.Leg.Order.Target,duration,flight.End-SuefMilitaryPresenceCalendar.Whole);
        });
        return new(batches.AsReadOnly(),Array.AsReadOnly(contacts.OrderBy(c=>c.First.Value)
            .ThenBy(c=>c.Second.Value).ToArray()))
            {Pending=pending,ContestedArrivals=Array.AsReadOnly(contestedArrivals.OrderBy(o=>o.Unit.Value).ToArray())};
    }
}
