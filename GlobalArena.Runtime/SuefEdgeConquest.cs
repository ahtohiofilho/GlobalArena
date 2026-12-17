using GlobalArena.World;

namespace GlobalArena.Runtime;

// A full connection is indivisible. A bank is a distinct physical asset;
// coast assets have one land anchor, whereas inland links have two.
internal static class SuefEdgeConquest
{
    internal static IReadOnlyList<PhysicalTacticalTileId> LandAnchors(
        SuefPreparedWorldGeography geography,PhysicalTacticalEdgeId edge,StrategicCellId? bank)
    {
        var topology=geography.Surface.Source.World.PhysicalTopology;
        if(!edge.IsValid || edge.FineGoldbergParameters!=topology.Parameters ||
            edge.FineStrategicEdgeId.Value>(ulong)topology.Edges.Count)
            throw new InvalidOperationException("Conquest edge must belong to the bound topology.");
        var ends=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds;
        if(bank.HasValue && !ends.Contains(bank.Value))
            throw new InvalidOperationException("Conquest bank must be incident to its edge.");
        return ends.Where(n=>(!bank.HasValue || bank.Value==n) &&
            geography.Surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land)
            .Select(n=>new PhysicalTacticalTileId(topology.Parameters,n)).ToArray();
    }

    internal static CivilizationId? Recipient(CivilizationId owner,IReadOnlyList<PhysicalTacticalTileId> anchors,
        IReadOnlyDictionary<PhysicalTacticalTileId,CivilizationId> titles,
        Func<PhysicalTacticalTileId,IEnumerable<CivilizationId>> localOwners,
        Func<PhysicalTacticalTileId,CivilizationId,bool> occupied,
        BaselineDiplomacyRuntimeState diplomacy)
    {
        if(anchors.Count==0)return null;
        CivilizationId? candidate=null;
        foreach(var tile in anchors)
        {
            CivilizationId resolved;
            if(!titles.TryGetValue(tile,out resolved))
            {
                var local=localOwners(tile).Distinct().Take(2).ToArray();
                if(local.Length!=1)return null;
                resolved=local[0];
            }
            if(candidate.HasValue && candidate.Value!=resolved)return null;
            candidate=resolved;
        }
        var conqueror=candidate!.Value;
        if(conqueror==owner || diplomacy.GetRelation(conqueror,owner)!=BaselineDiplomacyRelationKind.Enemy ||
            !anchors.Any(tile=>titles.TryGetValue(tile,out var title) && title==conqueror && occupied(tile,conqueror)))
            return null;
        return conqueror;
    }
}
