using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Visual category, not a combat attribute. Foreign contacts never reveal
// a private type, integrity, supply, embarkation origin or base.
internal enum SuefMilitaryFigureKind { Infantry, Armor, Naval, Air, Submarine, UnknownLand }
internal sealed record SuefMapMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalTileId Tile,
    SuefMilitaryFigureKind Kind,uint? OwnType,ulong? OwnIntegrityMicro);
internal static class SuefMilitaryFigures
{
    internal static SuefMapMilitaryUnit Own(MilitaryUnitRuntimeState u)
        =>new(u.Id,u.Owner,u.TacticalTile!.Value,
            u.IsAir?SuefMilitaryFigureKind.Air:u.IsSubmerged?SuefMilitaryFigureKind.Submarine:
            u.IsAtSea?SuefMilitaryFigureKind.Naval:u.Family==SuefIndustrialFamily.HeavyLand?SuefMilitaryFigureKind.Armor:SuefMilitaryFigureKind.Infantry,
            u.UnitType,u.IntegrityMicro);
    internal static SuefMapMilitaryUnit Contact(SuefDetectedMilitaryUnit u)=>new(u.Unit,u.Owner,u.Tile,u.Domain switch
    {
        SuefMilitaryDomain.Air=>SuefMilitaryFigureKind.Air,
        SuefMilitaryDomain.Submarine=>SuefMilitaryFigureKind.Submarine,
        SuefMilitaryDomain.SurfaceNaval=>SuefMilitaryFigureKind.Naval,
        _=>SuefMilitaryFigureKind.UnknownLand
    },null,null);
    internal static IReadOnlyList<SuefMapMilitaryUnit> Project(CivilizationId owner,IEnumerable<SuefMapMilitaryUnit> own,
        IEnumerable<SuefDetectedMilitaryUnit> detected,IReadOnlySet<PhysicalTacticalTileId> disclosed)
        =>Array.AsReadOnly(own.Where(u=>u.Owner==owner).Concat(detected.Where(u=>u.Owner!=owner).Select(Contact))
            .Where(u=>disclosed.Contains(u.Tile)).OrderBy(u=>u.Unit.Value).ToArray());
}
