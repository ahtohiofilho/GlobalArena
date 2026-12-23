namespace GlobalArena.World;

/// <summary>Shared geometric witness for a river's approach through the
/// exposed portion of a receiving water tile. The existing planar fan
/// is linear from its own-bank corner to its center. This is a radial
/// candidate, not an incised bed, a hydraulic link, or a navigation grant.
/// No new territorial tile or reclassification is introduced.</summary>
public static class SuefRiverMouthApproach
{
    public readonly record struct Reading(long RadialRunMicro,long CornerDepthSumRaw,long CenterDepthSumRaw)
    {
        public bool RequiresContinuation=>CornerDepthSumRaw<0;
        public bool HasPositiveWater=>CornerDepthSumRaw>0||CenterDepthSumRaw>0;

        // Fraction measured from the corner toward the tile center.
        // Null means the ray never meets a positive wet interval.
        // A submerged corner is already in water; a datum corner with
        // a submerged center needs no exposed continuation.
        public decimal? ShoreFraction=>!HasPositiveWater?null:CornerDepthSumRaw>=0?0m:
            -(decimal)CornerDepthSumRaw/((decimal)CenterDepthSumRaw-CornerDepthSumRaw);

        // Horizontal GA run, floored once from the exact rational,
        // using the same fixed geometric radial length as the water fan.
        public long? ExposedRunMicro=>!HasPositiveWater?null:CornerDepthSumRaw>=0?0L:
            checked((long)((Int128)RadialRunMicro*(-(Int128)CornerDepthSumRaw)/
                ((Int128)CenterDepthSumRaw-CornerDepthSumRaw)));
        public long ExposedDropSumRaw=>CornerDepthSumRaw<0?checked(-CornerDepthSumRaw):0L;
    }

    public static Reading Measure(long radialRunMicro,long cornerDepthSumRaw,long centerDepthSumRaw)
    {
        if(radialRunMicro<=0)throw new ArgumentOutOfRangeException(nameof(radialRunMicro));
        return new(radialRunMicro,cornerDepthSumRaw,centerDepthSumRaw);
    }

    // The receiving cell and vertex are supplied by existing physical
    // contact evidence. Do not select a recipient or collapse fault tiers.
    public static Reading Read(SuefPreparedFaultWorld world,StrategicCellId cell,StrategicVertexId vertex)
    {
        ArgumentNullException.ThrowIfNull(world);
        if(!world.WaterGeometry.Tiles.TryGetValue(cell,out var water))
            throw new ArgumentException("Require actual receiving water tile.",nameof(cell));
        var topology=world.Topology;
        var tile=topology.Cells[checked((int)cell.Value-1)];
        if(!tile.IncidentVertexIds.Contains(vertex))
            throw new ArgumentException("Require incident physical vertex.",nameof(vertex));
        // Use own-bank height samples, not the collapsed lowest tier
        // or the solved escape level, which may be at sea datum.
        var edges=tile.IncidentEdgeIds.Select(id=>topology.Edges[checked((int)id.Value-1)])
            .Where(e=>e.IncidentVertexIds.Contains(vertex)).ToArray();
        if(edges.Length!=2)throw new InvalidOperationException("Incomplete water fan corner.");
        long Depth(StrategicEdge e)=>checked(water.LevelSumRaw-2L*world.Relief.Bank(e.Id,cell)
            .At(e.IncidentVertexIds[0]==vertex?0:4));
        long depth=Depth(edges[0]);
        if(depth!=Depth(edges[1]))throw new InvalidOperationException("Inconsistent own-bank corner.");
        long centerDepth=checked(water.LevelSumRaw-2L*world.Relief.Center(cell));
        var point=world.Geometry.GetVertex(vertex).Position;
        long run=SuefGeometricCrossing.RadialRunMicro(world.Geometry.GetCell(cell).Center,point,point,0);
        return Measure(run,depth,centerDepth);
    }
}
