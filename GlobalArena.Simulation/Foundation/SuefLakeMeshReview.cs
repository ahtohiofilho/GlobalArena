using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit detached full-world diagnostic. The accepted world remains
// the bed/relief authority, never a mixed river or gameplay projection.
internal sealed record SuefLakeMeshReview(SuefLakeWetFaceGeometry.Reading Geometry,
    IReadOnlySet<StrategicCellId> ModeledLakeTiles,SuefLakeRiverReview.Reading RiverReview)
{
    internal static SuefPlayerMap Read(SuefPreparedFaultWorld world,SuefPlayerMap lockedReview,
        SuefLakeFaceHypsometry.Comparison candidate)
    {
        if(!lockedReview.GeographyReview||!ReferenceEquals(lockedReview.FaultReview,world)||
            lockedReview.Tiles.Count!=world.Topology.Cells.Count||
            lockedReview.Tiles.Any(t=>t.State.KnownByScouts||t.State.UnitVisible||t.State.CommercialVisible))
            throw new ArgumentException("Require locked full-world fault review.");
        var geometry=SuefLakeWetFaceGeometry.Read(world,candidate);
        var modeled=candidate.Connectivity.Select(r=>r.Basin).ToHashSet();
        var lakes=candidate.Consumers.Retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain))
            .ToDictionary(r=>r.Cell);
        var modeledTiles=lakes.Values.Where(r=>modeled.Contains(r.Basin)).Select(r=>r.Cell).ToHashSet();
        var stages=candidate.Candidate.Basins.ToDictionary(r=>r.Basin,r=>r.Balance.LevelSumRaw);
        long sea=world.Geography.SeaLevelRaw;
        var tiles=lockedReview.Tiles.Select(row=>{
            var id=row.State.Tile.FineStrategicCellId;int i=checked((int)id.Value-1);
            var soil=candidate.Consumers.Soil[i];var climate=world.Geography.Tiles[i];
            if(soil.Cell!=id||climate.Cell!=id)throw new InvalidOperationException("Mismatched review geometry.");
            bool ocean=world.Geography.Ocean.Contains(id);
            lakes.TryGetValue(id,out var lake);
            double? level=ocean?0d:lake is not null?stages[lake.Basin]/2d-sea:null;
            return row with {
                State=row.State with {Terrain=soil.Terrain},
                RelativeWaterLevelRaw=level,RetainedBasin=lake?.Basin,
                LandCover=SuefTerrainClassifier.Surface(soil.Terrain)==FoundationFineSurfaceKind.Land?
                    SuefLandCoverReading.FromClimate(soil.EffectiveMoistureRaw,climate.TemperatureRaw):null
            };
        }).ToArray();
        // Candidate rivers use the separate clipped diagnostic payload.
        // Never expose uncut legacy map rivers in this review.
        return lockedReview with {Tiles=Array.AsReadOnly(tiles),Rivers=Array.Empty<SuefMapRiver>(),
            LakeMeshReview=new(geometry,modeledTiles,SuefLakeRiverReview.Read(world,candidate))};
    }
}
