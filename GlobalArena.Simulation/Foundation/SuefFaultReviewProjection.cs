using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Full read-only candidate map. No donor terrain, worker,
/// knowledge, mineral or asset projection is mixed with this world.</summary>
internal static class SuefFaultReviewProjection
{
    internal static SuefPlayerMap Read(SuefPreparedFaultWorld world,SuefPlayerMap template)
    {
        var topology=world.Topology;
        if(!template.GeographyReview||template.Physical!=topology.Parameters||template.Tiles.Count!=topology.Cells.Count)
            throw new ArgumentException("Require full matching review geometry.");
        long sea=world.Geography.SeaLevelRaw;
        var levels=world.Retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var lakes=world.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var tiles=template.Tiles.Select(row=>{
            var id=row.State.Tile;int i=checked((int)id.FineStrategicCellId.Value-1);
            var t=world.Geography.Tiles[i];var s=world.Soil[i];
            double? water=world.OceanLevel(id.FineStrategicCellId,sea,levels,lakes);
            return row with {
                State=new SuefPlayerTile(id,s.Terrain,false,false,false),
                RelativeElevationRaw=t.ElevationRaw-sea,
                RelativeWaterLevelRaw=water,
                LandCover=world.SurfaceAt(s.Cell)==FoundationFineSurfaceKind.Land?
                    SuefLandCoverReading.FromClimate(s.EffectiveMoistureRaw,t.TemperatureRaw):null
            };
        }).ToArray();
        var rivers=world.Rivers.Rivers.OrderBy(r=>r.Flow.Link).Select(r=>new SuefMapRiver(
            new PhysicalTacticalEdgeId(topology.Parameters,r.Edge!.Value),
            world.Geography.Graph.Nodes[r.Flow.From].Vertex,world.Geography.Graph.Nodes[r.Flow.To].Vertex,r.Flow.Raw,r.Role)).ToArray();
        if(rivers.Select(r=>r.Edge).Distinct().Count()!=rivers.Length)
            throw new InvalidOperationException("Review requires unique river edge identity.");
        // Vertex positions are topology only. Never reuse donor heights;
        // bank-aware relief consumes the actual profiles directly.
        return new(0UL,template.Physical,template.Regional,Array.AsReadOnly(tiles),
            Array.AsReadOnly(template.PhysicalVertices.Select(v=>v with {RelativeElevationRaw=null}).ToArray()),
            template.Regions,template.RegionalVertices,Array.AsReadOnly(rivers))
            {GeographyReview=true,CalibratedRelief=true,UsesConnectedOcean=true,FaultReview=world};
    }

    private static double? OceanLevel(this SuefPreparedFaultWorld world,StrategicCellId id,long sea,
        IReadOnlyDictionary<int,long> levels,IReadOnlyDictionary<StrategicCellId,SuefTierRetentionFootprintLab.Footprint> lakes)
        =>world.Geography.Ocean.Contains(id)?0d:lakes.TryGetValue(id,out var lake)?levels[lake.Basin]/2d-sea:null;
}
