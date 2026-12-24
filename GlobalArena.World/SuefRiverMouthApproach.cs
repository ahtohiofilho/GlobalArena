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
        return ReadAtStage(world,cell,vertex,water.LevelSumRaw);
    }

    internal static Reading ReadAtStage(SuefPreparedFaultWorld world,StrategicCellId cell,StrategicVertexId vertex,long level)
    {
        var topology=world.Topology;
        var tile=topology.Cells[checked((int)cell.Value-1)];
        if(!tile.IncidentVertexIds.Contains(vertex))
            throw new ArgumentException("Require incident physical vertex.",nameof(vertex));
        // Use own-bank height samples, not the collapsed lowest tier
        // or the solved escape level, which may be at sea datum.
        var edges=tile.IncidentEdgeIds.Select(id=>topology.Edges[checked((int)id.Value-1)])
            .Where(e=>e.IncidentVertexIds.Contains(vertex)).ToArray();
        if(edges.Length!=2)throw new InvalidOperationException("Incomplete water fan corner.");
        long Depth(StrategicEdge e)=>checked(level-2L*world.Relief.Bank(e.Id,cell)
            .At(e.IncidentVertexIds[0]==vertex?0:4));
        long depth=Depth(edges[0]);
        if(depth!=Depth(edges[1]))throw new InvalidOperationException("Inconsistent own-bank corner.");
        long centerDepth=checked(level-2L*world.Relief.Center(cell));
        var point=world.Geometry.GetVertex(vertex).Position;
        long run=SuefGeometricCrossing.RadialRunMicro(world.Geometry.GetCell(cell).Center,point,point,0);
        return Measure(run,depth,centerDepth);
    }

    // Only actual downstream receiving contacts. A shared vertex alone
    // is not evidence: require the same hydraulic tier, and distinguish
    // ocean terminals from selected lake inlets. Do not jump across a
    // fault, choose among ambiguous receivers or invent a downstream node.
    public sealed record Terminal(int Link,StrategicEdgeId Edge,StrategicVertexId Vertex,
        StrategicCellId Water,Reading Approach);
    public sealed record TerminalReading(IReadOnlyList<Terminal> Contacts,
        int MissingReceiver,int AmbiguousReceiver,int NoPositiveWater);

    public static TerminalReading ReadTerminals(SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var graph=world.Geography.Graph;
        var corners=graph.CornerNodes!;
        var seaContacts=world.Retention.Balance.Flows.Where(f=>f.Raw>0&&graph.Links[f.Link].SeaContact)
            .Select(f=>f.From).ToHashSet();
        var rows=new List<Terminal>();
        int missing=0,ambiguous=0,dry=0;
        foreach(var reach in world.Rivers.Rivers.OrderBy(r=>r.Flow.Link))
        {
            var flow=reach.Flow;var node=graph.Nodes[flow.To];
            bool ocean=node.Coast||seaContacts.Contains(flow.To);
            var mouth=world.Rivers.Mouths[flow.Link];
            bool lake=mouth.Lake&&mouth.Link==flow.Link;
            if(!ocean&&!lake)continue;
            if(!node.Vertex.IsValid){missing++;continue;}
            var receivers=world.Topology.Vertices[checked((int)node.Vertex.Value-1)].IncidentCellIds
                .Where(cell=>world.WaterGeometry.Tiles.ContainsKey(cell)&&
                    (ocean?world.Geography.Ocean.Contains(cell):!world.Geography.Ocean.Contains(cell))&&
                    corners.TryGetValue((node.Vertex,cell),out int tier)&&tier==flow.To)
                .ToArray();
            if(receivers.Length==0){missing++;continue;}
            if(receivers.Length!=1){ambiguous++;continue;}
            var approach=Read(world,receivers[0],node.Vertex);
            if(!approach.HasPositiveWater){dry++;continue;}
            rows.Add(new(flow.Link,reach.Edge!.Value,node.Vertex,receivers[0],approach));
        }
        return new(rows.AsReadOnly(),missing,ambiguous,dry);
    }
}
