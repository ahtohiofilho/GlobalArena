using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Derived evidence only. A contact is not yet a damage order.
internal sealed record SuefMilitaryMovementContact(MilitaryUnitId First,MilitaryUnitId Second);
internal sealed record SuefSimultaneousGroundResult(IReadOnlyList<MilitaryUnitId> Accepted,
    IReadOnlyList<SuefMilitaryMovementContact> Contacts);

internal static class SuefSimultaneousGroundMovement
{
    // Legal crossings and duration are verified by the caller. Resolve
    // capacity from a common opening and monotonically cancel incompatible
    // arrivals. Each cancellation restores one origin occupant and queues
    // that tile for reconsideration; no search over alternative move sets.
    internal static SuefSimultaneousGroundResult Resolve(IReadOnlyList<MilitaryUnitRuntimeState> opening,
        IReadOnlyList<SuefMilitaryMoveOrder> orders,int capacity,BaselineDiplomacyRuntimeState diplomacy)
    {
        // Existing authoritative tile orders enter the same position
        // resolver. No change to the accepted command or replay schema.
        var positioned=opening.Where(u=>u.IsActiveSuefUnit)
            .Select(u=>new SuefPositionedMilitaryUnit(u,SuefMilitaryPosition.AtTile(u.TacticalTile!.Value))).ToArray();
        var intents=orders.Select(o=>new SuefPositionedMilitaryMove(o.Owner,o.Unit,
            SuefMilitaryPosition.AtTile(o.Origin),SuefMilitaryPosition.AtTile(o.Target))).ToArray();
        return ResolvePositions(positioned,intents,capacity,diplomacy);
    }

    // Position-based occupancy core. No adjacency or domain-changing
    // authorization: as before, callers must verify those independently.
    internal static SuefSimultaneousGroundResult ResolvePositions(IReadOnlyList<SuefPositionedMilitaryUnit> opening,
        IReadOnlyList<SuefPositionedMilitaryMove> orders,int capacity,BaselineDiplomacyRuntimeState diplomacy)
    {
        var active=opening.Where(u=>u.Unit.IsActiveSuefUnit).ToArray();
        if(active.Any(u=>!u.Position.IsValid||u.Position.River.HasValue&&!u.Unit.IsAtSea)||
            orders.Any(o=>!o.Origin.IsValid||!o.Target.IsValid))
            throw new InvalidOperationException("Require valid positions and maritime occupants on rivers.");
        if(active.Length!=0)
        {
            var fine=active[0].Position.Parameters;
            if(active.Any(u=>u.Position.Parameters!=fine)||
                orders.Any(o=>o.Origin.Parameters!=fine||o.Target.Parameters!=fine))
                throw new InvalidOperationException("Require qualified positions in one topology.");
        }
        var byId=active.ToDictionary(u=>u.Unit.Id);
        // Independent bands share one position resolver, without
        // conflating a river edge with either bank's occupancy.
        if(active.Any(u=>u.Unit.IsSubmerged||u.Unit.IsAir))
        {
            int Band(MilitaryUnitRuntimeState u)=>u.IsAir?2:u.IsSubmerged?1:0;
            int OrderBand(SuefPositionedMilitaryMove o)=>byId.TryGetValue(o.Unit,out var u)?Band(u.Unit):0;
            var results=Enumerable.Range(0,3).Select(b=>ResolveBand(
                active.Where(u=>Band(u.Unit)==b).ToArray(),orders.Where(o=>OrderBand(o)==b).ToArray(),
                b==0 || capacity==WarfareRuntimeState.UnboundedFriendlyCapacity?capacity:1,diplomacy)).ToArray();
            return new(Array.AsReadOnly(results.SelectMany(r=>r.Accepted).OrderBy(id=>id.Value).ToArray()),
                Array.AsReadOnly(results.SelectMany(r=>r.Contacts).OrderBy(c=>c.First.Value).ThenBy(c=>c.Second.Value).ToArray()));
        }
        return ResolveBand(active,orders,capacity,diplomacy);
    }

    private static SuefSimultaneousGroundResult ResolveBand(IReadOnlyList<SuefPositionedMilitaryUnit> opening,
        IReadOnlyList<SuefPositionedMilitaryMove> orders,int capacity,BaselineDiplomacyRuntimeState diplomacy)
    {
        var units=opening.ToDictionary(u=>u.Unit.Id);
        var requested=orders.ToDictionary(o=>o.Unit);
        foreach(var o in orders)
            if(!units.TryGetValue(o.Unit,out var u) || u.Unit.Owner!=o.Owner || u.Position!=o.Origin ||
                o.Origin==o.Target || !(WarfareRuntimeState.IsGroundFamily(u.Unit.Family) || u.Unit.IsPermanentNaval || u.Unit.IsAir))
                throw new InvalidOperationException("Require verified opening movement intent.");
        var incoming=orders.ToLookup(o=>o.Target);
        var edges=orders.ToLookup(o=>(o.Origin,o.Target));
        var accepted=requested.Keys.ToHashSet();
        var stationary=units.Values.Where(u=>!requested.ContainsKey(u.Unit.Id))
            .GroupBy(u=>u.Position).ToDictionary(g=>g.Key,g=>g.Select(u=>u.Unit).ToList());
        var pending=new Queue<SuefMilitaryPosition>();
        var queued=new HashSet<SuefMilitaryPosition>();
        void Enqueue(SuefMilitaryPosition t){if(queued.Add(t))pending.Enqueue(t);}
        void Cancel(SuefPositionedMilitaryMove o)
        {
            if(!accepted.Remove(o.Unit))return;
            if(!stationary.TryGetValue(o.Origin,out var at))stationary.Add(o.Origin,at=new());
            at.Add(units[o.Unit].Unit);Enqueue(o.Origin);
        }
        // Opposite directions on the same crossing cannot exchange enemy
        // (or otherwise different-owner) units through one another.
        foreach(var o in orders)
            if(edges[(o.Target,o.Origin)].Any(other=>other.Owner!=o.Owner))Cancel(o);
        foreach(var tile in incoming.Select(g=>g.Key))Enqueue(tile);
        while(pending.TryDequeue(out var tile))
        {
            queued.Remove(tile);
            var arrivals=incoming[tile].Where(o=>accepted.Contains(o.Unit)).ToArray();
            if(arrivals.Length==0)continue;
            var staying=stationary.TryGetValue(tile,out var at)?at:Enumerable.Empty<MilitaryUnitRuntimeState>();
            if(!WarfareRuntimeState.ValidTacticalSlot(staying.Concat(arrivals.Select(o=>units[o.Unit].Unit)),capacity))
                foreach(var o in arrivals)Cancel(o);
        }

        // Contacts are reconstructed from blocked intents and final staying
        // occupants, opposing convergences and reverse crossings. Only
        // opening canonical enemies qualify; neutral blocks do not attack.
        var contacts=new HashSet<SuefMilitaryMovementContact>();
        void Contact(MilitaryUnitRuntimeState a,MilitaryUnitRuntimeState b)
        {
            if(a.Id==b.Id || diplomacy.GetRelation(a.Owner,b.Owner)!=BaselineDiplomacyRelationKind.Enemy)return;
            contacts.Add(a.Id.Value<b.Id.Value?new(a.Id,b.Id):new(b.Id,a.Id));
        }
        foreach(var o in orders.Where(o=>!accepted.Contains(o.Unit)))
        {
            var u=units[o.Unit].Unit;
            if(stationary.TryGetValue(o.Target,out var at))
                foreach(var v in at)Contact(u,v);
            foreach(var other in incoming[o.Target].Where(other=>!accepted.Contains(other.Unit)))
                Contact(u,units[other.Unit].Unit);
            foreach(var other in edges[(o.Target,o.Origin)])
                Contact(u,units[other.Unit].Unit);
        }
        return new(Array.AsReadOnly(accepted.OrderBy(id=>id.Value).ToArray()),
            Array.AsReadOnly(contacts.OrderBy(c=>c.First.Value).ThenBy(c=>c.Second.Value).ToArray()));
    }
}
