namespace GlobalArena.World;

/// <summary>
/// LAB-02C: one discrete tactical terrain per physical tile, generated only
/// from the fine graph and seed. Raw fields remain available for future
/// hydrology and economic consumers; no production activation.
/// </summary>
public sealed class SuefFineTerrainCandidate
{
    public sealed record Tile(PhysicalTacticalTileId Id, long ElevationRaw,
        long MoistureRaw, long TemperatureRaw, long ReliefRaw,
        SuefTerrainKind TerrainCandidate, FoundationFineSurfaceKind SurfaceCandidate);

    public StrategicTopology PhysicalTopology { get; }
    public ulong Seed { get; }
    public long SeaLevelRaw { get; }
    public IReadOnlyList<Tile> Tiles { get; }
    public FoundationVolcanicProjection? Volcanism { get; }

    private SuefFineTerrainCandidate(StrategicTopology physicalTopology,
        ulong seed, long seaLevelRaw, Tile[] tiles,FoundationVolcanicProjection? volcanism)
    {
        PhysicalTopology = physicalTopology;
        Seed = seed;
        SeaLevelRaw = seaLevelRaw;
        Tiles = Array.AsReadOnly(tiles);
        Volcanism = volcanism;
    }

    public static SuefFineTerrainCandidate Generate(StrategicTopology physical,
        ulong seed, int landTargetPercent = 35,bool volcanicGeography=false)
    {
        ArgumentNullException.ThrowIfNull(physical);
        var geometry = StrategicSphericalGeometryGenerator.Generate(physical);
        var reference = WorldGenerationV2PhysicalComposition.Generate(
            geometry, seed, landTargetPercent,volcanicGeography);
        return FromComposition(physical, seed, reference);
    }

    // Experimental comparison only; callers must not activate this terrain
    // under an existing saved-world recipe or use it as authoritative state.
    public static SuefFineTerrainCandidate GenerateForAudit(StrategicTopology physical, ulong seed,
        double macroWeight, double mediumWeight, double microWeight, int landTargetPercent = 35, bool volcanicGeography=false, bool smoothRange=false, bool broadMacro=false)
    {
        ArgumentNullException.ThrowIfNull(physical);
        var geometry = StrategicSphericalGeometryGenerator.Generate(physical);
        var reference = WorldGenerationV2PhysicalComposition.GenerateForAudit(geometry, seed,
            landTargetPercent, volcanicGeography, macroWeight, mediumWeight, microWeight, smoothRange, broadMacro);
        return FromComposition(physical, seed, reference);
    }

    private static SuefFineTerrainCandidate FromComposition(StrategicTopology physical, ulong seed,
        WorldGenerationV2PhysicalComposition reference)
    {
        var moistureThresholds = ExperimentalPlanetMoistureQuartiles.Calculate(reference.Moisture);
        var tiles = new Tile[physical.Cells.Count];
        for (int i = 0; i < tiles.Length; i++)
        {
            long height = reference.Elevation[i];
            long thermal = reference.Temperature[i];
            long relief = 0;
            // Range of heights in the local land neighborhood (one graph
            // step). Ignore underwater depths so a coastline alone does not
            // create mountains. No regional or angular-scale normalization.
            if (height > reference.SeaLevel)
            {
                long low = height, high = height;
                foreach (var id in physical.Cells[i].AdjacentCellIds)
                {
                    long other = reference.Elevation[checked((int)id.Value - 1)];
                    if (other <= reference.SeaLevel) continue;
                    low = Math.Min(low, other);
                    high = Math.Max(high, other);
                }
                relief = high - low;
            }
            var moisture = ExperimentalPlanetMoistureQuartiles.Classify(
                reference.Moisture[i], moistureThresholds);
            var terrain = SuefTerrainClassifier.Classify(height - reference.SeaLevel,
                relief, thermal, moisture);
            tiles[i] = new Tile(
                new PhysicalTacticalTileId(physical.Parameters, physical.Cells[i].Id),
                height, reference.Moisture[i], thermal, relief, terrain,
                SuefTerrainClassifier.Surface(terrain));
        }
        return new SuefFineTerrainCandidate(physical, seed, reference.SeaLevel, tiles,reference.Volcanism);
    }
}
