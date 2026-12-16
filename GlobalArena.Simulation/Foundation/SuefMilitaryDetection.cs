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
    PhysicalTacticalTileId Tile,SuefMilitaryDomain Domain);

internal static class SuefMilitaryDetection
{
    internal static IReadOnlyList<SuefDetectedMilitaryUnit> Read(CivilizationId owner,
        IEnumerable<PhysicalTacticalTileId> unitSight,IReadOnlySet<PhysicalTacticalTileId> submergedSight,
        ILookup<PhysicalTacticalTileId,MilitaryUnitRuntimeState> byTile)
        =>Array.AsReadOnly(unitSight.Distinct().SelectMany(tile=>byTile[tile])
            .Where(u=>u.IsActiveSuefUnit && u.Owner!=owner && (!u.IsSubmerged || submergedSight.Contains(u.TacticalTile!.Value)))
            .OrderBy(u=>u.Id.Value)
            .Select(u=>new SuefDetectedMilitaryUnit(u.Id,u.Owner,u.TacticalTile!.Value,
                u.IsAir?SuefMilitaryDomain.Air:u.IsSubmerged?SuefMilitaryDomain.Submarine:
                u.IsAtSea?SuefMilitaryDomain.SurfaceNaval:SuefMilitaryDomain.Land)).ToArray());
}
