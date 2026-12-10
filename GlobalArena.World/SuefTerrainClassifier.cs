namespace GlobalArena.World;

/// <summary>LAB-02C candidate vocabulary; not activated in production.</summary>
public enum SuefTerrainKind : byte
{
    AridPlain = 1,
    GrasslandPlain = 2,
    ForestPlain = 3,
    FrozenPlain = 4,
    AridHill = 5,
    GrasslandHill = 6,
    ForestHill = 7,
    FrozenHill = 8,
    AridHighland = 9,
    VegetatedHighland = 10,
    FrozenHighland = 11,
    RockyMountain = 12,
    FrozenMountain = 13,
    Wetland = 14,
    OpenWater = 15,
    FrozenWater = 16
}

/// <summary>
/// Generation-time classification only, not a tactical rules API. The thresholds are explicit LAB-02C/02D
/// starting hypotheses, not physical metres or calibrated gameplay values.
/// Economic consumers retain the original continuous fields.
/// </summary>
public static class SuefTerrainClassifier
{
    public const long HighlandHeightRaw = 350_000;
    public const long HillReliefRaw = 80_000;
    public const long MountainReliefRaw = 220_000;
    public const long FrozenLandTemperatureRaw =
        ExperimentalProceduralBiomeClassifier.IceThreshold;

    public static SuefTerrainKind Classify(long heightAboveSeaRaw,
        long reliefRaw, long temperatureRaw,
        ExperimentalRandomMoisturePatchGenerator.MoistureBand moisture,
        bool wetland = false)
    {
        if (reliefRaw < 0)
            throw new ArgumentOutOfRangeException(nameof(reliefRaw));
        if (!Enum.IsDefined(moisture))
            throw new ArgumentOutOfRangeException(nameof(moisture));

        if (heightAboveSeaRaw <= 0)
            return temperatureRaw <= FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw
                ? SuefTerrainKind.FrozenWater : SuefTerrainKind.OpenWater;

        bool frozen = temperatureRaw <= FrozenLandTemperatureRaw;
        bool arid = moisture == ExperimentalRandomMoisturePatchGenerator.MoistureBand.Arid;
        bool forest = moisture == ExperimentalRandomMoisturePatchGenerator.MoistureBand.Humid;

        // LAB-02D: mountains are extreme relief within elevated terrain,
        // not an independent roughness biome competing with lowlands.
        // No requirement that neighboring classified tiles be highlands:
        // a mountain chain may reach a coast or a low valley.
        if (heightAboveSeaRaw >= HighlandHeightRaw && reliefRaw >= MountainReliefRaw)
            return frozen ? SuefTerrainKind.FrozenMountain : SuefTerrainKind.RockyMountain;

        // Wetland requires a hydrological witness; moisture alone is not
        // sufficient. No such witness is generated before LAB-03.
        if (!frozen && wetland) return SuefTerrainKind.Wetland;

        // Relatively accessible elevated terrain, even when moderately hilly.
        if (heightAboveSeaRaw >= HighlandHeightRaw)
            return frozen ? SuefTerrainKind.FrozenHighland
                : arid ? SuefTerrainKind.AridHighland : SuefTerrainKind.VegetatedHighland;

        if (reliefRaw >= HillReliefRaw)
            return frozen ? SuefTerrainKind.FrozenHill
                : arid ? SuefTerrainKind.AridHill
                : forest ? SuefTerrainKind.ForestHill : SuefTerrainKind.GrasslandHill;

        return frozen ? SuefTerrainKind.FrozenPlain
            : arid ? SuefTerrainKind.AridPlain
            : forest ? SuefTerrainKind.ForestPlain : SuefTerrainKind.GrasslandPlain;
    }

    public static FoundationFineSurfaceKind Surface(SuefTerrainKind terrain) => terrain switch
    {
        SuefTerrainKind.OpenWater => FoundationFineSurfaceKind.OpenWater,
        SuefTerrainKind.FrozenWater => FoundationFineSurfaceKind.FirmSeaIce,
        SuefTerrainKind.AridPlain or SuefTerrainKind.GrasslandPlain or SuefTerrainKind.ForestPlain or SuefTerrainKind.FrozenPlain or
        SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or SuefTerrainKind.ForestHill or SuefTerrainKind.FrozenHill or
        SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland or SuefTerrainKind.FrozenHighland or
        SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain or SuefTerrainKind.Wetland => FoundationFineSurfaceKind.Land,
        _ => throw new ArgumentOutOfRangeException(nameof(terrain))
    };
}
