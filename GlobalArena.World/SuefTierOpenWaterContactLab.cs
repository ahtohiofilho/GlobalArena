namespace GlobalArena.World;

/// <summary>Detached audit of adjacency between actual open-water tiles.
/// No new navigation permissions, rates, or artificial port identities.
/// Report direct water contacts separately from abstract land access.</summary>
public static class SuefTierOpenWaterContactLab
{
    public sealed record Reading(StrategicEdgeId Edge,long FirstLevelSumRaw,long SecondLevelSumRaw,
        long CrestSumRaw,bool Split)
    {
        public bool EqualDatum=>FirstLevelSumRaw==SecondLevelSumRaw;
        public bool SharedWetContact=>CrestSumRaw<=Math.Min(FirstLevelSumRaw,SecondLevelSumRaw);
    }

    public static IReadOnlyList<Reading> Read(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRetentionFootprintLab.Result retention,
        IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil)
    {
        if(soil.Count!=topology.Cells.Count)throw new ArgumentException("Require matching terrain.");
        var lakes=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var level=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        long WaterLevel(StrategicCellId id)=>geography.Ocean.Contains(id)?checked(2L*geography.SeaLevelRaw):
            level[lakes[id].Basin];
        bool Open(StrategicCellId id)=>SuefTerrainClassifier.Surface(soil[checked((int)id.Value-1)].Terrain)==FoundationFineSurfaceKind.OpenWater;
        var result=new List<Reading>();
        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(!Open(a)||!Open(b))continue;
            result.Add(new(e.Id,WaterLevel(a),WaterLevel(b),
                SuefFaultOceanContactLab.CrossingCrestSumRaw(relief.Bank(e.Id,a),relief.Bank(e.Id,b)),relief.IsSplit(e.Id)));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
