using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Capability is a catalogue-level role, not another numerical attribute.
// Sensor and weapon permissions are deliberately independent.
internal sealed class SuefMilitaryDetectionPolicy
{
    internal IReadOnlyList<uint> SubmergedDetectorTypes {get;}
    private readonly HashSet<uint> _detectors;
    internal SuefMilitaryDetectionPolicy(IEnumerable<uint> submergedDetectorTypes)
    {
        ArgumentNullException.ThrowIfNull(submergedDetectorTypes);
        var rows=submergedDetectorTypes.ToArray();
        if(rows.Any(id=>id==0U) || rows.Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique positive detector type identities.");
        _detectors=rows.ToHashSet();
        SubmergedDetectorTypes=Array.AsReadOnly(rows.OrderBy(id=>id).ToArray());
    }
    internal bool DetectsSubmerged(MilitaryUnitRuntimeState unit)
        =>unit.IsActiveSuefUnit && !unit.IsEmbarked && _detectors.Contains(unit.UnitType);
    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write(SubmergedDetectorTypes.Count);
        foreach(var id in SubmergedDetectorTypes)w.Write(id);
    }
}

// Contact reveals identity, owner, observed position and effective domain,
// never private maintenance, launch quality, base or exact integrity.
internal sealed record SuefDetectedMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,
    SuefMilitaryPosition Position,SuefMilitaryDomain Domain)
{
    internal SuefDetectedMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,
        PhysicalTacticalTileId Tile,SuefMilitaryDomain Domain):this(Unit,Owner,SuefMilitaryPosition.AtTile(Tile),Domain){}
    internal PhysicalTacticalTileId Tile=>Position.Tile??throw new InvalidOperationException("River contact has no tile position.");
}

internal static class SuefMilitaryDetection
{
    internal static IReadOnlyList<SuefDetectedMilitaryUnit> Read(CivilizationId owner,
        IEnumerable<PhysicalTacticalTileId> unitSight,IReadOnlySet<PhysicalTacticalTileId> submergedSight,
        ILookup<PhysicalTacticalTileId,MilitaryUnitRuntimeState> byTile)
        =>ReadPositions(owner,unitSight,submergedSight,byTile,p=>new[]{p.Tile!.Value});

    // Footprint is a read-only geometry projection, never occupancy.
    // Both banks must be in current sight before exposing a river contact.
    internal static IReadOnlyList<PhysicalTacticalTileId> Footprint(StrategicTopology topology,SuefMilitaryPosition position)
    {
        if(!position.IsValid||position.Parameters!=topology.Parameters)
            throw new InvalidOperationException("Foreign military visibility position.");
        if(position.Tile is { } tile)
        {
            if(tile.FineStrategicCellId.Value>(ulong)topology.Cells.Count)
                throw new InvalidOperationException("Visibility tile outside topology.");
            return new[]{tile};
        }
        var edge=position.River!.Value.FineStrategicEdgeId;
        if(edge.Value>(ulong)topology.Edges.Count)
            throw new InvalidOperationException("Visibility river outside topology.");
        return topology.Edges[checked((int)edge.Value-1)].IncidentCellIds
            .Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)).ToArray();
    }

    internal static IReadOnlyList<SuefDetectedMilitaryUnit> ReadPositions(CivilizationId owner,
        IEnumerable<PhysicalTacticalTileId> unitSight,IReadOnlySet<PhysicalTacticalTileId> submergedSight,
        ILookup<PhysicalTacticalTileId,MilitaryUnitRuntimeState> byFootprint,
        Func<SuefMilitaryPosition,IReadOnlyList<PhysicalTacticalTileId>> footprint)
    {
        var sight=unitSight.ToHashSet();
        return Array.AsReadOnly(sight.SelectMany(tile=>byFootprint[tile]).DistinctBy(u=>u.Id)
            .Where(u=>u.IsActiveSuefUnit&&u.Owner!=owner&&u.Position is {IsValid:true} p&&
                footprint(p).All(t=>sight.Contains(t)&&(!u.IsSubmerged||submergedSight.Contains(t))))
            .OrderBy(u=>u.Id.Value)
            .Select(u=>new SuefDetectedMilitaryUnit(u.Id,u.Owner,u.Position!.Value,
                u.IsAir?SuefMilitaryDomain.Air:u.IsSubmerged?SuefMilitaryDomain.Submarine:
                u.IsAtSea?SuefMilitaryDomain.SurfaceNaval:SuefMilitaryDomain.Land)).ToArray());
    }
}
