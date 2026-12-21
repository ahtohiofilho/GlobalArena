namespace GlobalArena.World;

/// <summary>Post-drainage moisture and local relief from the actual bank
/// field. The existing soil response is unchanged; this is not rainfall
/// feedback, a new source of water, or a new production policy.</summary>
public static class SuefTierEffectiveMoistureLab
{
    public sealed record Tile(StrategicCellId Cell,SuefTerrainKind Terrain,
        long EffectiveMoistureRaw,long LocalReliefRaw,long IncidentFlowRaw,long RetentionInfluenceRaw);

    public static IReadOnlyList<Tile> Read(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRetentionFootprintLab.Result retention)
    {
        var graph=geography.Graph;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var retained=retention.Retained.Where(r=>r.Terrain!=r.OriginalTerrain).ToDictionary(r=>r.Cell,r=>r.Terrain);
        bool Land(StrategicCellId id)=>!geography.Ocean.Contains(id)&&
            (!retained.TryGetValue(id,out var terrain)||!SuefRetentionTopologyAudit.IsLake(terrain));
        var flow=new long[topology.Cells.Count];var influence=new long[flow.Length];
        foreach(var f in retention.Balance.Flows)
        {
            var link=graph.Links[f.Link];
            if(link.Edge is not { } eid)continue;
            var edge=topology.Edges[checked((int)eid.Value-1)];
            if(link.Bank.HasValue&&!edge.IncidentCellIds.Contains(link.Bank.Value))
                throw new InvalidOperationException("Foreign longitudinal bank.");
            foreach(var id in edge.IncidentCellIds)
                if(Land(id)&&(!link.Bank.HasValue||link.Bank.Value==id))
                    flow[I(id)]=Math.Max(flow[I(id)],f.Raw);
        }
        // Preserve the established one-hop retention influence, including
        // across a fault. This is an availability proxy, not a new flow.
        foreach(var pair in retained)
        {
            bool wetland=pair.Value==SuefTerrainKind.Wetland;
            if(!wetland&&!SuefRetentionTopologyAudit.IsLake(pair.Value))continue;
            if(wetland)influence[I(pair.Key)]=SuefEffectiveSoilMoisture.Scale;
            foreach(var n in topology.Cells[I(pair.Key)].AdjacentCellIds)
                if(Land(n))influence[I(n)]=Math.Max(influence[I(n)],SuefEffectiveSoilMoisture.Scale/2);
        }
        long reference=SuefRetentionIntegratedCandidate.ScaleCutoff(SuefEffectiveSoilMoisture.ReferenceFlowRaw,23_042,flow.Length);
        var thresholds=ExperimentalPlanetMoistureQuartiles.Calculate(geography.Tiles.Select(t=>t.MoistureRaw).ToArray());
        var rows=new Tile[flow.Length];
        foreach(var c in topology.Cells)
        {
            int i=I(c.Id);var t=geography.Tiles[i];
            long lo=t.ElevationRaw,hi=lo;
            foreach(var eid in c.IncidentEdgeIds)
            {
                var p=relief.Bank(eid,c.Id);
                for(int j=0;j<5;j++){lo=Math.Min(lo,p.At(j));hi=Math.Max(hi,p.At(j));}
            }
            long local=checked(hi-lo);
            long effective=Land(c.Id)?SuefEffectiveSoilMoisture.Resolve(t.MoistureRaw,flow[i],reference,local,influence[i],
                FoundationLandClimateResponse.SnowCoverageMicro(t.TemperatureRaw)):t.MoistureRaw;
            SuefTerrainKind terrain;
            if(geography.Ocean.Contains(c.Id))
                terrain=t.Surface==FoundationFineSurfaceKind.FirmSeaIce?SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
            else if(retained.TryGetValue(c.Id,out var fixedTerrain))terrain=fixedTerrain;
            else
            {
                long low=t.ElevationRaw,high=low;
                foreach(var n in c.AdjacentCellIds)
                {
                    if(geography.Ocean.Contains(n))continue;
                    long h=geography.Tiles[I(n)].ElevationRaw;
                    low=Math.Min(low,h);high=Math.Max(high,h);
                }
                terrain=SuefTerrainClassifier.Classify(Math.Max(1L,t.ElevationRaw-geography.SeaLevelRaw),high-low,t.TemperatureRaw,
                    ExperimentalPlanetMoistureQuartiles.Classify(effective,thresholds));
            }
            rows[i]=new(c.Id,terrain,effective,local,flow[i],influence[i]);
        }
        return Array.AsReadOnly(rows);
    }
}
