namespace GlobalArena.World;

/// <summary>Post-drainage soil-water availability, not precipitation or
/// an additional source of runoff. Fixed-point, bounded local response.</summary>
public static class SuefEffectiveSoilMoisture
{
    public const long Scale=1_000_000L;
    // Reference flow of eight reference-tile runoff units; independent
    // of the river materialization thresholds.
    public const long ReferenceFlowRaw=8_000_000L;

    public static long Resolve(long climate,long flow,long flowReference,long relief,
        long retentionInfluence,long snow)
    {
        if(climate is <0 or >Scale||flow<0||flowReference<=0||relief<0||
            retentionInfluence is <0 or >Scale||snow is <0 or >Scale)
            throw new ArgumentOutOfRangeException(nameof(climate));
        long supply=(long)((Int128)flow*Scale/((Int128)flow+flowReference));
        // A local relief proxy for drainage, not a measured permeability.
        long retention=(long)((Int128)SuefTerrainClassifier.HillReliefRaw*Scale/
            ((Int128)SuefTerrainClassifier.HillReliefRaw+relief));
        long wetness=Math.Max(supply,retentionInfluence);
        // No artificial fraction-of-headroom ceiling. The response is
        // limited only by the normalized moisture domain and the existing
        // supply, retention and thermal response factors.
        return climate+(long)((Int128)(Scale-climate)*wetness*retention*(Scale-snow)/
            ((Int128)Scale*Scale*Scale));
    }

    internal static IReadOnlyList<long> Generate(SuefEdgeDrainageCandidate source,
        SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> edges)
    {
        var world=source.World;
        var topology=world.PhysicalTopology;
        var field=source.SharedRelief??throw new ArgumentException("Shared relief required.");
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var terrain=geometry.Geometry.ToDictionary(g=>g.Previous.Tile.FineStrategicCellId,g=>g.RefinedTerrain);
        SuefTerrainKind Terrain(StrategicCellId id)=>terrain.GetValueOrDefault(id,world.Tiles[I(id)].TerrainCandidate);
        bool Land(StrategicCellId id)=>SuefTerrainClassifier.Surface(Terrain(id))==FoundationFineSurfaceKind.Land;
        var flow=new long[world.Tiles.Count];
        // Maximum incident residual flow avoids counting the same stream
        // repeatedly at consecutive edges or summing its upstream water.
        foreach(var row in edges)
            foreach(var id in topology.Edges[checked((int)row.Residual.Edge.Value-1)].IncidentCellIds)
                if(Land(id))flow[I(id)]=Math.Max(flow[I(id)],row.Residual.FlowRaw);
        var influence=new long[flow.Length];
        foreach(var row in geometry.Geometry)
        {
            bool lake=SuefRetentionTopologyAudit.IsLake(row.RefinedTerrain);
            bool wetland=row.RefinedTerrain==SuefTerrainKind.Wetland;
            if(!lake&&!wetland)continue;
            var id=row.Previous.Tile.FineStrategicCellId;
            if(wetland)influence[I(id)]=Scale;
            foreach(var n in topology.Cells[I(id)].AdjacentCellIds)
                if(Land(n))influence[I(n)]=Math.Max(influence[I(n)],Scale/2);
        }
        long reference=SuefRetentionIntegratedCandidate.ScaleCutoff(ReferenceFlowRaw,23_042,flow.Length);
        var values=new long[flow.Length];
        foreach(var c in topology.Cells)
        {
            int i=I(c.Id);
            var t=world.Tiles[i];
            values[i]=Land(c.Id)?Resolve(t.MoistureRaw,flow[i],reference,field.Tiles[i].ReliefRaw,influence[i],
                FoundationLandClimateResponse.SnowCoverageMicro(t.TemperatureRaw)):t.MoistureRaw;
        }
        return Array.AsReadOnly(values);
    }
}
