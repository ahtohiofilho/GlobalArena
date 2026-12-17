using GlobalArena.World;

namespace GlobalArena.Runtime;

// A physical title persists independently of current military presence.
// This first increment records hostile conquests only; economic title
// transfer is deliberately a subsequent publication contract.
internal sealed record SuefConquestTitle(PhysicalTacticalTileId Tile,CivilizationId Owner);

internal static class SuefConquestTitles
{
    internal static IReadOnlyList<SuefConquestTitle> Resolve(
        IReadOnlyList<SuefConquestTitle> prior,IEnumerable<MilitaryUnitRuntimeState> units,
        BaselineDiplomacyRuntimeState diplomacy,Func<PhysicalTacticalTileId,bool> isLand,
        Func<PhysicalTacticalTileId,IEnumerable<CivilizationId>> economicOwners)
    {
        var titles=prior.ToDictionary(t=>t.Tile);
        foreach(var group in units.Where(u=>u.IsActiveSuefUnit && !u.IsAtSea && !u.IsAir &&
            WarfareRuntimeState.IsGroundFamily(u.Family) && u.TacticalTile.HasValue)
            .GroupBy(u=>u.TacticalTile!.Value))
        {
            var tile=group.Key;
            if(!isLand(tile))continue;
            var owner=group.Select(u=>u.Owner).Distinct().Single();
            bool hostile(CivilizationId other)=>other!=owner &&
                diplomacy.GetRelation(owner,other)==BaselineDiplomacyRelationKind.Enemy;
            // Once a title exists, only hostility to its current owner
            // can transfer it. Old economic interests are not a rival title.
            if(titles.TryGetValue(tile,out var existing)?hostile(existing.Owner):economicOwners(tile).Any(hostile))
                titles[tile]=new(tile,owner);
        }
        return Array.AsReadOnly(titles.Values.OrderBy(t=>t.Tile.FineStrategicCellId.Value).ToArray());
    }
}
