namespace GlobalArena.World;

/// <summary>
/// LAB-02A: a read-only physical terrain candidate. Generate from the fine
/// graph and seed only, without regional geometry, ownership or economic
/// inputs. Existing V2 fields and classifications are comparison references,
/// not the final tactical terrain taxonomy or movement rules.
/// </summary>
public sealed class SuefFineTerrainCandidate
{
    public sealed record Tile(PhysicalTacticalTileId Id, long ElevationRaw,
        long MoistureRaw, long TemperatureRaw,
        ExperimentalProceduralBiomeClassifier.Biome TerrainCandidate,
        FoundationFineSurfaceKind SurfaceCandidate);

    public StrategicTopology PhysicalTopology { get; }
    public ulong Seed { get; }
    public long SeaLevelRaw { get; }
    public IReadOnlyList<Tile> Tiles { get; }

    private SuefFineTerrainCandidate(StrategicTopology physicalTopology,
        ulong seed, long seaLevelRaw, Tile[] tiles)
    {
        PhysicalTopology = physicalTopology;
        Seed = seed;
        SeaLevelRaw = seaLevelRaw;
        Tiles = Array.AsReadOnly(tiles);
    }

    public static SuefFineTerrainCandidate Generate(StrategicTopology physical,
        ulong seed, int landTargetPercent = 35)
    {
        ArgumentNullException.ThrowIfNull(physical);
        var geometry = StrategicSphericalGeometryGenerator.Generate(physical);
        var reference = WorldGenerationV2PhysicalComposition.Generate(
            geometry, seed, landTargetPercent);
        var tiles = new Tile[physical.Cells.Count];
        for (int i = 0; i < tiles.Length; i++)
        {
            long height = reference.Elevation[i];
            long thermal = reference.Temperature[i];
            // The established fine-first physical surface uses strict >
            // for land, unlike V2's visual biome classifier at equality.
            // Keep the geological/surface interpretation internally
            // consistent in this lab only; do not change either legacy API.
            bool land = height > reference.SeaLevel;
            var terrain = land ? reference.Biomes[i].UnderlyingBiome
                : ExperimentalProceduralBiomeClassifier.Biome.Ocean;
            var surface = land ? FoundationFineSurfaceKind.Land
                : thermal <= FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw
                    ? FoundationFineSurfaceKind.FirmSeaIce
                    : FoundationFineSurfaceKind.OpenWater;
            tiles[i] = new Tile(
                new PhysicalTacticalTileId(physical.Parameters, physical.Cells[i].Id),
                height, reference.Moisture[i], thermal, terrain, surface);
        }
        return new SuefFineTerrainCandidate(physical, seed, reference.SeaLevel, tiles);
    }
}
