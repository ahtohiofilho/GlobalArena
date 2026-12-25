using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Visual category, not a combat attribute. Foreign contacts never reveal
// a private type, integrity, supply, embarkation origin or base.
internal enum SuefMilitaryFigureKind { Infantry, Armor, Naval, Air, Submarine, UnknownLand }
internal sealed record SuefMapMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,SuefMilitaryPosition Position,
    SuefMilitaryFigureKind Kind,uint? OwnType,ulong? OwnIntegrityMicro)
{
    internal SuefMapMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalTileId Tile,
        SuefMilitaryFigureKind Kind,uint? OwnType,ulong? OwnIntegrityMicro)
        :this(Unit,Owner,SuefMilitaryPosition.AtTile(Tile),Kind,OwnType,OwnIntegrityMicro){}
    internal SuefMapMilitaryUnit(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalEdgeId River,
        SuefMilitaryFigureKind Kind,uint? OwnType,ulong? OwnIntegrityMicro)
        :this(Unit,Owner,SuefMilitaryPosition.AtRiver(River),Kind,OwnType,OwnIntegrityMicro){}
    // Client read adapters expose public physical IDs, not Runtime internals.
    internal ulong? OwnRemainingTravelMicro {get;init;}
    internal string? OwnCommanderName {get;init;}
    internal PhysicalTacticalTileId? TilePosition=>Position.Tile;
    internal PhysicalTacticalEdgeId? River=>Position.River;
    internal PhysicalTacticalTileId Tile=>TilePosition??throw new InvalidOperationException("River figure has no tile.");
}
internal static class SuefMilitaryFigures
{
    internal static SuefMapMilitaryUnit Own(MilitaryUnitRuntimeState u)
        =>new(u.Id,u.Owner,u.Position!.Value,
            u.IsAir?SuefMilitaryFigureKind.Air:u.IsSubmerged?SuefMilitaryFigureKind.Submarine:
            u.IsAtSea?SuefMilitaryFigureKind.Naval:u.Family==SuefIndustrialFamily.HeavyLand?SuefMilitaryFigureKind.Armor:SuefMilitaryFigureKind.Infantry,
            u.UnitType,u.IntegrityMicro){OwnRemainingTravelMicro=u.PendingPositionTravel?.RemainingMicro};
    internal static SuefMapMilitaryUnit Contact(SuefDetectedMilitaryUnit u)=>new(u.Unit,u.Owner,u.Position,u.Domain switch
    {
        SuefMilitaryDomain.Air=>SuefMilitaryFigureKind.Air,
        SuefMilitaryDomain.Submarine=>SuefMilitaryFigureKind.Submarine,
        SuefMilitaryDomain.SurfaceNaval=>SuefMilitaryFigureKind.Naval,
        _=>SuefMilitaryFigureKind.UnknownLand
    },null,null);
    internal static IReadOnlyList<SuefMapMilitaryUnit> Project(CivilizationId owner,IEnumerable<SuefMapMilitaryUnit> own,
        IEnumerable<SuefDetectedMilitaryUnit> detected,IReadOnlySet<PhysicalTacticalTileId> disclosed,
        IReadOnlySet<PhysicalTacticalEdgeId>? disclosedRivers=null)
        =>Array.AsReadOnly(own.Where(u=>u.Owner==owner).Concat(detected.Where(u=>u.Owner!=owner).Select(Contact))
            .Where(u=>u.TilePosition is { } tile?disclosed.Contains(tile):
                u.River is { } river&&disclosedRivers?.Contains(river)==true).OrderBy(u=>u.Unit.Value).ToArray());
}
