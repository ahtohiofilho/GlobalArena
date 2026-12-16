using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A sparse projection of actual tactical presence, not another ownership
// ledger. No permanent claim, province transfer, influence radius or new
// economic authority. Economic owners remain independent of the garrison.
internal sealed record SuefMilitaryTileControl(PhysicalTacticalTileId Tile,CivilizationId Controller,
    MilitaryUnitId Garrison,IReadOnlyList<CivilizationId> ResidentOwners,
    IReadOnlyList<CivilizationId> AssetOwners,IReadOnlyList<CivilizationId> OccupiedEconomicOwners)
{
    internal bool IsHostileOccupation=>OccupiedEconomicOwners.Count!=0;
}

internal static class SuefMilitaryTerritorialControl
{
    internal static IReadOnlyList<SuefMilitaryTileControl> Read(WorldState state)
    {
        if(state.WorldBinding?.IsSuefWorld!=true)return Array.Empty<SuefMilitaryTileControl>();
        var garrisons=state.Warfare.Units.Where(u=>u.IsActiveSuefUnit && u.TacticalTile.HasValue &&
            u.Family is (SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand)).ToArray();
        if(garrisons.Length==0)return Array.Empty<SuefMilitaryTileControl>();
        var pending=state.EdgeTravels.Pending.Select(p=>p.Worker).ToHashSet();
        var residents=state.Workers.Workers.Where(w=>w.TacticalTileId.HasValue &&
                w.Activity is (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) && !pending.Contains(w.Id))
            .ToLookup(w=>w.TacticalTileId!.Value,w=>w.Owner);
        // Fixed site title includes pending and destroyed historical assets.
        // This is title, not a claim that any surviving capital is usable.
        // Edges have separate ownership and are deliberately not assigned to
        // either tile. A shared province board cannot duplicate a physical site.
        var assets=state.ProductiveInfrastructure.Projects.Select(p=>(Node:p.Target.Node,Owner:p.Investor))
            .Concat(state.Treasury.SuefIndustrialProjects.Select(p=>(Node:p.Node,Owner:p.Owner)))
            .Concat(state.Treasury.SuefElectricalProjects.Where(p=>p.Node.HasValue)
                .Select(p=>(Node:p.Node!.Value,Owner:p.Owner)))
            .ToLookup(p=>p.Node,p=>p.Owner);
        return Project(garrisons,state.Diplomacy,node=>residents[node],node=>assets[node]);
    }

    internal static IReadOnlyList<SuefMilitaryTileControl> Project(IEnumerable<MilitaryUnitRuntimeState> units,
        BaselineDiplomacyRuntimeState diplomacy,Func<PhysicalTacticalTileId,IEnumerable<CivilizationId>> residents,
        Func<PhysicalTacticalTileId,IEnumerable<CivilizationId>> assets)
    {
        static IReadOnlyList<CivilizationId> Owners(IEnumerable<CivilizationId> ids)
            =>Array.AsReadOnly(ids.Distinct().OrderBy(o=>o.Value).ToArray());
        var rows=units.Where(u=>u.IsActiveSuefUnit && u.TacticalTile.HasValue &&
            u.Family is (SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand))
            .OrderBy(u=>u.TacticalTile!.Value.FineStrategicCellId.Value).Select(u=>
            {
                var tile=u.TacticalTile!.Value;
                var local=residents(tile);var titles=assets(tile);
                var r=Owners(local);var a=Owners(titles);
                var occupied=Owners(r.Concat(a).Where(o=>o!=u.Owner &&
                    diplomacy.GetRelation(u.Owner,o)==BaselineDiplomacyRelationKind.Enemy));
                return new SuefMilitaryTileControl(tile,u.Owner,u.Id,r,a,occupied);
            }).ToArray();
        if(rows.Select(r=>r.Tile).Distinct().Count()!=rows.Length)
            throw new InvalidOperationException("Tactical control requires a unique active ground garrison per tile.");
        return Array.AsReadOnly(rows);
    }

    // Previously discovered terrain and current commercial visibility do
    // not reveal enemy military positions. Own garrison observes its tile;
    // otherwise use existing current worker sight, never a new sight ring.
    internal static IReadOnlyList<SuefMilitaryTileControl> ForOwner(
        IReadOnlyList<SuefMilitaryTileControl> rows,CivilizationId owner,
        IEnumerable<PhysicalTacticalTileId> currentUnitSight)
    {
        var sight=currentUnitSight.ToHashSet();
        return Array.AsReadOnly(rows.Where(r=>r.Controller==owner || sight.Contains(r.Tile)).ToArray());
    }
}
