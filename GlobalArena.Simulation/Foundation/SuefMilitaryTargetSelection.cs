using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Input contains only already eligible outgoing targets, derived from the
// common post-maintenance snapshot. This is not a tactical planner.
internal static class SuefMilitaryTargetSelection
{
    internal static IReadOnlyDictionary<MilitaryUnitId,MilitaryUnitId> Select(
        IReadOnlyDictionary<MilitaryUnitId,MilitaryUnitRuntimeState> active,
        IReadOnlyDictionary<MilitaryUnitId,HashSet<MilitaryUnitId>> eligible,
        IEnumerable<SuefMilitaryEngagementOrder> explicitOrders,
        IEnumerable<SuefMilitaryEngagementOrder> retaliations)
    {
        var selected=new Dictionary<MilitaryUnitId,MilitaryUnitId>();
        var assigned=new Dictionary<(CivilizationId Owner,MilitaryUnitId Target),int>();
        void Assign(MilitaryUnitId source,MilitaryUnitId target)
        {
            selected.Add(source,target);
            var key=(active[source].Owner,target);
            assigned[key]=checked(assigned.GetValueOrDefault(key)+1);
        }
        // Preserve every viable explicit choice, even deliberate focus fire.
        foreach(var order in explicitOrders.OrderBy(o=>o.Attacker.Value).ThenBy(o=>o.Defender.Value))
            if(!selected.ContainsKey(order.Attacker) &&
                eligible.TryGetValue(order.Attacker,out var targets) && targets.Contains(order.Defender))
                Assign(order.Attacker,order.Defender);

        var returns=retaliations.ToLookup(o=>o.Attacker,o=>o.Defender);
        void Choose(MilitaryUnitId source,IEnumerable<MilitaryUnitId> candidates)
        {
            var owner=active[source].Owner;
            MilitaryUnitId? best=null;int load=int.MaxValue;
            foreach(var target in candidates)
            {
                int count=assigned.GetValueOrDefault((owner,target));
                if(!best.HasValue || count<load || (count==load && target.Value<best.Value.Value))
                {best=target;load=count;}
            }
            if(best.HasValue)Assign(source,best.Value);
        }
        var sources=eligible.Keys.OrderBy(id=>id.Value).ToArray();
        // Defensive automatic fire first: only attackers that can actually
        // be engaged, and only when a viable explicit choice did not exist.
        foreach(var source in sources)
            if(!selected.ContainsKey(source))
                Choose(source,returns[source].Where(eligible[source].Contains));
        // Accidental encounters use the simplest deterministic fallback:
        // spread assignments among eligible enemies of the same source owner.
        foreach(var source in sources)
            if(!selected.ContainsKey(source))
                Choose(source,eligible[source]);
        return selected;
    }
}
