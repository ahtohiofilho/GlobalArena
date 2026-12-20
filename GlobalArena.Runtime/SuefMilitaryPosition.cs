using GlobalArena.World;

namespace GlobalArena.Runtime;

// Occupancy location, not a new world entity or terrain classification.
// Air, surface and submerged bands may share a tile key; a longitudinal
// river position is distinct from both incident tiles and their crossing.
internal readonly record struct SuefMilitaryPosition
{
    internal PhysicalTacticalTileId? Tile {get;}
    internal PhysicalTacticalEdgeId? River {get;}

    private SuefMilitaryPosition(PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river)
    {Tile=tile;River=river;}

    internal bool IsValid=>Tile is {IsValid:true}&&River is null||
        River is {IsValid:true}&&Tile is null;
    internal GoldbergParameters Parameters=>Tile?.FineGoldbergParameters??
        River?.FineGoldbergParameters??throw new InvalidOperationException("Invalid military position.");

    internal static SuefMilitaryPosition AtTile(PhysicalTacticalTileId tile)
        =>tile.IsValid?new(tile,null):throw new ArgumentException("Require qualified physical tile.",nameof(tile));
    internal static SuefMilitaryPosition AtRiver(PhysicalTacticalEdgeId river)
        =>river.IsValid?new(null,river):throw new ArgumentException("Require qualified river edge.",nameof(river));

    internal static SuefMilitaryPosition AtWater(GoldbergParameters fine,FoundationAquaticLocation water)
        =>water.Kind switch
        {
            FoundationAquaticLocationKind.SeaTile=>AtTile(new(fine,new StrategicCellId(water.Ordinal))),
            FoundationAquaticLocationKind.RiverEdge=>AtRiver(new(fine,new StrategicEdgeId(water.Ordinal))),
            _=>throw new ArgumentException("Unknown aquatic position.",nameof(water))
        };
}

// Frozen duration and target are shared by runtime and temporal scheduling.
// Remaining time is elapsed only after a verified turn.
internal sealed record SuefPendingPositionTravel(SuefMilitaryPosition Target,ulong OriginalDurationMicro,ulong RemainingMicro);
