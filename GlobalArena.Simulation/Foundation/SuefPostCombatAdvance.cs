using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A deferred preview was already checked against opening geography and
// mobility. The second phase never plans an additional crossing.
internal static class SuefPostCombatAdvance
{
    internal static IReadOnlyList<MilitaryUnitRuntimeState> Resolve(
        IReadOnlyList<MilitaryUnitRuntimeState> beforeCombat,IReadOnlyList<MilitaryUnitRuntimeState> afterCombat,
        IReadOnlyList<MilitaryUnitRuntimeState> deferred,IReadOnlyList<SuefMilitaryMovementContact> contacts,int capacity)
    {
        if(deferred.Count==0 || contacts.Count==0)return Array.Empty<MilitaryUnitRuntimeState>();
        var before=beforeCombat.ToDictionary(u=>u.Id);
        var after=afterCombat.ToDictionary(u=>u.Id);
        var enemies=contacts.SelectMany(c=>new[]{(Unit:c.First,Other:c.Second),(Unit:c.Second,Other:c.First)})
            .ToLookup(c=>c.Unit,c=>c.Other);
        var occupied=afterCombat.Where(u=>u.IsActiveSuefUnit&&u.TacticalTile.HasValue).ToLookup(u=>u.TacticalTile!.Value);
        var candidates=new List<MilitaryUnitRuntimeState>();
        foreach(var preview in deferred)
        {
            var unit=after[preview.Id];
            if(!unit.IsActiveSuefUnit || !before[unit.Id].IsActiveSuefUnit ||
                unit.Owner!=preview.Owner || !preview.TacticalTile.HasValue ||
                unit.TacticalTile==preview.TacticalTile)continue;
            var opponents=enemies[unit.Id];
            // A real combat victory, not merely attrition or the disappearance
            // of a neutral blocker. Every contacted opponent must be inactive.
            if(opponents.Any(id=>after[id].IsActiveSuefUnit) ||
                !opponents.Any(id=>before[id].IsActiveSuefUnit && !after[id].IsActiveSuefUnit))continue;
            candidates.Add(unit.WithVerifiedPosition(preview.TacticalTile.Value,preview.StrategicCellId));
        }
        // Freeze surviving occupancy. No departure credits, secondary
        // cascades, extra battles or winner selected by unit identity.
        return Array.AsReadOnly(candidates.GroupBy(u=>u.TacticalTile!.Value)
            .Where(g=>WarfareRuntimeState.ValidTacticalSlot(occupied[g.Key].Concat(g),capacity))
            .SelectMany(g=>g).OrderBy(u=>u.Id.Value).ToArray());
    }
}
