using GlobalArena.World;

namespace GlobalArena.Runtime;

// A physical title persists independently of current military presence.
// This first increment records hostile conquests only; economic title
// transfer is deliberately a subsequent publication contract.
internal sealed record SuefConquestTitle(PhysicalTacticalTileId Tile,CivilizationId Owner);

internal static class SuefConquestTitles
{
    internal static IReadOnlyList<SuefConquestTitle> ResolveTerritory(
        IReadOnlyList<SuefConquestTitle> prior,IEnumerable<SuefConquestTitle> civilianClaims,
        IEnumerable<SuefConquestTitle> arrivals,IEnumerable<MilitaryUnitRuntimeState> closingUnits,
        BaselineDiplomacyRuntimeState diplomacy,Func<PhysicalTacticalTileId,bool> isLand,
        Func<PhysicalTacticalTileId,IEnumerable<CivilizationId>> economicOwners)
    {
        var titles=prior.ToDictionary(t=>t.Tile);
        foreach(var claim in civilianClaims)
            if(isLand(claim.Tile))titles.TryAdd(claim.Tile,claim);
        void Occupy(SuefConquestTitle claim)
        {
            if(!isLand(claim.Tile))return;
            bool hostile(CivilizationId other)=>other!=claim.Owner &&
                diplomacy.GetRelation(claim.Owner,other)==BaselineDiplomacyRelationKind.Enemy;
            if(titles.TryGetValue(claim.Tile,out var existing))
            {
                if(hostile(existing.Owner))titles[claim.Tile]=claim;
            }
            else
            {
                var local=economicOwners(claim.Tile).Distinct().ToArray();
                if(local.Length==0 || local.All(o=>o==claim.Owner || hostile(o)))titles.Add(claim.Tile,claim);
            }
        }
        // Each accepted movement batch has already resolved physical occupancy.
        // Preserve temporal ordering; a blocked or merely planned step is absent.
        foreach(var claim in arrivals)Occupy(claim);
        foreach(var unit in closingUnits.Where(u=>u.IsActiveSuefUnit && !u.IsAtSea && !u.IsAir &&
            WarfareRuntimeState.IsGroundFamily(u.Family) && u.TacticalTile.HasValue).OrderBy(u=>u.Id.Value))
            Occupy(new(unit.TacticalTile!.Value,unit.Owner));
        return Array.AsReadOnly(titles.Values.OrderBy(t=>t.Tile.FineStrategicCellId.Value).ToArray());
    }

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
